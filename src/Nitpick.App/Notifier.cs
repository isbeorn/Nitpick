using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security;
using Microsoft.VisualBasic.FileIO;
using Microsoft.Win32;
using Windows.Data.Xml.Dom;
using Windows.Foundation;
using Windows.UI.Notifications;

namespace Nitpick.App;

/// <summary>Shows Windows notifications and handles their buttons.</summary>
internal sealed class Notifier
{
    private const string AppId = "Nitpick";
    private const string OpenAction = "open";
    private const string FolderAction = "folder";
    private const string DeleteAction = "delete";

    /// <summary>How long a toast can stay on screen, plus a margin.</summary>
    private static readonly TimeSpan VisibleTime = TimeSpan.FromSeconds(8);

    /// <summary>Time Windows needs to remove a hidden toast from the screen.</summary>
    private static readonly TimeSpan HideTime = TimeSpan.FromMilliseconds(250);

    private readonly SynchronizationContext _ui = SynchronizationContext.Current!;
    private readonly ToastNotifier _toasts;
    private ToastNotification? _current;
    private TypedEventHandler<ToastNotification, object>? _activated;
    private long _shownAt;

    internal Notifier()
    {
        // Registering the id in the registry lets an unpackaged app send notifications under its own name.
        using (RegistryKey key = Registry.CurrentUser.CreateSubKey($@"Software\Classes\AppUserModelId\{AppId}"))
        {
            key.SetValue("DisplayName", "Nitpick");
            key.SetValue("IconUri", AppIcon.NotificationImage);
        }

        Marshal.ThrowExceptionForHR(SetCurrentProcessExplicitAppUserModelID(AppId));
        _toasts = ToastNotificationManager.CreateToastNotifier(AppId);
    }

    /// <param name="edit">Opens the capture in the editor. Runs on the UI thread when the notification is clicked.</param>
    internal void ShowCapture(SavedCapture capture, Action edit)
    {
        string hdr = capture.PqFile is null ? "" : " + HDR";
        Show($"""
            <toast launch="{OpenAction}">
              <visual><binding template="ToastGeneric">
                <text>Captured {capture.Width} × {capture.Height}{hdr}</text>
                <text>{SecurityElement.Escape(capture.SdrFile)}</text>
                <image placement="hero" src="{SecurityElement.Escape(new Uri(capture.Thumbnail).AbsoluteUri)}"/>
              </binding></visual>
              <actions>
                <action content="Show in folder" arguments="{FolderAction}"/>
                <action content="Delete" arguments="{DeleteAction}"/>
              </actions>
              <audio silent="true"/>
            </toast>
            """, (_, e) =>
        {
            string action = ((ToastActivatedEventArgs)e).Arguments;
            _ui.Post(_ => Run(action, edit, capture.SdrFile, capture.PqFile), null);
        });
    }

    internal void ShowRecording(string file, TimeSpan length)
    {
        double megabytes = new FileInfo(file).Length / 1_000_000.0;
        string size = megabytes < 10 ? $"{megabytes:0.0} MB" : $"{megabytes:0} MB";
        Show($"""
            <toast launch="{OpenAction}">
              <visual><binding template="ToastGeneric">
                <text>Recorded {RecordingBar.Format(length)}, {size}</text>
                <text>{SecurityElement.Escape(file)}</text>
              </binding></visual>
              <actions>
                <action content="Show in folder" arguments="{FolderAction}"/>
                <action content="Delete" arguments="{DeleteAction}"/>
              </actions>
              <audio silent="true"/>
            </toast>
            """, (_, e) =>
        {
            string action = ((ToastActivatedEventArgs)e).Arguments;
            _ui.Post(_ => Run(action, () => Shell.Open(file), file), null);
        });
    }

    internal void ShowProblem(string title, string message) => Show($"""
        <toast>
          <visual><binding template="ToastGeneric">
            <text>{SecurityElement.Escape(title)}</text>
            <text>{SecurityElement.Escape(message)}</text>
          </binding></visual>
          <audio silent="true"/>
        </toast>
        """);

    /// <summary>Removes the last notification and waits until it can no longer appear in a capture.</summary>
    internal async Task HideAsync()
    {
        if (_current is null)
            return;

        _toasts.Hide(_current);
        Release();
        if (Stopwatch.GetElapsedTime(_shownAt) < VisibleTime)
            await Task.Delay(HideTime);
    }

    private void Show(string xml, TypedEventHandler<ToastNotification, object>? activated = null)
    {
        Release();
        var document = new XmlDocument();
        document.LoadXml(xml);

        // A fixed tag makes each notification replace the previous one.
        _current = new ToastNotification(document) { Tag = "last" };
        if (activated is not null)
            _current.Activated += activated;
        _activated = activated;
        _toasts.Show(_current);
        _shownAt = Stopwatch.GetTimestamp();
    }

    /// <summary>Forgets the last notification. Its handler would otherwise keep it alive in Windows and here.</summary>
    private void Release()
    {
        if (_current is not null && _activated is not null)
            _current.Activated -= _activated;
        _current = null;
        _activated = null;
    }

    /// <param name="open">What a click on the notification itself does.</param>
    /// <param name="files">The files of the capture. The first one always exists.</param>
    private void Run(string action, Action open, params string?[] files)
    {
        try
        {
            switch (action)
            {
                case OpenAction:
                    open();
                    break;
                case FolderAction:
                    Shell.ShowInFolder(files[0]!);
                    break;
                case DeleteAction:
                    foreach (string? file in files)
                    {
                        if (File.Exists(file))
                            FileSystem.DeleteFile(file, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
                    }

                    break;
            }
        }
        catch (Exception exception)
        {
            Log.Write($"Notification action {action} failed: {exception}");
            ShowProblem("That did not work", exception.Message);
        }
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetCurrentProcessExplicitAppUserModelID(string id);
}
