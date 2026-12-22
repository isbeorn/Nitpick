using System.Diagnostics;
using System.Security.Principal;
using System.Text;

namespace Nitpick.Helper;

/// <summary>
/// Installs the helper into Program Files, where only administrators can replace it, and lets a scheduled task start it
/// at sign-in without asking for permission each time. Must run as administrator.
/// </summary>
internal static class Installer
{
    private const string TaskName = "Nitpick helper";

    /// <summary>Installs or updates the helper and starts it.</summary>
    /// <param name="user">Security identifier of the account Nitpick runs as.</param>
    internal static void Install(string user)
    {
        // With the password of another account, the helper would run for that account instead.
        using (WindowsIdentity current = WindowsIdentity.GetCurrent())
        {
            if (current.User?.Value != user)
                throw new UnauthorizedAccessException();
        }

        string folder = Directory.CreateDirectory(HelperProtocol.InstallFolder).FullName;
        RunTasks(["/End", "/TN", TaskName], mustSucceed: false);
        string target = Path.Combine(folder, HelperProtocol.FileName);
        Retry(() => File.Copy(Environment.ProcessPath!, target, overwrite: true));

        string definition = Path.Combine(folder, "task.xml");
        File.WriteAllText(definition, Define(user, target), Encoding.Unicode);
        try
        {
            RunTasks(["/Create", "/TN", TaskName, "/XML", definition, "/F"], mustSucceed: true);
        }
        finally
        {
            File.Delete(definition);
        }

        RunTasks(["/Run", "/TN", TaskName], mustSucceed: true);
    }

    internal static void Remove()
    {
        RunTasks(["/End", "/TN", TaskName], mustSucceed: false);
        RunTasks(["/Delete", "/TN", TaskName, "/F"], mustSucceed: false);
        if (!Directory.Exists(HelperProtocol.InstallFolder))
            return;

        Retry(() => File.Delete(Path.Combine(HelperProtocol.InstallFolder, HelperProtocol.FileName)));
        Directory.Delete(HelperProtocol.InstallFolder);
    }

    /// <summary>Priority 4 is the normal one. Tasks default to less, which would delay every key press.</summary>
    internal static string Define(string user, string executable) => $"""
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <RegistrationInfo><Description>Makes Nitpick's hotkeys work over administrator windows.</Description></RegistrationInfo>
          <Triggers><LogonTrigger><UserId>{user}</UserId></LogonTrigger></Triggers>
          <Principals>
            <Principal id="user"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal>
          </Principals>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
            <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
            <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
            <Priority>4</Priority>
            <RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure>
          </Settings>
          <Actions Context="user"><Exec><Command>{executable}</Command></Exec></Actions>
        </Task>
        """;

    private static void RunTasks(string[] arguments, bool mustSucceed)
    {
        var start = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), arguments) { CreateNoWindow = true };
        using Process process = Process.Start(start)!;
        process.WaitForExit();
        if (mustSucceed && process.ExitCode != 0)
            throw new InvalidOperationException($"schtasks failed with {process.ExitCode}.");
    }

    /// <summary>A program that was just stopped keeps its file locked for a moment.</summary>
    private static void Retry(Action action)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                action();
                return;
            }
            catch (Exception exception) when (attempt < 50 && exception is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);
            }
        }
    }
}
