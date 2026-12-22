using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Nitpick.Helper;

/// <summary>
/// Catches Nitpick's hotkeys before any window sees them. Windows keeps keys typed into administrator windows from
/// normal programs, but not from this hook when it runs as administrator.
/// </summary>
internal static unsafe partial class KeyboardHook
{
    private const int LowLevelKeyboard = 13;
    private const int TimeCritical = 15;
    private const nint MessageOnly = -3;
    private const uint WmHotkey = 0x0312;
    private const uint Alt = 1;
    private const uint Windows = 8;
    private const nint WmKeyUp = 0x0101;
    private const nint WmSysKeyUp = 0x0105;

    /// <summary>Keys whose press was a hotkey, so their repeats and release are hidden too.</summary>
    private static readonly bool[] Held = new bool[256];

    /// <summary>Works until the process ends.</summary>
    /// <returns>An exit code, only if the hook could not be set.</returns>
    internal static int Run()
    {
        // Every key press on the PC waits for the hook.
        SetThreadPriority(GetCurrentThread(), TimeCritical);
        if (SetWindowsHookEx(LowLevelKeyboard, &OnKey, GetModuleHandle(0), 0) == 0)
            return Marshal.GetLastPInvokeError();

        while (GetMessage(out _, 0, 0, 0) > 0)
        {
        }

        return 0;
    }

    /// <param name="key">A <c>KBDLLHOOKSTRUCT</c>, which starts with the virtual key code.</param>
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static nint OnKey(int code, nint message, uint* key)
    {
        bool isHotkey = code == 0 && *key < Held.Length
            && (message is WmKeyUp or WmSysKeyUp ? Release(*key) : Press(*key));
        return isHotkey ? 1 : CallNextHookEx(0, code, message, key);
    }

    private static bool Release(uint key)
    {
        bool held = Held[key];
        Held[key] = false;
        return held;
    }

    private static bool Press(uint key)
    {
        if (Held[key])
            return true;

        uint modifiers = (IsDown(0x12) ? 1u : 0) | (IsDown(0x11) ? 2u : 0) | (IsDown(0x10) ? 4u : 0) | (IsDown(0x5B) || IsDown(0x5C) ? 8u : 0);
        if (!HelperProtocol.IsShortcut(modifiers, key))
            return false;

        nint window = FindWindowEx(MessageOnly, 0, null, HelperProtocol.WindowTitle);
        nint id = window == 0 ? 0 : GetProp(window, HelperProtocol.PropertyOf(modifiers, key));
        if (id == 0)
            return false;

        // Only the source of the last input may pass on the right to show a window in front.
        Input* input = stackalloc Input[2];
        if ((modifiers & (Alt | Windows)) != 0)
        {
            // The focused app sees this unassigned key. Without it, releasing Alt or the Windows key would open a menu.
            input[0] = new Input { Type = 1, Key = 0xFF };
            input[1] = new Input { Type = 1, Key = 0xFF, Flags = 2 };
            SendInput(2, input, sizeof(Input));
        }
        else
        {
            // An empty mouse event, because many apps close their tooltip at any key, before it can be captured.
            input[0] = default;
            SendInput(1, input, sizeof(Input));
        }
        GetWindowThreadProcessId(window, out uint process);
        AllowSetForegroundWindow(process);

        Held[key] = PostMessage(window, WmHotkey, id, 0);
        return Held[key];
    }

    private static bool IsDown(int key) => GetAsyncKeyState(key) < 0;

    /// <summary><c>INPUT</c> for a key, or for the mouse if it is empty. The size is that of its largest variant.</summary>
    [StructLayout(LayoutKind.Explicit, Size = 40)]
    private struct Input
    {
        [FieldOffset(0)]
        internal uint Type;

        [FieldOffset(8)]
        internal ushort Key;

        [FieldOffset(12)]
        internal uint Flags;
    }

    /// <summary><c>MSG</c>, whose content does not matter.</summary>
    [StructLayout(LayoutKind.Sequential, Size = 48)]
    private struct Message;

    [LibraryImport("user32.dll", EntryPoint = "SetWindowsHookExW", SetLastError = true)]
    private static partial nint SetWindowsHookEx(
        int hook, delegate* unmanaged[Stdcall]<int, nint, uint*, nint> callback, nint module, uint thread);

    [LibraryImport("user32.dll")]
    private static partial nint CallNextHookEx(nint hook, int code, nint message, uint* key);

    [LibraryImport("user32.dll", EntryPoint = "GetMessageW")]
    private static partial int GetMessage(out Message message, nint window, uint first, uint last);

    [LibraryImport("user32.dll")]
    private static partial short GetAsyncKeyState(int key);

    [LibraryImport("user32.dll", EntryPoint = "FindWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint FindWindowEx(nint parent, nint after, string? className, string title);

    [LibraryImport("user32.dll", EntryPoint = "GetPropW")]
    private static partial nint GetProp(nint window, nint name);

    [LibraryImport("user32.dll")]
    private static partial uint SendInput(uint count, Input* inputs, int size);

    [LibraryImport("user32.dll")]
    private static partial uint GetWindowThreadProcessId(nint window, out uint process);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AllowSetForegroundWindow(uint process);

    [LibraryImport("user32.dll", EntryPoint = "PostMessageW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostMessage(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll", EntryPoint = "GetModuleHandleW")]
    private static partial nint GetModuleHandle(nint name);

    [LibraryImport("kernel32.dll")]
    private static partial nint GetCurrentThread();

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetThreadPriority(nint thread, int priority);
}
