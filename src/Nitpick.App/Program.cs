using Velopack;

namespace Nitpick.App;

internal static class Program
{
    /// <summary>Closes the running Nitpick instead of starting one. Used by <c>Install.ps1</c>.</summary>
    private const string ExitArgument = "--exit";

    [STAThread]
    private static void Main(string[] args)
    {
        // Has to come first, because the installer runs the app for some of its steps. A pending update is not installed
        // here: a second start would replace the Nitpick that is running.
        bool isUpdated = false;
        VelopackApp.Build()
            .SetArgs(args)
            .SetAppUserModelId(Notifier.AppId)
            .SetAutoApplyOnStartup(false)
            .OnBeforeUninstallFastCallback(_ => Autostart.Remove())
            .OnRestarted(_ => isUpdated = true)
            .Run();

        bool exit = args.Contains(ExitArgument);
        using var single = new Mutex(initiallyOwned: true, @"Local\Nitpick", out bool isFirst);
        if (!isFirst && exit)
            HotkeyWindow.RequestExit();
        if (!isFirst || exit)
            return;

        ApplicationConfiguration.Initialize();
        UiLanguage.Apply();

        // The tray app awaits before any window exists, so the context is not installed automatically yet.
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            using var app = new TrayApplication(isUpdated);
            Application.Run(app);
        }
        catch (Exception exception)
        {
            Log.Write($"Nitpick stopped: {exception}");
            throw;
        }
    }
}
