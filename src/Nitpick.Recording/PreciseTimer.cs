using System.ComponentModel;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Nitpick.Recording;

/// <summary>A timer with sub-millisecond precision. Normal sleeps can take 15 ms longer than asked.</summary>
internal sealed class PreciseTimer : WaitHandle
{
    private const uint HighResolution = 2;
    private const uint AllAccess = 0x1F0003;

    internal PreciseTimer()
    {
        nint timer = CreateWaitableTimerEx(0, 0, HighResolution, AllAccess);
        if (timer == 0)
            throw new Win32Exception();
        SafeWaitHandle = new SafeWaitHandle(timer, ownsHandle: true);
    }

    /// <summary>Signals the handle once after <paramref name="time"/>, or at once if it is not positive.</summary>
    internal void Set(TimeSpan time)
    {
        // Negative values are relative times.
        long due = -Math.Max(time.Ticks, 0);
        if (!SetWaitableTimer(SafeWaitHandle, in due, 0, 0, 0, false))
            throw new Win32Exception();
    }

    #region Native declarations

    [DllImport("kernel32.dll", EntryPoint = "CreateWaitableTimerExW", SetLastError = true)]
    private static extern nint CreateWaitableTimerEx(nint attributes, nint name, uint flags, uint access);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetWaitableTimer(SafeWaitHandle timer, in long dueTime, int period, nint completion, nint argument, bool resume);

    #endregion
}
