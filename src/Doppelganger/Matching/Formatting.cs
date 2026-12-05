using System.Reflection;

namespace Doppelganger.Matching;

internal static class Formatting
{
    private static readonly Dictionary<Type, string> _keywords = new()
    {
        [typeof(bool)] = "bool",
        [typeof(byte)] = "byte",
        [typeof(char)] = "char",
        [typeof(decimal)] = "decimal",
        [typeof(double)] = "double",
        [typeof(float)] = "float",
        [typeof(int)] = "int",
        [typeof(long)] = "long",
        [typeof(object)] = "object",
        [typeof(short)] = "short",
        [typeof(string)] = "string",
    };

    public static string TypeName(Type type)
    {
        if (_keywords.TryGetValue(type, out var keyword))
        {
            return keyword;
        }

        if (Nullable.GetUnderlyingType(type) is { } underlying)
        {
            return TypeName(underlying) + "?";
        }

        if (type.IsArray)
        {
            return TypeName(type.GetElementType()!) + "[]";
        }

        if (!type.IsGenericType)
        {
            return type.Name;
        }

        var name = type.Name[..type.Name.IndexOf('`', StringComparison.Ordinal)];
        return $"{name}<{string.Join(", ", type.GetGenericArguments().Select(TypeName))}>";
    }

    public static string Value(object? value) => value switch
    {
        null => "null",
        string text => $"\"{text}\"",
        char character => $"'{character}'",
        bool boolean => boolean ? "true" : "false",
        _ => value.ToString() ?? value.GetType().Name,
    };

    // DateTime.Now, File.Exists: a method by its name, an accessor by its property's
    public static string Member(MethodInfo method)
    {
        var name = method.IsSpecialName && (method.Name.StartsWith("get_", StringComparison.Ordinal) || method.Name.StartsWith("set_", StringComparison.Ordinal))
            ? method.Name[4..]
            : method.Name;
        return $"{TypeName(method.DeclaringType!)}.{name}";
    }

    // ICalculator.Add(1, 2), ICalculator.Name = "x". Extension calls read as the static: Enumerable.Any<int>().
    public static string Call(MethodInfo method, IReadOnlyList<string> arguments, bool extension = false)
    {
        var owner = TypeName(method.DeclaringType!);
        if (extension && method.Name.StartsWith("get_", StringComparison.Ordinal) && arguments.Count == 0)
        {
            return $"{owner}.{method.Name[4..]}";
        }

        var property = Accessors.FindProperty(method);

        // The accessors of a C# 14 static extension property compile to methods of the declaring static class, which
        // has no property of that name: DateTimeExtensions.Tomorrow for get_Tomorrow
        if (property is null && method is { IsStatic: true, DeclaringType: { IsAbstract: true, IsSealed: true } })
        {
            if (method.Name.StartsWith("get_", StringComparison.Ordinal) && arguments.Count == 0)
            {
                return $"{owner}.{method.Name[4..]}";
            }

            if (method.Name.StartsWith("set_", StringComparison.Ordinal) && arguments.Count == 1)
            {
                return $"{owner}.{method.Name[4..]} = {arguments[0]}";
            }
        }

        if (property is not null)
        {
            var isSetter = Accessors.IsSameMethod(property.SetMethod, method);
            var indexCount = isSetter ? arguments.Count - 1 : arguments.Count;
            var name = indexCount > 0
                ? $"{owner}[{string.Join(", ", arguments.Take(indexCount))}]"
                : $"{owner}.{property.Name}";

            return isSetter ? $"{name} = {arguments[^1]}" : name;
        }

        if (Accessors.FindEvent(method) is { } @event)
        {
            var isAdd = Accessors.IsSameMethod(@event.AddMethod, method);
            return $"{owner}.{@event.Name} {(isAdd ? "+=" : "-=")} {arguments[0]}";
        }

        var typeArguments = method.IsGenericMethod
            ? $"<{string.Join(", ", method.GetGenericArguments().Select(TypeName))}>"
            : string.Empty;

        return $"{owner}.{method.Name}{typeArguments}({string.Join(", ", arguments)})";
    }
}
