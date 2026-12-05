using System.Collections.Concurrent;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;

namespace Simulacra.Isolation;

// The user's own code, and the calls it makes. Own assemblies are the code under test: the test project's project
// references, which Simulacra.Isolation.targets writes into the test assembly as
// [AssemblyMetadata("Simulacra.Isolation.OwnCode", name)]. The test project itself is written as
// "Simulacra.Isolation.TestCode". Their IL is scanned once for call and ldftn instructions. A hooked method's call sites
// there get a marker from the profiler, so its prologue can tell those calls from the ones of the test framework, .NET or
// packages: the method's id in own code, and the id negated in test code, whose calls run the real code but are counted.
// Where own or test code takes the method's address (a method group, such as Where(File.Exists)), it takes a wrapper's
// instead, which marks and then calls the method.
internal static class OwnCode
{
    private const string _ownKey = "Simulacra.Isolation.OwnCode";
    private const string _testKey = "Simulacra.Isolation.TestCode";
    private const BindingFlags _allDeclared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly Lazy<(Assembly Assembly, bool Test)[]> _assemblies = new(FindAssemblies);
    private static readonly Lazy<Dictionary<MethodBase, List<CallSite>>> _callSites = new(Scan);
    private static readonly Lazy<string?> _editable = new(FindEditable);
    private static readonly ConcurrentDictionary<int, bool> _marked = new();
    private static readonly Lock _lock = new();
    private static readonly Dictionary<short, OpCode> _opCodes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(static f => (OpCode)f.GetValue(null)!)
        .ToDictionary(static o => o.Value);

    private static readonly ConcurrentDictionary<RuntimeMethodHandle, MethodInfo> _wrapped = new();

    private static ModuleBuilder? _wrappers;
    private static int _wrapperCount;

    // An own or test assembly that Hot Reload can edit (DOTNET_MODIFIABLE_ASSEMBLIES=debug on a Debug build), or null. The
    // runtime doesn't let a profiler rewrite such code, so its calls can't be marked.
    public static string? Editable => _editable.Value;

    // The statics of type, its accessors included, that own or test code calls or takes the address of. A generic method
    // is given as its definition.
    public static IEnumerable<MethodInfo> CalledStaticsOf(Type type)
        => _callSites.Value.Keys.OfType<MethodInfo>().Where(m => m.IsStatic && m.DeclaringType == type);

    // The method a wrapper calls, or method itself
    public static MethodInfo Unwrap(MethodInfo method) => _wrapped.TryGetValue(method.MethodHandle, out var target) ? target : method;

    // Whether own or test code calls method. A generic method as its definition.
    public static bool Calls(MethodBase method) => _callSites.Value.ContainsKey(method);

    // Makes the profiler mark every call of method in own and test code, once per hooked method
    public static void MarkCallers(SimulacrumHooks.HookedMethod method)
    {
        if (!_marked.TryAdd(method.Id, true) || !_callSites.Value.TryGetValue(method.Method, out var sites))
        {
            return;
        }

        lock (_lock)
        {
            foreach (var caller in sites.GroupBy(static s => s.Caller))
            {
                var id = caller.First().Test ? -method.Id : method.Id;
                var bySite = caller.GroupBy(static s => s.Token).Select(t => (Token: t.Key, Wrapper: t.FirstOrDefault(static s => s.Target is not null)?.Target)).ToArray();
                ProfilerBridge.MarkCalls(
                    caller.Key,
                    [.. bySite.Select(static s => s.Token)],
                    [.. bySite.Select(_ => id)],
                    [.. bySite.Select(s => s.Wrapper is null ? 0L : CreateWrapper(s.Wrapper, id))]);
            }
        }
    }

    private static string? FindEditable()
        => MetadataUpdater.IsSupported
            ? _assemblies.Value.Select(static a => a.Assembly).FirstOrDefault(static a => a.GetCustomAttribute<DebuggableAttribute>()?.IsJITOptimizerDisabled == true)?.GetName().Name
            : null;

    // A project that is both is own code
    private static (Assembly Assembly, bool Test)[] FindAssemblies()
    {
        var names = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies().Append(Assembly.GetEntryAssembly()).OfType<Assembly>())
        {
            foreach (var metadata in assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
            {
                if (metadata.Value is { Length: > 0 } name)
                {
                    if (metadata.Key == _ownKey)
                    {
                        names[name] = false;
                    }
                    else if (metadata.Key == _testKey)
                    {
                        names.TryAdd(name, true);
                    }
                }
            }
        }

        var assemblies = new List<(Assembly, bool)>();
        foreach (var (name, test) in names)
        {
            try
            {
                assemblies.Add((Assembly.Load(name), test));
            }
#pragma warning disable CA1031 // A project reference that can't be loaded has no code that can run
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        }

        return [.. assemblies];
    }

    private static Dictionary<MethodBase, List<CallSite>> Scan()
    {
        var sites = new Dictionary<MethodBase, List<CallSite>>(MethodComparer.Instance);
        foreach (var (assembly, test) in _assemblies.Value)
        {
            foreach (var type in GetTypes(assembly))
            {
                foreach (var method in type.GetMethods(_allDeclared).Cast<MethodBase>().Concat(type.GetConstructors(_allDeclared)))
                {
                    Scan(method, test, sites);
                }
            }
        }

        return sites;
    }

    private static IEnumerable<Type> GetTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return exception.Types.OfType<Type>();
        }
    }

    // Calls through delegates the user's code got elsewhere, and calls made by reflection, are not seen
    private static void Scan(MethodBase caller, bool test, Dictionary<MethodBase, List<CallSite>> sites)
    {
        byte[]? il;
        try
        {
            il = caller.GetMethodBody()?.GetILAsByteArray();
        }
#pragma warning disable CA1031 // Without a body there is nothing to scan
        catch (Exception)
#pragma warning restore CA1031
        {
            return;
        }

        if (il is null)
        {
            return;
        }

        var typeArguments = caller.DeclaringType is { IsGenericType: true } declaring ? declaring.GetGenericArguments() : null;
        var methodArguments = caller is MethodInfo { IsGenericMethod: true } ? caller.GetGenericArguments() : null;
        var position = 0;
        while (position < il.Length)
        {
            short value = il[position++];
            if (value == 0xFE && position < il.Length)
            {
                value = (short)(0xFE00 | il[position++]);
            }

            if (!_opCodes.TryGetValue(value, out var opCode))
            {
                return;
            }

            if ((opCode == OpCodes.Call || opCode == OpCodes.Ldftn) && Resolve(caller.Module, BitConverter.ToInt32(il, position), typeArguments, methodArguments) is { } called)
            {
                var token = BitConverter.ToInt32(il, position);

                // A method group gets a wrapper for exactly the method it names, which needs closed types
                var target = opCode == OpCodes.Ldftn && called is MethodInfo { IsStatic: true, ContainsGenericParameters: false } named ? named : null;
                var definition = called is MethodInfo { IsGenericMethod: true } generic ? generic.GetGenericMethodDefinition() : called;
                if (!sites.TryGetValue(definition, out var list))
                {
                    sites[definition] = list = [];
                }

                list.Add(new CallSite(caller, token, target, test));
            }

            position += OperandSize(opCode, il, position);
        }
    }

    private static MethodBase? Resolve(Module module, int token, Type[]? typeArguments, Type[]? methodArguments)
    {
        try
        {
            return module.ResolveMethod(token, typeArguments, methodArguments);
        }
#pragma warning disable CA1031 // A call to something that can't be resolved can't be to a hooked method
        catch (Exception)
#pragma warning restore CA1031
        {
            return null;
        }
    }

    private static int OperandSize(OpCode opCode, byte[] il, int position)
        => opCode.OperandType switch
        {
            OperandType.InlineNone => 0,
            OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
            OperandType.InlineVar => 2,
            OperandType.InlineI8 or OperandType.InlineR => 8,
            OperandType.InlineSwitch => 4 + (4 * BitConverter.ToInt32(il, position)),
            _ => 4,
        };

    // A static method with target's signature that marks the call for id, then calls target through its function
    // pointer, which follows the rewritten code and needs no access to it. A negative id marks a call from test code.
    private static long CreateWrapper(MethodInfo target, int id)
    {
        _wrappers ??= AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Simulacra.Isolation.MethodGroups"), AssemblyBuilderAccess.Run).DefineDynamicModule("MethodGroups");
        var parameters = target.GetParameters().Select(static p => p.ParameterType).ToArray();
        var type = _wrappers.DefineType($"Wrapper{++_wrapperCount}", TypeAttributes.Public | TypeAttributes.Abstract | TypeAttributes.Sealed);
        var wrapper = type.DefineMethod(target.Name, MethodAttributes.Public | MethodAttributes.Static, target.ReturnType, parameters);
        var il = wrapper.GetILGenerator();
        il.Emit(OpCodes.Ldc_I4, id);
        il.Emit(OpCodes.Ldc_I8, (long)ProfilerBridge.MarkOwnCallPointer);
        il.Emit(OpCodes.Conv_I);
        il.EmitCalli(OpCodes.Calli, CallingConventions.Standard, typeof(void), [typeof(int)], null);
        for (var i = 0; i < parameters.Length; i++)
        {
            il.Emit(OpCodes.Ldarg, i);
        }

        il.Emit(OpCodes.Ldc_I8, (long)target.MethodHandle.GetFunctionPointer());
        il.Emit(OpCodes.Conv_I);
        il.EmitCalli(OpCodes.Calli, CallingConventions.Standard, target.ReturnType, parameters, null);
        il.Emit(OpCodes.Ret);
        var created = type.CreateType().GetMethod(target.Name)!;
        _wrapped[created.MethodHandle] = target;
        return created.MethodHandle.GetFunctionPointer();
    }

    // Target is the method a method group names, for its wrapper; Test is for a caller in the test project
    private sealed record CallSite(MethodBase Caller, int Token, MethodInfo? Target, bool Test);

    // The same method reflected through different types is one method
    private sealed class MethodComparer : IEqualityComparer<MethodBase>
    {
        public static readonly MethodComparer Instance = new();

        public bool Equals(MethodBase? x, MethodBase? y)
            => ReferenceEquals(x, y) || (x is not null && y is not null && x.MetadataToken == y.MetadataToken && x.Module == y.Module);

        public int GetHashCode(MethodBase obj) => HashCode.Combine(obj.MetadataToken, obj.Module);
    }
}
