using Vortice.Direct3D11;

namespace Nitpick.Recording.Clips;

/// <summary>
/// Keeps a sequence of calls on the immediate context together. Multithread protection alone only makes single calls
/// safe, so another thread could change the pipeline between setting it up and drawing.
/// </summary>
internal readonly ref struct DeviceLock
{
    private readonly ID3D11Multithread _multithread;

    internal DeviceLock(ID3D11Multithread multithread)
    {
        _multithread = multithread;
        multithread.Enter();
    }

    public void Dispose() => _multithread.Leave();
}
