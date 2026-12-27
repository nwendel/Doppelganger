using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;

namespace Simulacra.Isolation.Tests;

public class WithoutProfilerTests
{
    [Fact]
    public async Task AttributedMethod_ProfilerNotLoaded_ModuleFailsToRun()
    {
        var cancellationToken = TestContext.Current.CancellationToken;

        // This test assembly, run without the startup hook that attaches the profiler. --help runs no tests, should the
        // module ever run without its attributed methods.
        var assembly = typeof(WithoutProfilerTests).Assembly.Location;
        var config = JsonNode.Parse(await File.ReadAllTextAsync(Path.ChangeExtension(assembly, ".runtimeconfig.json"), cancellationToken))!;
        config["runtimeOptions"]!["configProperties"]!.AsObject().Remove("STARTUP_HOOKS");
        var runtimeConfig = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.runtimeconfig.json");
        await File.WriteAllTextAsync(runtimeConfig, config.ToJsonString(), cancellationToken);
        try
        {
            var start = new ProcessStartInfo(GetDotnetPath())
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add("exec");
            start.ArgumentList.Add("--runtimeconfig");
            start.ArgumentList.Add(runtimeConfig);
            start.ArgumentList.Add("--depsfile");
            start.ArgumentList.Add(Path.ChangeExtension(assembly, ".deps.json"));
            start.ArgumentList.Add(assembly);
            start.ArgumentList.Add("--help");
            start.Environment.Remove("DOTNET_STARTUP_HOOKS");

            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var error = process.StandardError.ReadToEndAsync(cancellationToken);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw;
            }

            var text = await output.ConfigureAwait(true) + await error.ConfigureAwait(true);
            Assert.NotEqual(0, process.ExitCode);
            Assert.Contains("Simulacra.Isolation.Tests.Memoized.Square has [Memoize], but its calls can't be intercepted: The isolation startup hook did not run", text, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(runtimeConfig);
        }
    }

    // The runtime sits in shared/Microsoft.NETCore.App/<version> under the dotnet root
    private static string GetDotnetPath()
        => Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet"));
}
