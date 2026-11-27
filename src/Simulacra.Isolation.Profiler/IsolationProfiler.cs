using System.Collections.Concurrent;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using Silhouette;
using Silhouette.IL;

namespace Simulacra.Isolation.Profiler;

/// <summary>
/// Rewrites the methods Simulacra.Isolation asks for, through ReJIT, with one fixed prologue:
/// <code>
/// if (ShouldIntercept(id, this)) return (TResult)Intercept(id, this, new object[] { arg0, arg1, ... });
/// // original body
/// </code>
/// Both hooks are managed methods in Simulacra.Isolation, called through function pointers it hands over, so the
/// rewritten module needs no reference to Simulacra. All decisions (which instance, which replacement) are made by
/// the hooks; the profiler only rewrites. A static method passes its first argument in place of <c>this</c> when that is
/// an object reference, and <see langword="null"/> otherwise.
/// </summary>
[Profiler("5D0B4A3E-8F0C-4C3B-9C55-7E2B1D3C9A61")]
internal sealed unsafe class IsolationProfiler : CorProfilerCallback5Base
{
    private readonly ConcurrentDictionary<(ModuleId Module, int Token), int> _methodIds = new();

    private nint _shouldInterceptHook;
    private nint _interceptHook;

    public static IsolationProfiler? Instance { get; private set; }

    public string? LastError { get; private set; }

    protected override HResult Initialize(int iCorProfilerInfoVersion)
    {
        // Loaded at startup through the CORECLR_* environment variables: works the same, ReJIT is still how methods
        // get rewritten
        return Start(iCorProfilerInfoVersion);
    }

    protected override HResult InitializeForAttach(int iCorProfilerInfoVersion, ReadOnlySpan<byte> clientData)
    {
        return Start(iCorProfilerInfoVersion);
    }

    private HResult Start(int iCorProfilerInfoVersion)
    {
        if (iCorProfilerInfoVersion < 5)
        {
            return HResult.E_FAIL;
        }

        Instance = this;

        // ReJIT is one of the few things a profiler may still enable after attach
        return ICorProfilerInfo.SetEventMask(COR_PRF_MONITOR.COR_PRF_ENABLE_REJIT);
    }

    public void SetHooks(nint shouldIntercept, nint intercept)
    {
        _shouldInterceptHook = shouldIntercept;
        _interceptHook = intercept;
    }

    public HResult Rewrite(string modulePath, int methodToken, int methodId)
    {
        var moduleId = FindModule(modulePath);

        if (moduleId is null)
        {
            LastError = $"Module not loaded: {modulePath}";
            return HResult.E_FAIL;
        }

        _methodIds[(moduleId.Value, methodToken)] = methodId;

        return ICorProfilerInfo4.RequestReJIT([moduleId.Value], [new MdMethodDef(methodToken)]);
    }

    private ModuleId? FindModule(string modulePath)
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        using var modules = ICorProfilerInfo3.EnumModules().ThrowIfFailed();

        foreach (var moduleId in modules.AsEnumerable())
        {
            var (result, moduleInfo) = ICorProfilerInfo.GetModuleInfo(moduleId);

            if (result.IsOK && string.Equals(moduleInfo.ModuleName, modulePath, comparison))
            {
                return moduleId;
            }
        }

        return null;
    }

    protected override HResult GetReJITParameters(ModuleId moduleId, MdMethodDef methodId, ICorProfilerFunctionControl functionControl)
    {
        if (!_methodIds.TryGetValue((moduleId, methodId.Value), out var id))
        {
            return HResult.S_OK;
        }

        try
        {
            var rewriter = IlRewriter.CreateForReJit(ICorProfilerInfo3, functionControl);
            using var method = rewriter.Import(moduleId, methodId);

            if (AddPrologue(method, methodId, id))
            {
                rewriter.Export(method);
            }
        }
#pragma warning disable CA1031 // An exception must not cross the COM boundary; the method then simply runs unchanged
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LastError = $"Rewriting 0x{methodId.Value:x8} failed: {ex}";
        }

        return HResult.S_OK;
    }

    private bool AddPrologue(Method method, MdMethodDef methodDef, int id)
    {
        var metadata = method.Metadata;
        var corLib = metadata.CorLibTypes;
        var signature = ((MethodDef)metadata.ResolveMethod(methodDef)).MethodSig;
        var parameters = metadata.ReadParameters(methodDef);
        var arguments = parameters.Where(p => !p.IsHiddenThisParameter).ToList();

        // Out of the spike's scope: ref / out parameters (need write-back). Value-type instance methods are not checked
        // for ('this' would be a managed pointer); the managed side only accepts methods declared on classes
        if (arguments.Any(p => p.Type.IsByRef))
        {
            LastError = $"Unsupported signature for 0x{methodDef.Value:x8}";
            return false;
        }

        var shouldInterceptSig = MethodSig.CreateStatic(corLib.Boolean, corLib.Int32, corLib.Object);
        var interceptSig = MethodSig.CreateStatic(corLib.Object, corLib.Int32, corLib.Object, new SZArraySig(corLib.Object));

        var originalStart = method.Body.Instructions[0];
        var prologue = new List<Instruction>();

        // The instance the hooks decide on: 'this', or for a static method whose first parameter is a reference type, the
        // first argument, so a mocked extension method is only taken over for the mock it was called on
        void LoadThis()
        {
            prologue.Add(parameters.Count > arguments.Count
                ? Instruction.Create(OpCodes.Ldarg, parameters[0])
                : arguments.Count > 0 && IsReference(arguments[0].Type)
                    ? Instruction.Create(OpCodes.Ldarg, arguments[0])
                    : OpCodes.Ldnull.ToInstruction());
        }

        prologue.Add(Instruction.CreateLdcI4(id));
        LoadThis();
        prologue.Add(Instruction.Create(OpCodes.Ldc_I8, (long)_shouldInterceptHook));
        prologue.Add(OpCodes.Conv_I.ToInstruction());
        prologue.Add(Instruction.Create(OpCodes.Calli, shouldInterceptSig));
        prologue.Add(Instruction.Create(OpCodes.Brfalse, originalStart));

        prologue.Add(Instruction.CreateLdcI4(id));
        LoadThis();
        prologue.Add(Instruction.CreateLdcI4(arguments.Count));
        prologue.Add(Instruction.Create(OpCodes.Newarr, ToTypeDefOrRef(metadata, corLib.Object)));

        for (var i = 0; i < arguments.Count; i++)
        {
            prologue.Add(OpCodes.Dup.ToInstruction());
            prologue.Add(Instruction.CreateLdcI4(i));
            prologue.Add(Instruction.Create(OpCodes.Ldarg, arguments[i]));

            if (NeedsBox(arguments[i].Type))
            {
                prologue.Add(Instruction.Create(OpCodes.Box, ToTypeDefOrRef(metadata, arguments[i].Type)));
            }

            prologue.Add(OpCodes.Stelem_Ref.ToInstruction());
        }

        prologue.Add(Instruction.Create(OpCodes.Ldc_I8, (long)_interceptHook));
        prologue.Add(OpCodes.Conv_I.ToInstruction());
        prologue.Add(Instruction.Create(OpCodes.Calli, interceptSig));

        if (signature.RetType.ElementType == ElementType.Void)
        {
            prologue.Add(OpCodes.Pop.ToInstruction());
        }
        else
        {
            prologue.Add(Instruction.Create(OpCodes.Unbox_Any, ToTypeDefOrRef(metadata, signature.RetType)));
        }

        prologue.Add(OpCodes.Ret.ToInstruction());

        for (var i = prologue.Count - 1; i >= 0; i--)
        {
            method.Body.Instructions.Insert(0, prologue[i]);
        }

        return true;
    }

    private static bool NeedsBox(TypeSig type) => type.IsValueType || type.IsGenericParameter;

    // A parameter that holds an object reference as it is: not a value type, a type parameter (which may be one), a
    // pointer or a reference. Simulacra.Isolation's SimulacrumHooks.PassesFirstArgument applies the same rule
    private static bool IsReference(TypeSig type)
    {
        type = type.RemovePinnedAndModifiers();
        return !type.IsValueType && !type.IsGenericParameter && !type.IsByRef && !type.IsPointer && !type.IsFunctionPointer
            && type.ElementType is not (ElementType.TypedByRef or ElementType.Sentinel);
    }

    private static ITypeDefOrRef ToTypeDefOrRef(InstructionOperandResolver metadata, TypeSig type)
    {
        if (type is not TypeDefOrRefSig { TypeDefOrRef: var typeDefOrRef })
        {
            return metadata.GetTypeSpec(type);
        }

        // Silhouette.IL resolves a CorLib type the module has no TypeRef for (often System.Int32: signatures use
        // element types) to a placeholder without a token. An instruction operand needs a real token, so add the TypeRef
        if (type is CorLibTypeSig && typeDefOrRef.MDToken.Rid == 0)
        {
            var fullName = typeDefOrRef.FullName;

            // Rewriting CoreLib itself (DateTime.Now): it has no reference to itself, its types are TypeDefs
            if (metadata.CorLibTypes.AssemblyRef is null)
            {
                return metadata.GetTypeDef(fullName);
            }

            var dot = fullName.LastIndexOf('.');
            return metadata.CorLibTypes.GetTypeRef(fullName[..dot], fullName[(dot + 1)..]);
        }

        return typeDefOrRef;
    }
}
