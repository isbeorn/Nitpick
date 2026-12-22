namespace Nitpick.Recording;

/// <summary>Stores packets in chunks and reuses a chunk once nobody needs its packets. Not thread-safe.</summary>
internal sealed class ReplayMemory
{
    private const int ChunkSize = 8 << 20;

    /// <summary>Emptied chunks kept for reuse. One is emptied about as often as one is filled.</summary>
    private const int MaxSpare = 2;

    private readonly Stack<ReplayChunk> _spare = [];
    private ReplayChunk? _current;

    /// <summary>Bytes taken from the system.</summary>
    internal long Size { get; private set; }

    /// <inheritdoc cref="ReplayPacket"/>
    internal ReplayPacket Store(ReadOnlySpan<byte> data, long start, long end, bool isKey)
    {
        if (_current?.TryAdd(data) is not { } position)
        {
            ReplayChunk next = Take(data.Length);
            Release(_current);
            _current = next;
            _current.Users++;
            position = _current.TryAdd(data)!.Value;
        }

        _current.Users++;
        return new ReplayPacket(_current, position, data.Length, start, end, isKey);
    }

    /// <summary>Keeps the packet's content until <see cref="Release"/> is called once more.</summary>
    internal static void Keep(ReplayPacket packet) => packet.Chunk.Users++;

    internal void Release(ReplayPacket packet) => Release(packet.Chunk);

    /// <summary>Gives memory back to the system, except for packets that are still kept.</summary>
    internal void Trim()
    {
        Release(_current);
        _current = null;
        while (_spare.TryPop(out ReplayChunk? chunk))
            Free(chunk);
    }

    private ReplayChunk Take(int size)
    {
        if (size <= ChunkSize && _spare.TryPop(out ReplayChunk? spare))
            return spare;

        var chunk = new ReplayChunk(Math.Max(size, ChunkSize));
        Size += chunk.Size;
        return chunk;
    }

    private void Release(ReplayChunk? chunk)
    {
        if (chunk is null || --chunk.Users > 0)
            return;

        chunk.Empty();
        if (chunk.Size == ChunkSize && _spare.Count < MaxSpare)
            _spare.Push(chunk);
        else
            Free(chunk);
    }

    private void Free(ReplayChunk chunk)
    {
        Size -= chunk.Size;
        chunk.Free();
    }
}
