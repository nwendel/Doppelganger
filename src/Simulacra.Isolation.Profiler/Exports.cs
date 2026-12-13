using System.Runtime.InteropServices;
using Silhouette;

namespace Simulacra.Isolation.Profiler;

// Called by Simulacra.Isolation after attaching. The profiler is already loaded, so the managed side loads the same
// library and calls these directly.
internal static unsafe class Exports
{
    [UnmanagedCallersOnly(EntryPoint = "simulacra_set_hooks")]
    public static int SetHooks(nint shouldIntercept, nint intercept, nint interceptGeneric, nint getOutput, nint markCall)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        profiler.SetHooks(shouldIntercept, intercept, interceptGeneric, getOutput, markCall);
        return HResult.S_OK;
    }

    [UnmanagedCallersOnly(EntryPoint = "simulacra_rewrite")]
    public static int Rewrite(char* modulePath, int modulePathLength, int methodToken, int methodId, long outputs, int typeArguments)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        var path = new string(modulePath, 0, modulePathLength);

        // Like Silhouette's sample: request ReJIT from a profiler thread, not the instrumented runtime's calling thread
        return Task.Run(() => profiler.Rewrite(path, methodToken, methodId, outputs, typeArguments)).Result;
    }

    [UnmanagedCallersOnly(EntryPoint = "simulacra_mark_calls")]
    public static int MarkCalls(char* modulePath, int modulePathLength, int callerToken, int* operandTokens, int* ids, long* wrappers, int count)
    {
        if (IsolationProfiler.Instance is not { } profiler)
        {
            return HResult.E_FAIL;
        }

        var path = new string(modulePath, 0, modulePathLength);
        var tokens = new ReadOnlySpan<int>(operandTokens, count).ToArray();
        var hookIds = new ReadOnlySpan<int>(ids, count).ToArray();
        var wrapperPointers = new ReadOnlySpan<long>(wrappers, count).ToArray();
        return Task.Run(() => profiler.MarkCalls(path, callerToken, tokens, hookIds, wrapperPointers)).Result;
    }

    [UnmanagedCallersOnly(EntryPoint = "simulacra_last_error")]
    public static int LastError(char* buffer, int bufferLength) => Copy(IsolationProfiler.Instance?.LastError, buffer, bufferLength);

    // 0 while every rewrite has been accepted
    [UnmanagedCallersOnly(EntryPoint = "simulacra_rewrite_failure")]
    public static int RewriteFailure(char* buffer, int bufferLength) => Copy(IsolationProfiler.Instance?.RewriteFailure, buffer, bufferLength);

    private static int Copy(string? text, char* buffer, int bufferLength)
    {
        text ??= string.Empty;
        var length = Math.Min(text.Length, bufferLength);

        text.AsSpan(0, length).CopyTo(new Span<char>(buffer, bufferLength));
        return length;
    }
}
