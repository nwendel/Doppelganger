using System.Collections.Concurrent;
using dnlib.DotNet;
using dnlib.DotNet.Emit;
using Silhouette;
using Silhouette.IL;

namespace Simulacra.Isolation.Profiler;

// Rewrites the methods Simulacra.Isolation asks for, through ReJIT, with one fixed prologue:
//
//     if (ShouldIntercept(id, this))
//     {
//         var result = Intercept(id, this, new object[] { arg0, arg1, ... });
//         arg1 = (T1)GetOutput(1);    // for each ref or out argument
//         return (TResult)result;
//     }
//     // original body
//
// The hooks are managed methods in Simulacra.Isolation, called through function pointers it hands over, so the
// rewritten module needs no reference to Simulacra. All decisions (which instance, which replacement) are made by
// the hooks; the profiler only rewrites. A static method passes its first argument in place of this when that is
// an object reference, and null otherwise. By-reference arguments are passed as the values they point to; the managed
// side says which of them are assigned afterwards (ref and out, not in), and keeps their values for GetOutput, as the
// prologue has no local to hold the array in. A generic method calls InterceptGeneric instead, which also takes
// new RuntimeTypeHandle[] { typeof(T1).TypeHandle, ... } for its own type parameters, so the managed side knows the
// instantiation that was called.
[Profiler("5D0B4A3E-8F0C-4C3B-9C55-7E2B1D3C9A61")]
internal sealed unsafe class IsolationProfiler : CorProfilerCallback5Base
{
    private readonly ConcurrentDictionary<(ModuleId Module, int Token), (int Id, long Outputs)> _methodIds = new();

    private nint _shouldInterceptHook;
    private nint _interceptHook;
    private nint _interceptGenericHook;
    private nint _getOutputHook;

    public static IsolationProfiler? Instance { get; private set; }

    public string? LastError { get; private set; }

    protected override HResult Initialize(int iCorProfilerInfoVersion)
    {
        // Also works when loaded at startup via CORECLR_* variables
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

        // ReJIT is one of the few things that can still be enabled after attach
        return ICorProfilerInfo.SetEventMask(COR_PRF_MONITOR.COR_PRF_ENABLE_REJIT);
    }

    public void SetHooks(nint shouldIntercept, nint intercept, nint interceptGeneric, nint getOutput)
    {
        _shouldInterceptHook = shouldIntercept;
        _interceptHook = intercept;
        _interceptGenericHook = interceptGeneric;
        _getOutputHook = getOutput;
    }

    // outputs has a bit for each argument, by position, that is assigned after the call
    public HResult Rewrite(string modulePath, int methodToken, int methodId, long outputs)
    {
        var moduleId = FindModule(modulePath);

        if (moduleId is null)
        {
            LastError = $"Module not loaded: {modulePath}";
            return HResult.E_FAIL;
        }

        _methodIds[(moduleId.Value, methodToken)] = (methodId, outputs);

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
        if (!_methodIds.TryGetValue((moduleId, methodId.Value), out var hooked))
        {
            return HResult.S_OK;
        }

        try
        {
            var rewriter = IlRewriter.CreateForReJit(ICorProfilerInfo3, functionControl);
            using var method = rewriter.Import(moduleId, methodId);

            if (AddPrologue(method, methodId, hooked.Id, hooked.Outputs))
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

    private bool AddPrologue(Method method, MdMethodDef methodDef, int id, long outputs)
    {
        var metadata = method.Metadata;
        var corLib = metadata.CorLibTypes;
        var signature = ((MethodDef)metadata.ResolveMethod(methodDef)).MethodSig;
        var parameters = metadata.ReadParameters(methodDef);
        var arguments = parameters.Where(p => !p.IsHiddenThisParameter).ToList();
        var typeArgumentCount = signature.Generic ? (int)signature.GenParamCount : 0;

        // Value-type instance methods aren't checked here ('this' would be a managed pointer); the managed side only
        // accepts class methods
        var getOutputSig = MethodSig.CreateStatic(corLib.Object, corLib.Int32);
        var shouldInterceptSig = MethodSig.CreateStatic(corLib.Boolean, corLib.Int32, corLib.Object);
        var interceptSig = MethodSig.CreateStatic(corLib.Object, corLib.Int32, corLib.Object, new SZArraySig(corLib.Object));

        // A generic method also passes its type arguments, as the instantiation was called with them: ldtoken of a
        // method type parameter gives the exact type even in code shared by reference types
        ITypeDefOrRef? typeHandle = null;
        if (typeArgumentCount > 0)
        {
            typeHandle = GetCorLibType(metadata, "System", "RuntimeTypeHandle");
            interceptSig = MethodSig.CreateStatic(corLib.Object, corLib.Int32, corLib.Object, new SZArraySig(corLib.Object), new SZArraySig(new ValueTypeSig(typeHandle)));
        }

        var originalStart = method.Body.Instructions[0];
        var prologue = new List<Instruction>();

        // 'this', or for a static whose first parameter is a reference type, the first argument, so a mocked extension
        // method only applies to its own mock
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

            // A by-reference argument is passed as the value it points to
            var type = arguments[i].Type;
            if (GetReferent(type) is { } referent)
            {
                type = referent;
                prologue.Add(Instruction.Create(OpCodes.Ldobj, ToTypeDefOrRef(metadata, type)));
            }

            if (NeedsBox(type))
            {
                prologue.Add(Instruction.Create(OpCodes.Box, ToTypeDefOrRef(metadata, type)));
            }

            prologue.Add(OpCodes.Stelem_Ref.ToInstruction());
        }

        if (typeHandle is not null)
        {
            prologue.Add(Instruction.CreateLdcI4(typeArgumentCount));
            prologue.Add(Instruction.Create(OpCodes.Newarr, typeHandle));
            for (var i = 0; i < typeArgumentCount; i++)
            {
                prologue.Add(OpCodes.Dup.ToInstruction());
                prologue.Add(Instruction.CreateLdcI4(i));
                prologue.Add(Instruction.Create(OpCodes.Ldtoken, metadata.GetTypeSpec(new GenericMVar((uint)i))));
                prologue.Add(Instruction.Create(OpCodes.Stelem, typeHandle));
            }
        }

        prologue.Add(Instruction.Create(OpCodes.Ldc_I8, (long)(typeHandle is null ? _interceptHook : _interceptGenericHook)));
        prologue.Add(OpCodes.Conv_I.ToInstruction());
        prologue.Add(Instruction.Create(OpCodes.Calli, interceptSig));

        // The result stays on the stack below
        for (var i = 0; i < arguments.Count; i++)
        {
            if (i >= 64 || (outputs & (1L << i)) == 0 || GetReferent(arguments[i].Type) is not { } referent)
            {
                continue;
            }

            var type = ToTypeDefOrRef(metadata, referent);
            prologue.Add(Instruction.Create(OpCodes.Ldarg, arguments[i]));
            prologue.Add(Instruction.CreateLdcI4(i));
            prologue.Add(Instruction.Create(OpCodes.Ldc_I8, (long)_getOutputHook));
            prologue.Add(OpCodes.Conv_I.ToInstruction());
            prologue.Add(Instruction.Create(OpCodes.Calli, getOutputSig));
            prologue.Add(Instruction.Create(OpCodes.Unbox_Any, type));
            prologue.Add(Instruction.Create(OpCodes.Stobj, type));
        }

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

    // What a by-reference parameter points to, or null for one passed by value
    private static TypeSig? GetReferent(TypeSig type)
        => type.RemovePinnedAndModifiers() is ByRefSig { Next: var referent } ? referent.RemovePinnedAndModifiers() : null;

    // Same rule as SimulacrumHooks.PassesFirstArgument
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

        // Silhouette.IL gives CorLib types the module has no TypeRef for (often Int32) a placeholder without a token;
        // operands need a real one
        if (type is CorLibTypeSig && typeDefOrRef.MDToken.Rid == 0)
        {
            var fullName = typeDefOrRef.FullName;
            var dot = fullName.LastIndexOf('.');
            return GetCorLibType(metadata, fullName[..dot], fullName[(dot + 1)..]);
        }

        return typeDefOrRef;
    }

    // Rewriting CoreLib itself (DateTime.Now): its types are TypeDefs
    private static ITypeDefOrRef GetCorLibType(InstructionOperandResolver metadata, string @namespace, string name)
        => metadata.CorLibTypes.AssemblyRef is null
            ? metadata.GetTypeDef($"{@namespace}.{name}")
            : metadata.CorLibTypes.GetTypeRef(@namespace, name);
}
