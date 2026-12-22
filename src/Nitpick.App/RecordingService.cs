using System.Diagnostics;
using System.Runtime;
using Nitpick.Capture;
using Nitpick.Imaging;
using Nitpick.Recording;

namespace Nitpick.App;

/// <summary>Runs recordings from command to saved file. All members belong to the UI thread.</summary>
internal sealed class RecordingService(CaptureService captures, Notifier notifier) : IDisposable
{
    private ScreenRecorder? _recorder;
    private Task _running = Task.CompletedTask;
    private bool _choosing;

    /// <summary>A recording started or ended.</summary>
    internal event Action? Changed;

    internal bool IsRecording => _recorder is not null;

    /// <summary>Starts a recording, or stops the running one. Completes when that is done and the file is saved.</summary>
    internal async Task ToggleAsync(CaptureCommand command, AppSettings settings)
    {
        if (IsRecording)
        {
            await StopAsync();
            return;
        }

        if (_choosing)
            return;

        _choosing = true;
        Job? job;
        try
        {
            job = await PrepareAsync(command, settings);
        }
        finally
        {
            _choosing = false;
        }

        if (job is not null)
        {
            _running = RunAsync(job, settings);
            await _running;
        }
    }

    /// <summary>Stops the running recording and waits until its file is saved.</summary>
    internal Task StopAsync()
    {
        _recorder?.Stop();

        // Whoever started the recording reports its errors.
        return _running.ContinueWith(static _ => { }, TaskScheduler.Default);
    }

    public void Dispose() => _recorder?.Dispose();

    private async Task<Job?> PrepareAsync(CaptureCommand command, AppSettings settings)
    {
        if (await captures.ChooseRecordingAreaAsync(command, settings) is not { } chosen)
            return null;

        MonitorInfo monitor = RecordingArea.ChooseMonitor(chosen.Monitors, chosen.Area);
        PixelRect area = RecordingArea.Fit(chosen.Area, monitor.Bounds);
        string path = CaptureFileNames.ChooseRecording(settings, chosen.Game?.Name, DateTime.Now);
        return new Job(path, monitor, area, chosen.GameProcessId, chosen.InFullscreenGame);
    }

    private async Task RunAsync(Job job, AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(job.Path)!);
        string unfinished = Path.ChangeExtension(job.Path, ".unfinished.mp4");

        // Nothing is drawn over a fullscreen game, because that can cost it performance. The sound tells instead.
        if (job.InFullscreenGame && settings.PlaySound)
            CaptureService.PlaySound(settings.SoundFile);

        RecordingSettings recording = settings.Recording;
        SoundSource sound = recording.Sound == SoundSource.App && job.GameProcessId is null ? SoundSource.All : recording.Sound;
        GCLatencyMode latency = GCSettings.LatencyMode;
        RecordingStatistics statistics;
        TimeSpan length;
        try
        {
            // Garbage collections that stop all threads for long would leave gaps in the recording.
            GCSettings.LatencyMode = GCLatencyMode.SustainedLowLatency;
            using var recorder = new ScreenRecorder(new RecordingOptions(
                unfinished, job.Monitor, job.Area, recording.FramesPerSecond, recording.IncludeCursor, sound, job.GameProcessId, recording.Microphone));
            _recorder = recorder;
            Changed?.Invoke();
            using RecordingIndicator? indicator = job.InFullscreenGame
                ? null
                : new RecordingIndicator(job.Area, job.Monitor, () => recorder.Elapsed, recorder.Stop);
            using Process? game = StopWithGame(job.GameProcessId, recorder);
            statistics = await recorder.Completion;
            length = recorder.Elapsed;
        }
        catch
        {
            // A file that was not completed cannot be played.
            File.Delete(unfinished);
            throw;
        }
        finally
        {
            _recorder = null;
            GCSettings.LatencyMode = latency;
            Changed?.Invoke();
        }

        File.Move(unfinished, job.Path);
        Log.Write($"Recorded {job.Area.Width}x{job.Area.Height}, {recording.FramesPerSecond} fps, sound {sound}, microphone {recording.Microphone}, " +
            $"{statistics}: {job.Path}");
        if (settings.PlaySound)
            CaptureService.PlaySound(settings.SoundFile);
        if (settings.ShowNotification)
            notifier.ShowRecording(job.Path, length);
    }

    /// <summary>Ends the recording with the game, so it does not continue with the desktop.</summary>
    private static Process? StopWithGame(int? processId, ScreenRecorder recorder)
    {
        if (processId is not { } id)
            return null;

        try
        {
            Process process = Process.GetProcessById(id);
            process.EnableRaisingEvents = true;
            process.Exited += (_, _) => recorder.Stop();
            return process;
        }
        catch (Exception exception)
        {
            // Protected games refuse access. The user can still stop the recording.
            Log.Write($"The recording will not stop with the game: {exception.Message}");
            return null;
        }
    }

    /// <param name="Path">Where the finished recording is saved.</param>
    /// <param name="GameProcessId">The recorded game, or null.</param>
    private sealed record Job(string Path, MonitorInfo Monitor, PixelRect Area, int? GameProcessId, bool InFullscreenGame);
}
