using System.Runtime.InteropServices;
using Silhouette;

namespace Doppelganger.Isolation.Profiler;

/// <summary>
/// What Doppelganger.Isolation calls after attaching: the profiler is already loaded in the process, so the managed
/// side loads the same library again and calls these exports directly.
/// </summary>
internal static unsafe class Exports
{
    [UnmanagedCallersOnly(EntryPoint = "doppelganger_set_hooks")]
    public static int SetHooks(nint shouldIntercept, nint intercept)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        profiler.SetHooks(shouldIntercept, intercept);
        return HResult.S_OK;
    }

    [UnmanagedCallersOnly(EntryPoint = "doppelganger_rewrite")]
    public static int Rewrite(char* modulePath, int modulePathLength, int methodToken, int methodId)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        var path = new string(modulePath, 0, modulePathLength);

        // As in Silhouette's sample, ReJIT is requested from a thread of the profiler's own runtime, not from the calling
        // thread of the instrumented runtime
        return Task.Run(() => profiler.Rewrite(path, methodToken, methodId)).Result;
    }

    [UnmanagedCallersOnly(EntryPoint = "doppelganger_last_error")]
    public static int LastError(char* buffer, int bufferLength)
    {
        var error = IsolationProfiler.Instance?.LastError ?? string.Empty;
        var length = Math.Min(error.Length, bufferLength);

        error.AsSpan(0, length).CopyTo(new Span<char>(buffer, bufferLength));
        return length;
    }
}
