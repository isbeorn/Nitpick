using System.Collections.Immutable;
using System.Numerics;
using Nitpick.Editor.Model;
using Nitpick.Editor.Rendering;
using Nitpick.Imaging;

namespace Nitpick.Editor.Interaction;

/// <summary>
/// Turns pointer, wheel, and keyboard input into edits. It knows nothing about windows: positions are image
/// pixels, and distances that depend on zoom are passed in as the size of one screen pixel.
/// </summary>
internal sealed class EditorController
{
    /// <summary>Pointer travel in screen pixels that turns a click into a drag.</summary>
    private const float DragThreshold = 3;

    /// <summary>How close to a handle or line a click counts, in screen pixels.</summary>
    private const float GrabDistance = 8;

    private const float LineTolerance = 4;
    private const float SizeStep = 1.1f;

    private readonly PixelRect _image;
    private Func<Vector2, bool, EditorState>? _drag;
    private Action? _click;

    /// <summary>Replaces the commit after a new shape was drawn by dragging.</summary>
    private Action? _drawn;
    private Vector2 _down;
    private float _pixel = 1;
    private bool _moved;
    private EditorState _beforeDrag;
    private EditorTool _toolBeforeCrop;
    private bool _editsFill;
    private int? _selectedId;
    private bool _selectedByUser;
    private EditorTool _styleTool;
    private int _nextId = 1;

    internal EditorController(EditorDocument document, EditorPreferences preferences)
    {
        Document = document;
        Preferences = preferences;
        _image = document.Current.Crop;
        Tool = preferences.Tool == EditorTool.Crop ? EditorTool.Pencil : preferences.Tool;
        _toolBeforeCrop = Tool;
        _beforeDrag = document.Current;
        _styleTool = preferences.Styles.ContainsKey(Tool) ? Tool : EditorTool.Pencil;
        document.Changed += () => Changed?.Invoke();
    }

    /// <summary>Raised when anything visible may have changed.</summary>
    internal event Action? Changed;

    internal EditorDocument Document { get; }

    internal EditorPreferences Preferences { get; }

    internal EditorTool Tool { get; private set; }

    internal TextEntry? TextEntry { get; private set; }

    internal bool IsDragging => _drag is not null;

    internal Annotation? Selected => _selectedId is { } id ? Document.Current.Find(id) : null;

    /// <summary>
    /// The object that color and size changes apply to. An object that was only just drawn does not count,
    /// so picking a color prepares the next one instead of changing the last. Text being typed does count.
    /// </summary>
    internal Annotation? StyleTarget => _selectedByUser || (TextEntry is not null && Selected is TextAnnotation) ? Selected : null;

    internal ToolStyle Style => StyleTarget is { } target ? new ToolStyle(target.Color, target.Size) : Preferences.Styles[_styleTool];

    /// <summary>The tool whose options apply to whatever a style change would affect now.</summary>
    internal EditorTool OptionsTool => StyleTarget switch
    {
        null => Tool,
        ShapeAnnotation => EditorTool.Rectangle,
        ArrowAnnotation => EditorTool.Arrow,
        TextAnnotation => EditorTool.Text,
        NumberAnnotation => EditorTool.Number,
        CensorAnnotation => EditorTool.Censor,
        StrokeAnnotation stroke => stroke.IsMarker ? EditorTool.Marker : EditorTool.Pencil,
        _ => throw new NotSupportedException($"No options for {StyleTarget.GetType().Name}."),
    };

    /// <summary>The color that is being edited: a shape's fill, or the main color.</summary>
    internal RgbColor ActiveColor => EditsFill && Fill is { } fill ? fill : Style.Color;

    /// <summary>The fill of the selected shape or of the next one. Null means open.</summary>
    internal RgbColor? Fill => StyleTarget is ShapeAnnotation shape ? shape.Fill : Preferences.RectangleFill;

    /// <summary>The form of the selected shape or of the next one.</summary>
    internal ShapeKind Shape => StyleTarget is ShapeAnnotation shape ? shape.Kind : Preferences.Shape;

    /// <summary>Whether color changes go to a shape's fill instead of its outline.</summary>
    internal bool EditsFill
    {
        get => _editsFill && OptionsTool == EditorTool.Rectangle;
        set
        {
            _editsFill = value;
            if (value && Fill is null)
                SetFill(Style.Color);
            Changed?.Invoke();
        }
    }

    internal void SetTool(EditorTool tool)
    {
        Finish();
        if (Tool != EditorTool.Crop)
            _toolBeforeCrop = Tool;
        Tool = tool;
        _editsFill = false;

        // The next capture should not open with the crop tool.
        if (tool != EditorTool.Crop)
            Preferences.Tool = tool;
        if (Preferences.Styles.ContainsKey(tool))
            _styleTool = tool;
        Select(null, byUser: false);
    }

    /// <summary>Completes typing and cropping, for example before saving.</summary>
    internal void Finish()
    {
        EndText();
        if (Tool == EditorTool.Crop)
            Document.Commit();
    }

    #region Pointer

    /// <param name="pixel">Size of one screen pixel in image pixels.</param>
    /// <param name="select">Acts as the select tool, whatever tool is active.</param>
    internal void PointerDown(Vector2 point, float pixel, bool select, bool constrain)
    {
        EndText();
        _down = point;
        _pixel = pixel;
        _moved = false;
        _beforeDrag = Document.Current;
        ClearDrag();

        select |= Tool == EditorTool.Select;
        if (Tool == EditorTool.Crop)
        {
            BeginCrop(point);
        }
        else if (!select && Tool is EditorTool.Pencil or EditorTool.Marker)
        {
            // Freehand tools always draw, even on top of existing objects.
            Select(null, byUser: false);
            BeginStroke(constrain);
        }
        else if (Selected is { } selected && FindHandle(selected.Handles, point) is { } handle)
        {
            _drag = (to, _) => Document.Current.Replace(selected.MoveHandle(handle, to));
        }
        else if (FindMovable(point, select) is { } movable)
        {
            Select(movable.Id, byUser: true);
            _drag = (to, _) => Document.Current.Replace(movable.Translate(to - _down));
            if (!select && Tool == EditorTool.Text)
                _click = () => BeginText(movable, point);
        }
        else
        {
            Annotation? below = HitTest(point);
            Select(null, byUser: false);
            if (select)
                return;

            BeginShape(point);

            // A click without a drag selects what is there. Text and numbers are placed by a click instead.
            if (below is not null && (_click is null || (Tool == EditorTool.Number && below is NumberAnnotation)))
                _click = () => Select(below.Id, byUser: true);
        }
    }

    /// <summary>Whether pressing the pointer would adjust something that exists instead of drawing.</summary>
    /// <inheritdoc cref="PointerDown"/>
    internal bool WouldGrab(Vector2 point, float pixel, bool select)
    {
        _pixel = pixel;
        select |= Tool == EditorTool.Select;
        if (Tool == EditorTool.Crop || (!select && Tool is EditorTool.Pencil or EditorTool.Marker))
            return false;

        return (Selected is { } selected && FindHandle(selected.Handles, point) is not null) || FindMovable(point, select) is not null;
    }

    /// <summary>
    /// Returns the object a drag would move. Drawing tools draw over everything except an object the user clicked
    /// to select it, so new shapes can be placed on top of others.
    /// </summary>
    private Annotation? FindMovable(Vector2 point, bool select)
    {
        if (HitTest(point) is not { } hit)
            return null;

        bool isMovable = select || (_selectedByUser && hit.Id == _selectedId) || (Tool == EditorTool.Text && hit is TextAnnotation);
        return isMovable ? hit : null;
    }

    internal void PointerMove(Vector2 point, bool constrain)
    {
        if (_drag is null)
            return;
        if (!_moved && Vector2.Distance(point, _down) < DragThreshold * _pixel)
            return;

        _moved = true;
        Document.Preview(_drag(point, constrain));
    }

    internal void PointerUp(Vector2 point, bool constrain)
    {
        PointerMove(point, constrain);
        bool dragged = _drag is not null && _moved;
        Action? finish = dragged ? _drawn ?? (() => Document.Commit()) : _click;
        ClearDrag();
        finish?.Invoke();
        Changed?.Invoke();
    }

    /// <summary>Edits the text of the object under the pointer, or restores the full image while cropping.</summary>
    internal void DoubleClick(Vector2 point, float pixel)
    {
        _pixel = pixel;
        if (Tool == EditorTool.Crop)
            ResetCrop();
        else if (HitTest(point) is { } hit and (TextAnnotation or NumberAnnotation))
            BeginText(hit, point);
    }

    /// <summary>Abandons an unfinished drag, for example when the window loses the mouse.</summary>
    internal void CancelDrag()
    {
        if (_drag is null)
            return;

        ClearDrag();
        Document.Preview(_beforeDrag);
    }

    private void ClearDrag()
    {
        _drag = null;
        _click = null;
        _drawn = null;
    }

    /// <summary>Returns the front-most object at a point.</summary>
    internal Annotation? HitTest(Vector2 point) => Document.Current.Items.FindLast(item => item.Hit(point, LineTolerance * _pixel));

    private int? FindHandle(IReadOnlyList<Vector2> handles, Vector2 point)
    {
        int nearest = -1;
        float distance = GrabDistance * _pixel;
        for (int i = 0; i < handles.Count; i++)
        {
            float candidate = Vector2.Distance(handles[i], point);
            if (candidate > distance)
                continue;
            distance = candidate;
            nearest = i;
        }

        return nearest < 0 ? null : nearest;
    }

    private void BeginStroke(bool straight)
    {
        ToolStyle style = Preferences.Styles[Tool];
        ImmutableArray<Vector2>.Builder points = ImmutableArray.CreateBuilder<Vector2>();
        points.Add(_down);
        var stroke = new StrokeAnnotation(_nextId++, style.Color, style.Size, points.ToImmutable(), Tool == EditorTool.Marker);
        EditorState before = Document.Current;

        // A stroke starts at once, so a click leaves a dot.
        _moved = true;
        Document.Preview(before.Add(stroke));
        _drag = (to, constrain) =>
        {
            if (straight || constrain)
                return before.Add(stroke with { Points = [_down, to] });

            // Points closer than a screen pixel only add jitter.
            if (Vector2.Distance(points[^1], to) >= _pixel)
                points.Add(to);
            return before.Add(stroke with { Points = points.ToImmutable() });
        };
    }

    private void BeginShape(Vector2 start)
    {
        ToolStyle style = Preferences.Styles[Tool];
        EditorState before = Document.Current;
        int id = _nextId++;
        switch (Tool)
        {
            case EditorTool.Arrow:
                Draw((to, constrain) => new ArrowAnnotation(id, style.Color, style.Size, start, constrain ? SnapAngle(start, to) : to));
                break;
            case EditorTool.Rectangle:
                Draw((to, constrain) => new ShapeAnnotation(
                    id, style.Color, style.Size, Drawn(to, constrain), Preferences.RectangleFill, Preferences.Shape));
                break;
            case EditorTool.Censor:
                Draw((to, constrain) => new CensorAnnotation(id, style.Color, style.Size, Drawn(to, constrain), Preferences.CensorMode));
                break;
            case EditorTool.Number:
                int order = before.Items.OfType<NumberAnnotation>().Select(n => n.Order).DefaultIfEmpty().Max() + 1;
                var number = new NumberAnnotation(id, style.Color, style.Size, start, null, "", order);
                Draw((to, _) => number with { Pointer = to });
                _drawn = FinishNumber;
                _click = () =>
                {
                    Document.Preview(before.Add(number));
                    FinishNumber();
                };
                break;

                void FinishNumber()
                {
                    Document.Commit(CaptionKey(id));
                    Select(id, byUser: false);
                    BeginText(number, null);
                }
            case EditorTool.Text:
                // The click marks the middle of the first line, where the text cursor points.
                Vector2 corner = start - new Vector2(0, TextLayouts.Measure("", Preferences.Font, style.Size).Y / 2);
                _click = () =>
                {
                    var text = new TextAnnotation(id, style.Color, style.Size, corner, "", Preferences.Font);
                    Document.Preview(before.Add(text));
                    Select(id, byUser: false);
                    TextEntry = new TextEntry(id, 0, IsNew: true);
                };
                _drag = null;
                break;
        }

        void Draw(Func<Vector2, bool, Annotation> create) => _drag = (to, constrain) =>
        {
            Select(id, byUser: false);
            return before.Add(create(to, constrain));
        };

        Box Drawn(Vector2 to, bool square) => Box.FromPoints(start, square ? Square(start, to) : to);
    }

    private static Vector2 Square(Vector2 from, Vector2 to)
    {
        Vector2 delta = to - from;
        float side = MathF.Max(MathF.Abs(delta.X), MathF.Abs(delta.Y));
        return from + new Vector2(MathF.CopySign(side, delta.X), MathF.CopySign(side, delta.Y));
    }

    private static Vector2 SnapAngle(Vector2 from, Vector2 to)
    {
        const float step = MathF.PI / 4;
        Vector2 delta = to - from;
        (float sin, float cos) = MathF.SinCos(MathF.Round(MathF.Atan2(delta.Y, delta.X) / step) * step);
        return from + new Vector2(cos, sin) * delta.Length();
    }

    private void Select(int? id, bool byUser)
    {
        _selectedId = id;
        _selectedByUser = byUser;
        Changed?.Invoke();
    }

    #endregion

    #region Crop

    internal static Box ToBox(PixelRect rect) => new(rect.X, rect.Y, rect.Right, rect.Bottom);

    /// <summary>Whether a changed crop waits for <see cref="ApplyCrop"/>.</summary>
    internal bool HasPendingCrop => Tool == EditorTool.Crop && Document.HasPreview;

    /// <summary>Selects the full image again.</summary>
    internal void ResetCrop() => Document.Preview(Document.Current with { Crop = _image });

    /// <summary>Crops the image and returns to the previous tool.</summary>
    internal void ApplyCrop() => SetTool(_toolBeforeCrop);

    /// <summary>Keeps the image as it was and returns to the previous tool.</summary>
    internal void CancelCrop()
    {
        Document.Revert();
        SetTool(_toolBeforeCrop);
    }

    private void BeginCrop(Vector2 start)
    {
        EditorState before = Document.Current;
        Box crop = ToBox(before.Crop);
        int? handle = FindHandle(crop.Handles, start);

        // The result stays a preview until the user applies it.
        _drawn = () => { };
        _drag = (to, constrain) =>
        {
            Box box = handle is { } index ? crop.MoveHandle(index, to) : Box.FromPoints(start, constrain ? Square(start, to) : to);
            return before with { Crop = ToCrop(box) };
        };
    }

    /// <summary>Rounds to whole pixels inside the image, at least one pixel large.</summary>
    private PixelRect ToCrop(Box box)
    {
        int left = Math.Clamp((int)MathF.Round(box.Left), 0, _image.Width - 1);
        int top = Math.Clamp((int)MathF.Round(box.Top), 0, _image.Height - 1);
        int right = Math.Clamp((int)MathF.Round(box.Right), left + 1, _image.Width);
        int bottom = Math.Clamp((int)MathF.Round(box.Bottom), top + 1, _image.Height);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    #endregion

    #region Style

    internal void SetColor(RgbColor color)
    {
        if (EditsFill)
        {
            SetFill(color);
            return;
        }

        if (StyleTarget is { } target)
            Restyle(target with { Color = color });
        if (ChangesTool)
            Preferences.Styles[_styleTool] = Preferences.Styles[_styleTool] with { Color = color };
        Changed?.Invoke();
    }

    /// <summary>Uses a picked or typed color, and remembers it unless it is a swatch.</summary>
    internal void SetCustomColor(RgbColor color)
    {
        if (!Preferences.Swatches.Contains(color))
        {
            List<RgbColor> recent = Preferences.RecentColors;
            recent.Remove(color);
            recent.Insert(0, color);
            if (recent.Count > EditorPreferences.MaximumRecentColors)
                recent.RemoveAt(EditorPreferences.MaximumRecentColors);
        }

        SetColor(color);
    }

    internal void SetSize(float size)
    {
        size = Math.Clamp(size, ToolStyle.MinimumSize, ToolStyle.MaximumSize);
        if (StyleTarget is { } target)
            Restyle(target with { Size = size }, $"size:{target.Id}");
        if (ChangesTool)
            Preferences.Styles[_styleTool] = Preferences.Styles[_styleTool] with { Size = size };
        Changed?.Invoke();
    }

    /// <summary>Changes the size by wheel steps: 10% each, and at least one pixel.</summary>
    internal void StepSize(int steps)
    {
        float size = Style.Size;
        float next = MathF.Round(size * MathF.Pow(SizeStep, steps));
        SetSize(next == MathF.Round(size) ? MathF.Round(size) + Math.Sign(steps) : next);
    }

    internal void SetFont(TextFont font)
    {
        Preferences.Font = font;
        if (Selected is TextAnnotation text)
            Restyle(text with { Font = font });
        Changed?.Invoke();
    }

    /// <summary>Whether a style change is also meant for objects drawn later.</summary>
    private bool ChangesTool => StyleTarget is null || TextEntry is { IsNew: true };

    /// <summary>Changes an object. While its text is being typed, the change belongs to the same undo step.</summary>
    private void Restyle(Annotation changed, string? mergeKey = null)
    {
        EditorState state = Document.Current.Replace(changed);
        if (TextEntry is not null)
            Document.Preview(state);
        else
            Apply(state, mergeKey);
    }

    internal void SetCensorMode(CensorMode mode)
    {
        Preferences.CensorMode = mode;
        if (Selected is CensorAnnotation censor)
            Apply(Document.Current.Replace(censor with { Mode = mode }));
        Changed?.Invoke();
    }

    /// <summary>Changes the form of the selected shape, or of the next one.</summary>
    internal void SetShape(ShapeKind kind)
    {
        if (StyleTarget is ShapeAnnotation shape)
            Restyle(shape with { Kind = kind });
        else
            Preferences.Shape = kind;
        Changed?.Invoke();
    }

    /// <summary>Changes the fill of the selected shape, or of the next one.</summary>
    /// <param name="fill">Null leaves the shape open.</param>
    internal void SetFill(RgbColor? fill)
    {
        if (fill is null)
            _editsFill = false;
        if (StyleTarget is ShapeAnnotation shape)
            Restyle(shape with { Fill = fill });
        else
            Preferences.RectangleFill = fill;
        Changed?.Invoke();
    }

    /// <summary>Changes tone mapping of the SDR version. Counts as an edit.</summary>
    internal void SetTone(ToneMapSettings tone)
    {
        if (tone != Document.Current.Tone)
            Apply(Document.Current with { Tone = tone }, "tone");
    }

    #endregion

    #region Object commands

    internal void DeleteSelected()
    {
        if (Selected is not { } selected)
            return;

        Apply(Document.Current.Remove(selected.Id));
        Select(null, byUser: false);
    }

    internal void DuplicateSelected()
    {
        if (Selected is not { } selected)
            return;

        Annotation copy = selected.Translate(new Vector2(16)) with { Id = _nextId++ };
        if (copy is NumberAnnotation number)
            copy = number with { Order = Document.Current.Items.OfType<NumberAnnotation>().Max(n => n.Order) + 1 };
        Apply(Document.Current.Add(copy));
        Select(copy.Id, byUser: true);
    }

    internal void MoveSelected(Vector2 delta)
    {
        if (Selected is { } selected)
            Apply(Document.Current.Replace(selected.Translate(delta)), $"move:{selected.Id}");
    }

    /// <summary>Moves the selected object one place toward the front (1) or back (-1).</summary>
    internal void ReorderSelected(int direction)
    {
        if (Selected is not { } selected)
            return;

        ImmutableList<Annotation> items = Document.Current.Items;
        int index = items.IndexOf(selected);
        int target = index + direction;
        if (target >= 0 && target < items.Count)
            Apply(Document.Current with { Items = items.RemoveAt(index).Insert(target, selected) });
    }

    /// <summary>Undoes the last step. A crop that is not applied yet counts as one.</summary>
    internal void Undo()
    {
        EndText();
        if (HasPendingCrop)
            Document.Revert();
        else
            Document.Undo();
    }

    internal void Redo()
    {
        EndText();
        Document.Revert();
        Document.Redo();
    }

    /// <summary>Leaves text entry or cropping, or clears the selection.</summary>
    /// <returns>Whether there was anything to leave.</returns>
    internal bool Escape()
    {
        if (IsDragging)
            CancelDrag();
        else if (TextEntry is not null)
            EndText();
        else if (Tool == EditorTool.Crop)
            CancelCrop();
        else if (Selected is not null)
            Select(null, byUser: false);
        else
            return false;
        return true;
    }

    private void Apply(EditorState state, string? mergeKey = null)
    {
        Document.Preview(state);
        Document.Commit(mergeKey);
    }

    #endregion

    #region Text

    private string EntryText => Document.Current.Find(TextEntry!.Id) switch
    {
        TextAnnotation text => text.Text,
        NumberAnnotation number => number.Caption,
        _ => "",
    };

    internal void InsertText(string text)
    {
        if (TextEntry is not { } entry)
            return;

        text = string.Concat(text.ReplaceLineEndings("\n").Where(c => c == '\n' || !char.IsControl(c)));
        SetEntryText(EntryText.Insert(entry.Caret, text), entry.Caret + text.Length);
    }

    /// <summary>Starts a new line in text, or finishes a caption.</summary>
    internal void EnterKey()
    {
        if (TextEntry is not { } entry)
            return;

        if (Document.Current.Find(entry.Id) is TextAnnotation)
            InsertText("\n");
        else
            EndText();
    }

    /// <summary>Deletes the character before (-1) or after (1) the caret.</summary>
    internal void DeleteText(int direction)
    {
        if (TextEntry is not { } entry)
            return;

        int other = NextCaret(entry.Caret, direction);
        int start = Math.Min(entry.Caret, other);
        SetEntryText(EntryText.Remove(start, Math.Abs(other - entry.Caret)), start);
    }

    internal void MoveCaret(int direction)
    {
        if (TextEntry is not { } entry)
            return;

        TextEntry = entry with { Caret = NextCaret(entry.Caret, direction) };
        Changed?.Invoke();
    }

    /// <summary>Moves the caret to the start or end of the text.</summary>
    internal void MoveCaretToEdge(bool end)
    {
        if (TextEntry is not { } entry)
            return;

        TextEntry = entry with { Caret = end ? EntryText.Length : 0 };
        Changed?.Invoke();
    }

    /// <summary>Finishes typing. Empty text objects disappear.</summary>
    internal void EndText()
    {
        if (TextEntry is not { } entry)
            return;

        bool empty = Document.Current.Find(entry.Id) is TextAnnotation && string.IsNullOrWhiteSpace(EntryText);
        TextEntry = null;
        if (empty && entry.IsNew)
        {
            Document.Revert();
        }
        else
        {
            if (empty)
                Document.Preview(Document.Current.Remove(entry.Id));
            Document.Commit(CaptionKey(entry.Id));
        }

        Changed?.Invoke();
    }

    /// <summary>Placing a number and typing its caption are one undo step.</summary>
    private static string CaptionKey(int id) => $"text:{id}";

    private void BeginText(Annotation item, Vector2? point)
    {
        (string text, TextFont font, float size, Vector2 corner) = item switch
        {
            TextAnnotation t => (t.Text, t.Font, t.Size, t.Position),
            NumberAnnotation n => (n.Caption, TextFont.Default, n.CaptionSize, n.CaptionPosition),
            _ => throw new ArgumentException($"{item.GetType().Name} has no text.", nameof(item)),
        };
        int caret = point is { } position ? TextLayouts.HitTest(text, font, size, position - corner) : text.Length;
        _selectedId = item.Id;
        TextEntry = new TextEntry(item.Id, caret, IsNew: false);
        Changed?.Invoke();
    }

    private void SetEntryText(string text, int caret)
    {
        TextEntry = TextEntry! with { Caret = caret };
        Annotation item = Document.Current.Find(TextEntry.Id)!;
        Document.Preview(Document.Current.Replace(item is NumberAnnotation number
            ? number with { Caption = text }
            : (TextAnnotation)item with { Text = text }));
    }

    /// <summary>Steps over a whole character, including those stored as two units such as emoji.</summary>
    private int NextCaret(int caret, int direction)
    {
        string text = EntryText;
        int next = Math.Clamp(caret + direction, 0, text.Length);
        bool splitsPair = next > 0 && next < text.Length && char.IsHighSurrogate(text[next - 1]) && char.IsLowSurrogate(text[next]);
        return splitsPair ? next + direction : next;
    }

    #endregion
}
