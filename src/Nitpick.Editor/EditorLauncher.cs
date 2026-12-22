using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Nitpick.Editor.Clips;
using Nitpick.Editor.Ui;

namespace Nitpick.Editor;

/// <summary>Opens editor windows on a thread of their own, so the tray app and hotkeys never wait for them.</summary>
public static class EditorLauncher
{
    private static readonly Dictionary<IEditorHost, EditorWindow> Windows = [];
    private static readonly Lazy<Dispatcher> EditorThread = new(Start);
    private static ClipWindow? _clips;
    private static Action<Exception>? _onError;
    private static string? _lastError;

    /// <summary>Opens an editor, or brings the existing one for this capture to the front.</summary>
    /// <param name="preferencesPath">Where tool settings are remembered.</param>
    /// <param name="onError">Receives errors that would otherwise go unnoticed.</param>
    public static void Open(IEditorHost host, string preferencesPath, Action<Exception> onError)
    {
        Post(() =>
        {
            if (!Windows.TryGetValue(host, out EditorWindow? window))
            {
                window = new EditorWindow(host, preferencesPath, onError);
                window.Closed += (_, _) => Windows.Remove(host);
                window.Show();
                Windows.Add(host, window);
            }

            BringToFront(window);
        }, onError);
    }

    /// <summary>Opens the clip editor with a tab for each recording, or adds the missing tabs and brings it to the front.</summary>
    /// <param name="selected">The recording to show, or null to leave that to the editor.</param>
    /// <param name="onError">Receives errors that would otherwise go unnoticed.</param>
    public static void OpenClips(IReadOnlyList<IClipHost> clips, IClipHost? selected, Action<Exception> onError)
    {
        Post(() =>
        {
            if (_clips is null or { IsFinished: true })
                _clips = new ClipWindow(onError);
            _clips.Open(clips, selected);
            BringToFront(_clips);
        }, onError);
    }

    /// <summary>Adds a tab to the clip editor if it is open. Does not take the focus.</summary>
    /// <inheritdoc cref="OpenClips" path="/param[@name='onError']"/>
    public static void AddClip(IClipHost clip, Action<Exception> onError)
    {
        if (!EditorThread.IsValueCreated)
            return;

        Post(() =>
        {
            if (_clips is { IsVisible: true })
                _clips.Add(clip);
        }, onError);
    }

    /// <summary>Discards a recording, and closes its tab first if it has one.</summary>
    /// <inheritdoc cref="OpenClips" path="/param[@name='onError']"/>
    public static void DiscardClip(IClipHost clip, Action<Exception> onError) => Post(() =>
    {
        if (_clips?.Remove(clip) != true)
            clip.Discard();
    }, onError);

    /// <summary>Runs an action on the editor thread, so the app can show its own WPF windows there.</summary>
    /// <param name="onError">Receives errors of the action, and later ones from windows it opened.</param>
    public static void Post(Action action, Action<Exception> onError) => EditorThread.Value.BeginInvoke(() =>
    {
        _onError = onError;
        _lastError = null;
        action();
    });

    /// <summary>
    /// Closes all windows, asking about unsaved edits. Returns false if the user cancelled.
    /// </summary>
    public static async Task<bool> CloseAllAsync()
    {
        if (!EditorThread.IsValueCreated)
            return true;

        return await await EditorThread.Value.InvokeAsync(async () =>
        {
            foreach (EditorWindow window in Windows.Values.ToList())
            {
                if (!await window.TryCloseAsync())
                    return false;
            }

            return _clips is null or { IsFinished: true } || await _clips.TryFinishAsync();
        });
    }

    /// <summary>Whether a window is open, or a hidden one has edits that closing would lose.</summary>
    public static async Task<bool> IsInUseAsync() => EditorThread.IsValueCreated && await EditorThread.Value.InvokeAsync(() =>
        _clips is { HasUnsavedEdits: true }
        || PresentationSource.CurrentSources.OfType<HwndSource>().Any(source => source.RootVisual is Window { IsVisible: true }));

    private static void BringToFront(Window window)
    {
        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        if (window.Activate())
            return;

        // Windows may refuse the focus, for example after a game closed. The window is at least visible then.
        window.Topmost = true;
        window.Topmost = false;
    }

    private static Dispatcher Start()
    {
        var ready = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            Dispatcher.CurrentDispatcher.UnhandledException += OnUnhandledException;
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        })
        {
            Name = "Nitpick editor",
            IsBackground = true,
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.Result;
    }

    /// <summary>Keeps the tray app and unsaved edits alive. An error that repeats with every redraw is reported once.</summary>
    private static void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        e.Handled = true;
        if (e.Exception.Message == _lastError)
            return;

        _lastError = e.Exception.Message;
        _onError?.Invoke(e.Exception);
    }
}
