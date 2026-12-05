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
//
// It also rewrites the callers in the user's code that Simulacra.Isolation names: before each call of a hooked method
// it inserts MarkOwnCall(id), or MarkOwnCall(-id) in the test project, so the prologue can tell those calls from the
// ones other code makes, and it replaces ldftn of a hooked method with the address of a wrapper that marks and then
// calls it. Inlining is disabled in those callers, as an inlined method would skip its prologue.
[Profiler("5D0B4A3E-8F0C-4C3B-9C55-7E2B1D3C9A61")]
internal sealed unsafe class IsolationProfiler : CorProfilerCallback5Base
{
    // CORPROF_E_MODULE_IS_ENC
    private const int _moduleIsEnc = unchecked((int)0x8013138A);

    private readonly ConcurrentDictionary<(ModuleId Module, int Token), (int Id, long Outputs)> _methodIds = new();

    // The call sites in the user's own code, by caller: the tokens its call and ldftn instructions use for a hooked method,
    // with the method's id and the wrapper that marks a call of it (see MarkCalls)
    private readonly ConcurrentDictionary<(ModuleId Module, int Token), Dictionary<int, (int Id, long Wrapper)>> _callSites = new();

    private nint _shouldInterceptHook;
    private nint _interceptHook;
    private nint _interceptGenericHook;
    private nint _getOutputHook;
    private nint _markOwnCallHook;

    public static IsolationProfiler? Instance { get; private set; }

    public string? LastError { get; private set; }

    // The first method the runtime refused to ReJIT, or whose rewrite failed, or null. Its calls then run unchanged, so
    // the managed side reports it instead of letting a mock silently see nothing. Not returned by Rewrite and MarkCalls:
    // the runtime may report it later, and MarkCalls runs in module initializers, which must not throw.
    public string? RewriteFailure { get; private set; }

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

    public void SetHooks(nint shouldIntercept, nint intercept, nint interceptGeneric, nint getOutput, nint markOwnCall)
    {
        _markOwnCallHook = markOwnCall;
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

    // Marks the calls in caller, a method of the user's own code, whose operand is one of operandTokens, then ReJITs the
    // caller. Adds to what was marked in it before. wrappers has, for each token, a function pointer that stands in for
    // the method where code takes its address (a method group), or 0.
    public HResult MarkCalls(string modulePath, int callerToken, int[] operandTokens, int[] ids, long[] wrappers)
    {
        var moduleId = FindModule(modulePath);

        if (moduleId is null)
        {
            LastError = $"Module not loaded: {modulePath}";
            return HResult.E_FAIL;
        }

        var sites = _callSites.GetOrAdd((moduleId.Value, callerToken), _ => []);
        lock (sites)
        {
            for (var i = 0; i < operandTokens.Length; i++)
            {
                sites[operandTokens[i]] = (ids[i], wrappers[i] != 0 ? wrappers[i] : sites.GetValueOrDefault(operandTokens[i]).Wrapper);
            }
        }

        return ICorProfilerInfo4.RequestReJIT([moduleId.Value], [new MdMethodDef(callerToken)]);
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
        var isHooked = _methodIds.TryGetValue((moduleId, methodId.Value), out var hooked);
        var hasCallSites = _callSites.TryGetValue((moduleId, methodId.Value), out var sites);

        if (!isHooked && !hasCallSites)
        {
            return HResult.S_OK;
        }

        try
        {
            var rewriter = IlRewriter.CreateForReJit(ICorProfilerInfo3, functionControl);
            using var method = rewriter.Import(moduleId, methodId);

            // Call sites first: the prologue jumps to the method's first instruction, which may be a marked call. A caller
            // can itself be hooked, such as a static of the user's own class.
            if (hasCallSites)
            {
                Dictionary<int, (int Id, long Wrapper)> copy;
                lock (sites!)
                {
                    copy = new(sites);
                }

                MarkCalls(method, copy);

                // A hooked method inlined into its caller would run its original IL, without the prologue that reads
                // the marker
                functionControl.SetCodegenFlags(COR_PRF_CODEGEN_FLAGS.COR_PRF_CODEGEN_DISABLE_INLINING);
            }

            if (isHooked)
            {
                AddPrologue(method, methodId, hooked.Id, hooked.Outputs);
            }

            rewriter.Export(method);
        }
#pragma warning disable CA1031 // An exception must not cross the COM boundary; the method then simply runs unchanged
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LastError = $"Rewriting 0x{methodId.Value:x8} failed: {ex}";
            RewriteFailure ??= $"The isolation profiler failed to rewrite {DescribeMethod(moduleId, methodId)}, so its calls run unchanged and non-virtual members, sealed classes and statics can't be mocked reliably: {ex.Message}";
        }

        return HResult.S_OK;
    }

    // The runtime refuses some methods outright: those of a module Hot Reload or Edit and Continue can edit
    // (CORPROF_E_MODULE_IS_ENC), among others
    protected override HResult ReJITError(ModuleId moduleId, MdMethodDef methodId, FunctionId functionId, HResult hrStatus)
    {
        RewriteFailure ??= (int)hrStatus == _moduleIsEnc
            ? $"The runtime doesn't let the isolation profiler rewrite {DescribeMethod(moduleId, methodId)}, as Hot Reload or Edit and Continue can edit its module, so non-virtual members, sealed classes and statics can't be mocked. Turn off Hot Reload (or Edit and Continue) for test runs, or build the tests in Release."
            : $"The runtime refused to let the isolation profiler rewrite {DescribeMethod(moduleId, methodId)} (0x{(int)hrStatus:x8}), so its calls run unchanged and non-virtual members, sealed classes and statics can't be mocked reliably.";
        return HResult.S_OK;
    }

    // Module file name and token: the profiler has no cheap way to the method's name
    private string DescribeMethod(ModuleId moduleId, MdMethodDef methodId)
    {
        var (result, moduleInfo) = ICorProfilerInfo.GetModuleInfo(moduleId);
        var module = result.IsOK ? Path.GetFileName(moduleInfo.ModuleName) : "an unknown module";
        return $"method 0x{methodId.Value:x8} of {module}";
    }

    // A call of a hooked method gets MarkOwnCall(id) right in front of it, so its prologue knows the call comes from the
    // user's own code. The arguments are already on the stack and stay there. The call instruction itself becomes the
    // first inserted one, so branches and exception handler boundaries that point at the call still run the marker. Taking
    // the method's address (ldftn, a method group) takes the wrapper's instead, which marks and then calls the method.
    private void MarkCalls(Method method, Dictionary<int, (int Id, long Wrapper)> sites)
    {
        var markSig = MethodSig.CreateStatic(method.Metadata.CorLibTypes.Void, method.Metadata.CorLibTypes.Int32);
        var instructions = method.Body.Instructions;

        // Inserting moves branch targets, which may then be out of reach of a short branch
        method.Body.SimplifyBranches();

        for (var i = 0; i < instructions.Count; i++)
        {
            var instruction = instructions[i];
            if (instruction.OpCode.Code is not (Code.Call or Code.Ldftn) || instruction.Operand is not IMethod target || !sites.TryGetValue((int)target.MDToken.Raw, out var site))
            {
                continue;
            }

            // A prefix (constrained., tail.) must stay right in front of its call
            if (i > 0 && instructions[i - 1].OpCode.OpCodeType == OpCodeType.Prefix)
            {
                continue;
            }

            if (instruction.OpCode.Code == Code.Ldftn)
            {
                if (site.Wrapper != 0)
                {
                    instruction.OpCode = OpCodes.Ldc_I8;
                    instruction.Operand = site.Wrapper;
                    instructions.Insert(i + 1, OpCodes.Conv_I.ToInstruction());
                    i++;
                }

                continue;
            }

            var call = new Instruction(instruction.OpCode, instruction.Operand);
            instruction.OpCode = OpCodes.Ldc_I4;
            instruction.Operand = site.Id;
            instructions.Insert(i + 1, Instruction.Create(OpCodes.Ldc_I8, (long)_markOwnCallHook));
            instructions.Insert(i + 2, OpCodes.Conv_I.ToInstruction());
            instructions.Insert(i + 3, Instruction.Create(OpCodes.Calli, markSig));
            instructions.Insert(i + 4, call);
            i += 4;
        }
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
