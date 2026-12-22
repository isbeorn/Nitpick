using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Nitpick.Recording;

/// <summary>
/// The parts of WASAPI that recording and playback need. Its objects must be created, used and released on one thread of
/// the multithreaded apartment.
/// </summary>
internal static class SoundNative
{
    internal const int StreamFlagsLoopback = 0x00020000;
    internal const int StreamFlagsEventCallback = 0x00040000;
    internal const int StreamFlagsSrcDefaultQuality = 0x08000000;
    internal const int StreamFlagsAutoConvertPcm = unchecked((int)0x80000000);

    internal const uint BufferFlagsSilent = 0x2;
    internal const uint BufferFlagsTimestampError = 0x4;

    private const int ShareModeShared = 0;
    private const int DataFlowRender = 0;
    private const int DataFlowCapture = 1;
    private const int RoleConsole = 0;
    private const uint ClsCtxAll = 0x17;
    private const ushort FormatIeeeFloat = 3;
    private const ushort VarTypeBlob = 65;
    private const int ActivationTypeProcessLoopback = 1;
    private const int LoopbackModeIncludeProcessTree = 0;
    private const string ProcessLoopbackDevice = @"VAD\Process_Loopback";

    private static readonly Guid DeviceEnumeratorClass = new("BCDE0395-E52F-467C-8E3D-C4579291692E");

    /// <summary>Activates a client on the current default output or input device.</summary>
    internal static IAudioClient ActivateDefaultDevice(bool output)
    {
        var enumerator = (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(DeviceEnumeratorClass, throwOnError: true)!)!;
        try
        {
            IMMDevice device = enumerator.GetDefaultAudioEndpoint(output ? DataFlowRender : DataFlowCapture, RoleConsole);
            try
            {
                Guid iid = typeof(IAudioClient).GUID;
                return (IAudioClient)device.Activate(in iid, ClsCtxAll, 0);
            }
            finally
            {
                Marshal.ReleaseComObject(device);
            }
        }
        finally
        {
            Marshal.ReleaseComObject(enumerator);
        }
    }

    /// <summary>
    /// Activates a loopback client for one process and its children. Such a client implements neither GetMixFormat nor
    /// most other queries.
    /// </summary>
    internal static unsafe IAudioClient ActivateProcessLoopback(int processId)
    {
        // Windows accepts the id of a process that does not exist and records silence; this throws for it instead.
        Process.GetProcessById(processId).Dispose();

        var parameters = new ActivationParameters
        {
            ActivationType = ActivationTypeProcessLoopback,
            TargetProcessId = processId,
            ProcessLoopbackMode = LoopbackModeIncludeProcessTree,
        };
        var variant = new BlobVariant
        {
            VarType = VarTypeBlob,
            Size = (uint)sizeof(ActivationParameters),
            Data = (nint)(&parameters),
        };

        using var completion = new ActivationCompletion();
        Guid iid = typeof(IAudioClient).GUID;
        Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(
            ProcessLoopbackDevice, in iid, &variant, completion, out IActivateAudioInterfaceAsyncOperation operation));
        try
        {
            completion.Wait();
            operation.GetActivateResult(out int result, out object? client);
            Marshal.ThrowExceptionForHR(result);
            return (IAudioClient)client!;
        }
        finally
        {
            Marshal.ReleaseComObject(operation);
        }
    }

    /// <summary>Initializes a shared stream that delivers 32-bit float in the recording's rate and channel count.</summary>
    internal static void Initialize(IAudioClient client, int streamFlags, TimeSpan bufferDuration)
    {
        const int BlockAlign = SoundRecorder.Channels * sizeof(float);
        var format = new WaveFormat
        {
            FormatTag = FormatIeeeFloat,
            Channels = SoundRecorder.Channels,
            SamplesPerSecond = SoundRecorder.SampleRate,
            AverageBytesPerSecond = SoundRecorder.SampleRate * BlockAlign,
            BlockAlign = BlockAlign,
            BitsPerSample = sizeof(float) * 8,
        };
        client.Initialize(ShareModeShared, streamFlags, bufferDuration.Ticks, 0, in format, 0);
    }

    /// <summary>Gets the capture service of an initialized client.</summary>
    internal static IAudioCaptureClient GetCaptureClient(IAudioClient client)
    {
        Guid iid = typeof(IAudioCaptureClient).GUID;
        return (IAudioCaptureClient)client.GetService(in iid);
    }

    /// <summary>Gets the render service of an initialized client.</summary>
    internal static IAudioRenderClient GetRenderClient(IAudioClient client)
    {
        Guid iid = typeof(IAudioRenderClient).GUID;
        return (IAudioRenderClient)client.GetService(in iid);
    }

    /// <summary>Gets the stream clock of an initialized client.</summary>
    internal static IAudioClock GetClock(IAudioClient client)
    {
        Guid iid = typeof(IAudioClock).GUID;
        return (IAudioClock)client.GetService(in iid);
    }

    private sealed class ActivationCompletion : IActivateAudioInterfaceCompletionHandler, IAgileObject, IDisposable
    {
        private readonly ManualResetEventSlim _completed = new();

        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation) => _completed.Set();

        public void Wait() => _completed.Wait();

        public void Dispose() => _completed.Dispose();
    }

    #region Native declarations

    [DllImport("mmdevapi.dll", ExactSpelling = true)]
    private static extern unsafe int ActivateAudioInterfaceAsync(
        [MarshalAs(UnmanagedType.LPWStr)] string deviceInterfacePath,
        in Guid iid,
        BlobVariant* activationParameters,
        IActivateAudioInterfaceCompletionHandler completionHandler,
        out IActivateAudioInterfaceAsyncOperation operation);

    [ComImport]
    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        nint EnumAudioEndpoints(int dataFlow, uint stateMask);

        IMMDevice GetDefaultAudioEndpoint(int dataFlow, int role);
    }

    [ComImport]
    [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [return: MarshalAs(UnmanagedType.IUnknown)]
        object Activate(in Guid iid, uint classContext, nint activationParameters);
    }

    [ComImport]
    [Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        void Initialize(int shareMode, int streamFlags, long bufferDuration, long periodicity, in WaveFormat format, nint sessionId);

        uint GetBufferSize();

        long GetStreamLatency();

        uint GetCurrentPadding();

        nint IsFormatSupported(int shareMode, in WaveFormat format);

        nint GetMixFormat();

        void GetDevicePeriod(out long defaultPeriod, out long minimumPeriod);

        void Start();

        void Stop();

        void Reset();

        void SetEventHandle(nint handle);

        [return: MarshalAs(UnmanagedType.IUnknown)]
        object GetService(in Guid iid);
    }

    [ComImport]
    [Guid("C8ADBD64-E71E-48A0-A4DE-185C395CD317")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioCaptureClient
    {
        /// <param name="qpcPosition">QPC time of the first frame in 100 ns units.</param>
        void GetBuffer(out nint data, out uint frames, out uint flags, out ulong devicePosition, out ulong qpcPosition);

        void ReleaseBuffer(uint frames);

        uint GetNextPacketSize();
    }

    [ComImport]
    [Guid("F294ACFC-3146-4483-A7BF-ADDCA7C260E2")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioRenderClient
    {
        nint GetBuffer(uint frames);

        void ReleaseBuffer(uint frames, uint flags);
    }

    [ComImport]
    [Guid("CD63314F-3FBA-4A1B-812C-EF96358728E7")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClock
    {
        void GetFrequency(out ulong frequency);

        /// <param name="position">In units of the frequency.</param>
        /// <param name="qpcPosition">QPC time of the reading in 100 ns units.</param>
        void GetPosition(out ulong position, out ulong qpcPosition);
    }

    [ComImport]
    [Guid("41D949AB-9862-444A-80F6-C261334DA5EB")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceCompletionHandler
    {
        void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation);
    }

    [ComImport]
    [Guid("72A22D78-CDE4-431D-B8CC-843A71199B6D")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IActivateAudioInterfaceAsyncOperation
    {
        void GetActivateResult(out int activateResult, [MarshalAs(UnmanagedType.IUnknown)] out object? activatedInterface);
    }

    /// <summary>Marks the completion handler as callable from any apartment, which activation requires.</summary>
    [ComImport]
    [Guid("94EA2B94-E9CC-49E0-C0FF-EE64CA8F5B90")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAgileObject
    {
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    internal struct WaveFormat
    {
        public ushort FormatTag;
        public ushort Channels;
        public uint SamplesPerSecond;
        public uint AverageBytesPerSecond;
        public ushort BlockAlign;
        public ushort BitsPerSample;
        public ushort ExtraSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ActivationParameters
    {
        public int ActivationType;
        public int TargetProcessId;
        public int ProcessLoopbackMode;
    }

    /// <summary>A PROPVARIANT holding a blob.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct BlobVariant
    {
        public ushort VarType;
        public ushort Reserved1;
        public ushort Reserved2;
        public ushort Reserved3;
        public uint Size;
        public nint Data;
    }

    #endregion
}
