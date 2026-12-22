using System.Runtime;

namespace Nitpick.App;

/// <summary>Keeps long garbage collections away from recordings and games. All members belong to the UI thread.</summary>
internal static class MemoryCleaner
{
    private static int _recordings;
    private static bool _pending;

    /// <summary>Avoids collections that stop all threads, until <see cref="EndRecording"/> is called as often.</summary>
    internal static void BeginRecording()
    {
        if (_recordings++ == 0)
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
    }

    internal static void EndRecording()
    {
        if (--_recordings > 0)
            return;

        GCSettings.LatencyMode = GCLatencyMode.Interactive;
        if (_pending)
            Clean();
    }

    /// <summary>Gives unused memory back to Windows, after the running recording if there is one.</summary>
    internal static void Clean()
    {
        _pending = _recordings > 0;
        if (!_pending)
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
    }
}
