using Nitpick.Editor.Clips;
using Nitpick.Imaging;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

public sealed class ClipEditHistoryTests
{
    private static readonly ClipState Full = new(0, 600, new PixelRect(0, 0, 1920, 1080), Mute: false);

    [Test]
    public void Commit_AfterADragWithManyPreviews_MakesOneUndoStep()
    {
        var history = new ClipEditHistory(Full);

        for (long start = 1; start <= 100; start++)
            history.Preview(history.Current with { Start = start });
        history.Commit();
        history.Undo();

        Assert.That(history.Current, Is.EqualTo(Full));
        Assert.That(history.CanUndo, Is.False);
        history.Redo();
        Assert.That(history.Current.Start, Is.EqualTo(100));
    }

    [Test]
    public void Commit_DragThatEndsWhereItStarted_AddsNoStep()
    {
        var history = new ClipEditHistory(Full);

        history.Preview(Full with { End = 300 });
        history.Preview(Full);
        history.Commit();

        Assert.That(history.CanUndo, Is.False);
    }

    [Test]
    public void Undo_WithUnfinishedEdit_DiscardsOnlyThat()
    {
        var history = new ClipEditHistory(Full);
        history.Preview(Full with { Mute = true });
        history.Commit();

        history.Preview(history.Current with { Crop = new PixelRect(0, 0, 640, 480) });
        history.Undo();

        Assert.That(history.Current, Is.EqualTo(Full with { Mute = true }));
    }

    [Test]
    public void Commit_AfterUndo_DropsTheRedoSteps()
    {
        var history = new ClipEditHistory(Full);
        history.Preview(Full with { End = 300 });
        history.Commit();
        history.Undo();

        history.Preview(Full with { Start = 10 });
        history.Commit();

        Assert.That(history.CanRedo, Is.False);
    }

    [TestCase(100, 400, Description = "Before the end, which stays")]
    [TestCase(399, 400, Description = "The last kept frame")]
    [TestCase(400, 600, Description = "At the end, which moves to the end of the clip")]
    [TestCase(500, 600, Description = "After the end")]
    public void StartingAt_KeepsTheEndOnlyWhileItStaysAfterTheStart(long frame, long expectedEnd)
    {
        var trimmed = Full with { End = 400 };

        ClipState state = trimmed.StartingAt(frame, count: 600);

        Assert.That((state.Start, state.End), Is.EqualTo((frame, expectedEnd)));
    }

    [Test]
    public void EndingAfter_FrameBeforeTheStart_MovesTheStartToTheBeginning()
    {
        var trimmed = Full with { Start = 300 };

        ClipState state = trimmed.EndingAfter(100);

        Assert.That((state.Start, state.End), Is.EqualTo((0L, 101L)));
    }

    [Test]
    public void EndingAfter_TheStartFrame_KeepsExactlyThatFrame()
    {
        var trimmed = Full with { Start = 300 };

        ClipState state = trimmed.EndingAfter(300);

        Assert.That((state.Start, state.End), Is.EqualTo((300L, 301L)));
    }
}
