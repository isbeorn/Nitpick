using Nitpick.Imaging;

namespace Nitpick.Editor.Clips;

/// <summary>Asks the video thread for a part of a frame in memory.</summary>
internal sealed record FrameCopy(long Frame, PixelRect Region)
{
    public TaskCompletionSource<LinearImage> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
