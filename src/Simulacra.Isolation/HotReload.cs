using System.Reflection.Metadata;

[assembly: MetadataUpdateHandler(typeof(Simulacra.Isolation.HotReload))]

namespace Simulacra.Isolation;

// Told by Hot Reload when it has applied an edit
internal static class HotReload
{
    internal static void UpdateApplication(Type[]? updatedTypes) => ProfilerBridge.ReportEdit();
}
