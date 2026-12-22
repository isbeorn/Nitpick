using System.Diagnostics;

namespace Nitpick.App;

/// <summary>Looks after processes of games, which may refuse access.</summary>
internal static class GameProcess
{
    internal static bool IsRunning(int processId)
    {
        try
        {
            using Process process = Process.GetProcessById(processId);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }
}
