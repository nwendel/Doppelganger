namespace Doppelganger.Tests.Contracts;

public interface IDynamicService
{
    dynamic Echo(dynamic value, int marker);

    bool TryGet(int key, out dynamic value);

    void Swap(ref dynamic value);

    string Read(in dynamic value);
}
