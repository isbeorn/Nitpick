using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Nitpick.App;

/// <summary>Installs and removes the helper that makes hotkeys work over administrator windows.</summary>
internal static class HotkeyHelper
{
    private const int Cancelled = 1223;
    private const int AccessDenied = unchecked((int)0x80070005);

    /// <summary>The copy that comes with the app and installs itself.</summary>
    private static readonly string Shipped = Path.Combine(AppContext.BaseDirectory, HelperProtocol.FileName);

    private static readonly string Installed = Path.Combine(HelperProtocol.InstallFolder, HelperProtocol.FileName);

    /// <summary>Whether the app comes with the helper. Development builds do not.</summary>
    internal static bool IsAvailable => File.Exists(Shipped);

    internal static bool IsInstalled => File.Exists(Installed);

    /// <summary>Whether the app comes with a newer helper than the installed one. Only an administrator can replace that.</summary>
    internal static bool IsOutdated => IsAvailable && IsInstalled && GetVersion(Shipped) > GetVersion(Installed);

    /// <summary>Installs or removes the helper. Windows asks the user for permission.</summary>
    /// <returns>A problem to show to the user, or null.</returns>
    internal static Task<string?> InstallAsync(bool install) => Task.Run(async () =>
    {
        using WindowsIdentity user = WindowsIdentity.GetCurrent();
        string arguments = install ? $"{HelperProtocol.InstallArgument} {user.User}" : HelperProtocol.RemoveArgument;
        try
        {
            using Process process = Process.Start(new ProcessStartInfo(Shipped, arguments) { UseShellExecute = true, Verb = "runas" })!;
            await process.WaitForExitAsync();
            return process.ExitCode switch
            {
                0 => null,
                AccessDenied => Strings.HelperNeedsAdministrator,
                int code when install => Strings.FormatHelperNotInstalled(Marshal.GetPInvokeErrorMessage(code), $"0x{code:X8}"),
                int code => Strings.FormatHelperNotRemoved(Marshal.GetPInvokeErrorMessage(code), $"0x{code:X8}"),
            };
        }
        catch (Win32Exception exception) when (exception.NativeErrorCode == Cancelled)
        {
            return Strings.PermissionDenied;
        }
    });

    private static Version GetVersion(string file)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
        return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart, info.FilePrivatePart);
    }
}
