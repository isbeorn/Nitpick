using System.Windows;
using System.Windows.Threading;
using Nitpick.Editor.Clips;
using Nitpick.Editor.Ui;

namespace Nitpick.Editor;

/// <summary>Opens editor windows on a thread of their own, so the tray app and hotkeys never wait for them.</summary>
public static class EditorLauncher
{
    private static readonly Dictionary<IEditorHost, EditorWindow> Windows = [];
    private static readonly Dictionary<IClipHost, ClipWindow> ClipWindows = [];
    private static readonly Lazy<Dispatcher> EditorThread = new(Start);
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

    /// <summary>Opens a clip editor, or brings the existing one for this recording to the front.</summary>
    /// <param name="onError">Receives errors that would otherwise go unnoticed.</param>
    public static void OpenClip(IClipHost host, Action<Exception> onError)
    {
        Post(() =>
        {
            if (!ClipWindows.TryGetValue(host, out ClipWindow? window))
            {
                window = new ClipWindow(host, onError);
                window.Closed += (_, _) => ClipWindows.Remove(host);
                window.Show();
                ClipWindows.Add(host, window);
            }

            BringToFront(window);
        }, onError);
    }

    /// <summary>Runs an action on the editor thread, so the app can show its own WPF windows there.</summary>
    /// <param name="onError">Receives errors of the action, and later ones from windows it opened.</param>
    public static void Post(Action action, Action<Exception> onError) => EditorThread.Value.BeginInvoke(() =>
    {
        _onError = onError;
        _lastError = null;
        action();
    });

    /// <summary>
    /// Closes all windows, asking about unsaved edits and recordings. Returns false if the user cancelled.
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

            foreach (ClipWindow window in ClipWindows.Values.ToList())
            {
                if (!await window.TryCloseAsync())
                    return false;
            }

            return true;
        });
    }

    private static void BringToFront(Window window)
    {
        // A clip window hides while it releases its file, just before it is gone.
        if (!window.IsVisible)
            return;

        if (window.WindowState == WindowState.Minimized)
            window.WindowState = WindowState.Normal;
        window.Activate();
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
