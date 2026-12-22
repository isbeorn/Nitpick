namespace Nitpick.Helper;

/// <summary>
/// Optional helper that makes Nitpick's hotkeys work while an administrator window has the focus. It runs with
/// administrator rights, so it reads no files or settings and does nothing but report hotkeys.
/// </summary>
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            switch (args)
            {
                case []:
                    return KeyboardHook.Run();
                case [HelperProtocol.InstallArgument, string user]:
                    Installer.Install(user);
                    return 0;
                case [HelperProtocol.RemoveArgument]:
                    Installer.Remove();
                    return 0;
                default:
                    return 1;
            }
        }
        catch (Exception exception)
        {
            // Nitpick shows the reason.
            return exception.HResult;
        }
    }
}
