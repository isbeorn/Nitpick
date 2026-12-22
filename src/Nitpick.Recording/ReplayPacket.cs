namespace Nitpick.Recording;

/// <summary>An encoded frame or a piece of sound in a <see cref="ReplayBuffer"/>.</summary>
/// <param name="Start">In units of 100 ns for video, and in samples per channel for sound.</param>
/// <param name="End">In the same unit.</param>
/// <param name="IsKey">Whether playback can start here.</param>
internal readonly record struct ReplayPacket(ReplayChunk Chunk, int Position, int Length, long Start, long End, bool IsKey)
{
    internal ReadOnlySpan<byte> Data => Chunk.Read(Position, Length);
}
