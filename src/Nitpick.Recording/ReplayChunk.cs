using System.Runtime.InteropServices;

namespace Nitpick.Recording;

/// <summary>
/// A block of memory for several packets of a <see cref="ReplayBuffer"/>. It is native memory, because large arrays that
/// come and go would cause garbage collections during a game.
/// </summary>
internal sealed unsafe class ReplayChunk(int size)
{
    private readonly byte* _data = (byte*)NativeMemory.Alloc((nuint)size);
    private int _used;

    internal int Size => size;

    /// <summary>Packets and others that still need the content.</summary>
    internal int Users { get; set; }

    /// <summary>Copies data into the chunk. Returns its position, or null if the chunk is full.</summary>
    internal int? TryAdd(ReadOnlySpan<byte> data)
    {
        if (data.Length > size - _used)
            return null;

        int position = _used;
        data.CopyTo(new Span<byte>(_data + position, data.Length));

        // Sound is read as 16-bit samples.
        _used = Math.Min(size, (_used + data.Length + 3) & ~3);
        return position;
    }

    internal ReadOnlySpan<byte> Read(int position, int length) => new(_data + position, length);

    internal void Empty() => _used = 0;

    internal void Free() => NativeMemory.Free(_data);
}
