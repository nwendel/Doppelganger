namespace Simulacra.Tests.Contracts;

public interface IGenericMethods
{
    T Echo<T>(T value);

    T? Find<T>(string key);

    TValue? FindStruct<TValue>(string key)
        where TValue : struct;

    TClass? FindClass<TClass>(string key)
        where TClass : class;

    void Process<T>(T[] items, IList<T> list, Dictionary<string, T?> map)
        where T : IComparable<T>;

    TOut Convert<TIn, TOut>(TIn input)
        where TIn : notnull
        where TOut : new();
}
