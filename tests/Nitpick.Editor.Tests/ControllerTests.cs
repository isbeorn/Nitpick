using System.Numerics;
using Nitpick.Editor.Interaction;
using Nitpick.Editor.Model;
using Nitpick.Imaging;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

/// <summary>The editing rules from DESIGN.md, driven with the same input the window sends.</summary>
public sealed class ControllerTests
{
    private static readonly RgbColor Blue = new(0, 0, 255);

    private EditorDocument _document = null!;
    private EditorController _editor = null!;
    private int _commits;

    [SetUp]
    public void Open()
    {
        _document = new EditorDocument(new EditorState([], new PixelRect(0, 0, 1000, 800), new ToneMapSettings(ToneCurve.Exact)));
        _editor = new EditorController(_document, EditorPreferences.CreateDefault(1));
        _commits = 0;
        _document.Committed += () => _commits++;
    }

    #region Drawing and selecting

    [Test]
    public void Drag_WithArrowTool_CommitsOnceAndToolStaysActive()
    {
        _editor.SetTool(EditorTool.Arrow);

        Drag(new(100, 100), new(300, 200));

        Assert.That(Only<ArrowAnnotation>().To, Is.EqualTo(new Vector2(300, 200)));
        Assert.That(_commits, Is.EqualTo(1));
        Assert.That(_editor.Tool, Is.EqualTo(EditorTool.Arrow));
        Assert.That(_editor.Selected, Is.Not.Null, "handles are shown");
    }

    [Test]
    public void Drag_OnHandleOfNewArrow_AdjustsIt()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 200));

        Drag(new(302, 201), new(500, 500));

        Assert.That(Only<ArrowAnnotation>().From, Is.EqualTo(new Vector2(100, 100)));
        Assert.That(Only<ArrowAnnotation>().To, Is.EqualTo(new Vector2(500, 500)));
    }

    [Test]
    public void Drag_InsideUnfilledRectangle_DrawsAnother()
    {
        _editor.SetTool(EditorTool.Rectangle);
        Drag(new(100, 100), new(500, 500));

        Drag(new(200, 250), new(300, 350));

        Assert.That(_document.Current.Items, Has.Count.EqualTo(2));
    }

    [Test]
    public void Drag_OnFilledRectangleJustDrawn_DrawsOnTop()
    {
        _editor.SetTool(EditorTool.Rectangle);
        _editor.SetFill(Blue);
        Drag(new(100, 100), new(500, 500));

        Drag(new(200, 200), new(300, 300));

        Assert.That(_document.Current.Items.Cast<ShapeAnnotation>().Select(r => r.Area),
            Is.EqualTo(new[] { new Box(100, 100, 500, 500), new Box(200, 200, 300, 300) }));
    }

    [Test]
    public void Drag_WithOtherToolOnFilledRectangle_DrawsOnTop()
    {
        _editor.SetTool(EditorTool.Rectangle);
        _editor.SetFill(Blue);
        Drag(new(100, 100), new(500, 500));

        _editor.SetTool(EditorTool.Arrow);
        Drag(new(200, 200), new(300, 300));
        _editor.SetTool(EditorTool.Number);
        Click(new(400, 400));
        _editor.EndText();
        _editor.SetTool(EditorTool.Text);
        Click(new(150, 400));
        _editor.InsertText("on top");
        _editor.EndText();

        Assert.That(_document.Current.Items.Select(i => i.GetType()), Is.EqualTo(new[]
        {
            typeof(ShapeAnnotation), typeof(ArrowAnnotation), typeof(NumberAnnotation), typeof(TextAnnotation),
        }));
    }

    [Test]
    public void Drag_OnClickedRectangle_MovesIt()
    {
        _editor.SetTool(EditorTool.Rectangle);
        Drag(new(100, 100), new(500, 500));

        Assert.That(_editor.WouldGrab(new(180, 100), 1, select: false), Is.False);
        Click(new(180, 100));
        Assert.That(_editor.WouldGrab(new(180, 100), 1, select: false), Is.True);
        Drag(new(180, 100), new(190, 130));

        Assert.That(Only<ShapeAnnotation>().Area, Is.EqualTo(new Box(110, 130, 510, 530)));
    }

    [Test]
    public void Drag_WithPencilOverExistingShape_DrawsInsteadOfMoving()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 100));
        _editor.SetTool(EditorTool.Pencil);

        Drag(new(200, 100), new(260, 160));

        Assert.That(_document.Current.Items, Has.Count.EqualTo(2));
        Assert.That(((ArrowAnnotation)_document.Current.Items[0]).From, Is.EqualTo(new Vector2(100, 100)));
        Assert.That(_editor.Selected, Is.Null, "strokes show no handles");
    }

    [Test]
    public void Drag_WithPencilAndControl_MovesExistingShape()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 100));
        _editor.SetTool(EditorTool.Pencil);

        Drag(new(200, 100), new(200, 150), select: true);

        Assert.That(Only<ArrowAnnotation>().From, Is.EqualTo(new Vector2(100, 150)));
    }

    [Test]
    public void Click_WithPencil_LeavesDot()
    {
        _editor.SetTool(EditorTool.Pencil);

        Click(new(50, 60));

        Assert.That(Only<StrokeAnnotation>().Points, Is.EqualTo(new[] { new Vector2(50, 60) }));
    }

    [Test]
    public void Drag_WithShift_DrawsStraightStroke()
    {
        _editor.SetTool(EditorTool.Marker);

        _editor.PointerDown(new(10, 10), 1, select: false, constrain: true);
        _editor.PointerMove(new(50, 90), constrain: true);
        _editor.PointerUp(new(200, 10), constrain: true);

        Assert.That(Only<StrokeAnnotation>().Points, Is.EqualTo(new[] { new Vector2(10, 10), new Vector2(200, 10) }));
    }

    [Test]
    public void Click_WithShapeToolOnEmptyArea_AddsNothing()
    {
        _editor.SetTool(EditorTool.Arrow);

        Click(new(50, 60));

        Assert.That(_document.Current.Items, Is.Empty);
        Assert.That(_document.CanUndo, Is.False);
    }

    [Test]
    public void MoveHandle_OfStroke_ScalesAllPoints()
    {
        _editor.SetTool(EditorTool.Pencil);
        Stroke(new(100, 100), new(150, 200), new(200, 100));
        _editor.SetTool(EditorTool.Select);
        Click(new(150, 200));

        Drag(new(200, 200), new(300, 300));

        Assert.That(Only<StrokeAnnotation>().Points, Is.EqualTo(new[] { new Vector2(100, 100), new Vector2(200, 300), new Vector2(300, 100) }));
    }

    #endregion

    #region Color and size

    [Test]
    public void SetColor_RightAfterDrawing_AppliesToNextObjectOnly()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 100));
        RgbColor first = Only<ArrowAnnotation>().Color;

        _editor.SetColor(Blue);
        Drag(new(100, 300), new(300, 300));

        Assert.That(_document.Current.Items.Select(i => i.Color), Is.EqualTo(new[] { first, Blue }));
    }

    [Test]
    public void SetColorAndSize_OnClickedObject_ChangeItAndLeaveToolAlone()
    {
        _editor.SetTool(EditorTool.Arrow);
        ToolStyle tool = _editor.Style;
        Drag(new(100, 100), new(300, 100));
        Click(new(200, 100));

        _editor.SetColor(Blue);
        _editor.SetSize(20);
        Click(new(600, 600));

        Assert.That(Only<ArrowAnnotation>(), Has.Property("Color").EqualTo(Blue).And.Property("Size").EqualTo(20));
        Assert.That(_editor.Style, Is.EqualTo(tool));
    }

    [Test]
    public void EditsFill_NextRectangle_GetsSeparateFillAndOutline()
    {
        _editor.SetTool(EditorTool.Rectangle);
        RgbColor outline = _editor.Style.Color;

        _editor.EditsFill = true;
        Assert.That(_editor.Fill, Is.EqualTo(outline), "starts with the outline color");
        _editor.SetColor(Blue);
        Assert.That(_editor.ActiveColor, Is.EqualTo(Blue));
        Drag(new(100, 100), new(500, 500));

        Assert.That(Only<ShapeAnnotation>(), Has.Property("Color").EqualTo(outline).And.Property("Fill").EqualTo(Blue));
    }

    [Test]
    public void SetFill_ClickedRectangle_ChangesOnlyThatRectangle()
    {
        _editor.SetTool(EditorTool.Rectangle);
        Drag(new(100, 100), new(500, 500));
        _editor.SetTool(EditorTool.Select);
        Click(new(180, 100));

        _editor.EditsFill = true;
        _editor.SetColor(Blue);
        Assert.That(Only<ShapeAnnotation>().Fill, Is.EqualTo(Blue));
        _editor.SetFill(null);

        Assert.That(Only<ShapeAnnotation>().Fill, Is.Null);
        Assert.That(_editor.EditsFill, Is.False);
        Assert.That(_editor.Preferences.RectangleFill, Is.Null);
    }

    [Test]
    public void SetShape_NextShape_IsAnEllipseThatIsHitOnItsLine()
    {
        _editor.SetTool(EditorTool.Rectangle);
        _editor.SetShape(ShapeKind.Ellipse);
        Drag(new(100, 100), new(500, 300));

        ShapeAnnotation ellipse = Only<ShapeAnnotation>();
        Assert.That(ellipse.Kind, Is.EqualTo(ShapeKind.Ellipse));
        Assert.That(ellipse.Hit(new(300, 100), 4), Is.True, "the top");
        Assert.That(ellipse.Hit(new(100, 100), 4), Is.False, "the corner of the box around it");
        Assert.That(ellipse.Hit(new(300, 200), 4), Is.False, "the open inside");
        Assert.That((ellipse with { Fill = Blue }).Hit(new(300, 200), 4), Is.True, "the filled inside");
    }

    [Test]
    public void SetShape_ClickedRectangle_ChangesOnlyThatShape()
    {
        _editor.SetTool(EditorTool.Rectangle);
        Drag(new(100, 100), new(500, 500));
        _editor.SetTool(EditorTool.Select);
        Click(new(180, 100));

        _editor.SetShape(ShapeKind.Ellipse);
        Assert.That(Only<ShapeAnnotation>().Kind, Is.EqualTo(ShapeKind.Ellipse));
        Assert.That(_editor.Preferences.Shape, Is.EqualTo(ShapeKind.Rectangle));
        _editor.Undo();

        Assert.That(Only<ShapeAnnotation>().Kind, Is.EqualTo(ShapeKind.Rectangle));
    }

    [Test]
    public void EditsFill_OtherTool_ChangesItsOwnColor()
    {
        _editor.SetTool(EditorTool.Rectangle);
        _editor.EditsFill = true;

        _editor.SetTool(EditorTool.Arrow);
        _editor.SetColor(Blue);

        Assert.That(_editor.Style.Color, Is.EqualTo(Blue));
        Assert.That(_editor.Preferences.RectangleFill, Is.Not.EqualTo(Blue));
    }

    [Test]
    public void SetTool_BackAndForth_KeepsStylePerTool()
    {
        _editor.SetTool(EditorTool.Pencil);
        _editor.SetColor(Blue);
        _editor.SetTool(EditorTool.Marker);
        _editor.SetSize(50);
        _editor.SetTool(EditorTool.Pencil);

        Assert.That(_editor.Style.Color, Is.EqualTo(Blue));
        Assert.That(_editor.Style.Size, Is.Not.EqualTo(50));
    }

    [Test]
    public void StepSize_SmallSize_AlwaysChangesAndStaysPositive()
    {
        _editor.SetSize(2);
        _editor.StepSize(1);
        Assert.That(_editor.Style.Size, Is.EqualTo(3));

        for (int i = 0; i < 10; i++)
            _editor.StepSize(-1);
        Assert.That(_editor.Style.Size, Is.EqualTo(ToolStyle.MinimumSize));
    }

    [Test]
    public void StepSize_ManyStepsOnObject_AreOneUndo()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 100));
        Click(new(200, 100));
        float before = Only<ArrowAnnotation>().Size;

        for (int i = 0; i < 5; i++)
            _editor.StepSize(1);
        _editor.Undo();

        Assert.That(Only<ArrowAnnotation>().Size, Is.EqualTo(before));
    }

    #endregion

    #region Text and numbers

    [Test]
    public void Type_NewText_CommitsWhenFinished()
    {
        _editor.SetTool(EditorTool.Text);
        Click(new(100, 100));
        _editor.InsertText("Helo");
        _editor.MoveCaret(-1);
        _editor.InsertText("l");
        Assert.That(_commits, Is.Zero, "typing is not finished");

        _editor.EndText();

        Assert.That(Only<TextAnnotation>().Text, Is.EqualTo("Hello"));
        Assert.That(_commits, Is.EqualTo(1));
    }

    [Test]
    public void SetStyle_WhileTyping_ChangesTextInOneUndoStepAndLaterTexts()
    {
        var font = new TextFont("Consolas", IsBold: false);
        _editor.SetTool(EditorTool.Text);
        Click(new(100, 100));
        _editor.SetFont(font);
        _editor.InsertText("Hi");
        _editor.SetColor(Blue);
        _editor.SetSize(60);
        _editor.EndText();

        var text = Only<TextAnnotation>();
        Assert.That((text.Text, text.Font, text.Color, text.Size), Is.EqualTo(("Hi", font, Blue, 60f)));
        Assert.That(_commits, Is.EqualTo(1));

        Click(new(500, 500));
        _editor.InsertText("Next");
        _editor.EndText();
        var next = (TextAnnotation)_document.Current.Items[1];
        Assert.That((next.Font, next.Color, next.Size), Is.EqualTo((font, Blue, 60f)));
    }

    [Test]
    public void SetFont_WhileTypingNothing_LeavesNoObject()
    {
        _editor.SetTool(EditorTool.Text);
        Click(new(100, 100));
        _editor.SetFont(new TextFont("Consolas", IsBold: false));

        _editor.EndText();

        Assert.That(_document.Current.Items, Is.Empty);
        Assert.That(_document.CanUndo, Is.False);
    }

    [Test]
    public void SetColor_WhileTypingCaption_LeavesNumberAlone()
    {
        _editor.SetTool(EditorTool.Number);
        Click(new(100, 100));
        RgbColor before = Only<NumberAnnotation>().Color;

        _editor.SetColor(Blue);

        Assert.That(Only<NumberAnnotation>().Color, Is.EqualTo(before));
        Assert.That(_editor.Style.Color, Is.EqualTo(Blue));
    }

    [Test]
    public void SetCustomColor_SeveralTimes_KeepsLastThreeWithoutDuplicatesOrSwatches()
    {
        RgbColor[] custom = [new(1, 1, 1), new(2, 2, 2), new(3, 3, 3), new(4, 4, 4)];
        foreach (RgbColor color in custom)
            _editor.SetCustomColor(color);
        _editor.SetCustomColor(custom[2]);
        _editor.SetCustomColor(_editor.Preferences.Swatches[0]);

        Assert.That(_editor.Preferences.RecentColors, Is.EqualTo(new[] { custom[2], custom[3], custom[1] }));
        Assert.That(_editor.Style.Color, Is.EqualTo(_editor.Preferences.Swatches[0]));
    }

    [Test]
    public void Type_Nothing_LeavesNoObjectAndNoUndoStep()
    {
        _editor.SetTool(EditorTool.Text);
        Click(new(100, 100));

        _editor.EndText();

        Assert.That(_document.Current.Items, Is.Empty);
        Assert.That(_document.CanUndo, Is.False);
    }

    [Test]
    public void DeleteText_Emoji_RemovesWholeCharacter()
    {
        _editor.SetTool(EditorTool.Text);
        Click(new(100, 100));
        _editor.InsertText("a😀");

        _editor.DeleteText(-1);
        _editor.EndText();

        Assert.That(Only<TextAnnotation>().Text, Is.EqualTo("a"));
    }

    [Test]
    public void Numbers_ClickDragAndCaption_RenumberAfterDelete()
    {
        _editor.SetTool(EditorTool.Number);
        Click(new(100, 100));
        _editor.InsertText("first");
        Drag(new(100, 300), new(300, 400));
        _editor.InsertText("second");
        Click(new(100, 600));

        NumberAnnotation[] numbers = [.. _document.Current.Items.Cast<NumberAnnotation>()];
        Assert.That(numbers.Select(_document.Current.NumberOf), Is.EqualTo(new[] { 1, 2, 3 }));
        Assert.That(numbers[0].Caption, Is.EqualTo("first"));
        Assert.That(numbers[1].Caption, Is.EqualTo("second"));
        Assert.That(numbers[1].Pointer, Is.EqualTo(new Vector2(300, 400)));

        _editor.SetTool(EditorTool.Select);
        Click(new(100, 100));
        _editor.DeleteSelected();

        Assert.That(_document.Current.Items.Cast<NumberAnnotation>().Select(_document.Current.NumberOf), Is.EqualTo(new[] { 1, 2 }));
    }

    [Test]
    public void Undo_NumberWithCaption_RemovesBothAtOnce()
    {
        _editor.SetTool(EditorTool.Number);
        Click(new(100, 100));
        _editor.InsertText("caption");

        _editor.Undo();

        Assert.That(_document.Current.Items, Is.Empty);
    }

    #endregion

    #region Crop and history

    [Test]
    public void Crop_DraggedPastImage_StaysInsideAndCanBeRestored()
    {
        _editor.SetTool(EditorTool.Crop);

        Drag(new(200.4f, 100.6f), new(5000, 5000));
        Assert.That(_document.Current.Crop, Is.EqualTo(new PixelRect(200, 101, 800, 699)));

        Drag(new(200, 101), new(0, 0));
        Assert.That(_document.Current.Crop, Is.EqualTo(new PixelRect(0, 0, 1000, 800)));
    }

    [Test]
    public void Crop_AdjustedAndApplied_IsOneStepAndReturnsToTool()
    {
        _editor.SetTool(EditorTool.Arrow);
        _editor.SetTool(EditorTool.Crop);
        Drag(new(100, 100), new(500, 500));
        Drag(new(500, 500), new(600, 600));
        Assert.That(_commits, Is.Zero, "nothing happens before applying");
        Assert.That(_editor.HasPendingCrop, Is.True);

        _editor.ApplyCrop();

        Assert.That(_document.Current.Crop, Is.EqualTo(new PixelRect(100, 100, 500, 500)));
        Assert.That(_commits, Is.EqualTo(1));
        Assert.That(_editor.Tool, Is.EqualTo(EditorTool.Arrow));
        _editor.Undo();
        Assert.That(_document.Current.Crop, Is.EqualTo(new PixelRect(0, 0, 1000, 800)));
    }

    [Test]
    public void Crop_Cancelled_KeepsEarlierCrop()
    {
        _editor.SetTool(EditorTool.Crop);
        Drag(new(100, 100), new(500, 500));
        _editor.ApplyCrop();
        _editor.SetTool(EditorTool.Crop);
        _editor.ResetCrop();

        _editor.Escape();

        Assert.That(_document.Current.Crop, Is.EqualTo(new PixelRect(100, 100, 400, 400)));
        Assert.That(_editor.Tool, Is.Not.EqualTo(EditorTool.Crop));
    }

    [Test]
    public void Escape_SomethingToLeave_LeavesOnlyThatFirst()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 200));
        _editor.PointerDown(new(500, 500), 1, select: false, constrain: false);
        _editor.PointerMove(new(700, 700), constrain: false);

        Assert.That(_editor.Escape(), Is.True, "drag");
        Assert.That(_document.Current.Items, Has.Count.EqualTo(1));
        while (_editor.Selected is not null)
            Assert.That(_editor.Escape(), Is.True, "selection");
        _editor.SetTool(EditorTool.Crop);
        Assert.That(_editor.Escape(), Is.True, "crop");

        Assert.That(_editor.Escape(), Is.False);
        Assert.That(_document.Current.Items, Has.Count.EqualTo(1));
    }

    [Test]
    public void Crop_DragInterrupted_KeepsAdjustmentBeforeIt()
    {
        _editor.SetTool(EditorTool.Crop);
        Drag(new(100, 100), new(500, 500));
        _editor.PointerDown(new(500, 500), 1, select: false, constrain: false);
        _editor.PointerMove(new(700, 700), constrain: false);

        _editor.CancelDrag();

        Assert.That(_document.Current.Crop, Is.EqualTo(new PixelRect(100, 100, 400, 400)));
    }

    [Test]
    public void IsDirty_AfterSaveEditAndUndo_IsCleanAgain()
    {
        _editor.SetTool(EditorTool.Arrow);
        Drag(new(100, 100), new(300, 100));
        _document.MarkSaved(_document.Current);
        Assert.That(_document.IsDirty, Is.False);

        Drag(new(100, 300), new(300, 300));
        Assert.That(_document.IsDirty, Is.True);
        _editor.Undo();

        Assert.That(_document.IsDirty, Is.False);
        Assert.That(_document.CanUndo, Is.True, "editing continues after saving");
    }

    [Test]
    public void Duplicate_Number_GetsNextNumber()
    {
        _editor.SetTool(EditorTool.Number);
        Drag(new(100, 100), new(200, 200));

        _editor.DuplicateSelected();

        Assert.That(_document.Current.Items.Cast<NumberAnnotation>().Select(_document.Current.NumberOf), Is.EqualTo(new[] { 1, 2 }));
    }

    #endregion

    #region Input helpers

    private T Only<T>() where T : Annotation => (T)_document.Current.Items.Single();

    private void Click(Vector2 point) => Drag(point, point);

    private void Drag(Vector2 from, Vector2 to, bool select = false)
    {
        _editor.PointerDown(from, 1, select, constrain: false);
        _editor.PointerMove((from + to) / 2, constrain: false);
        _editor.PointerUp(to, constrain: false);
    }

    private void Stroke(params Vector2[] points)
    {
        _editor.PointerDown(points[0], 1, select: false, constrain: false);
        foreach (Vector2 point in points[1..])
            _editor.PointerMove(point, constrain: false);
        _editor.PointerUp(points[^1], constrain: false);
    }

    #endregion
}
