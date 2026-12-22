using System.Collections.Immutable;
using Nitpick.Imaging;

namespace Nitpick.Editor.Model;

/// <summary>Everything the user has changed, as one immutable snapshot.</summary>
/// <param name="Items">Objects from back to front.</param>
/// <param name="Crop">The part of the image that is kept.</param>
/// <param name="Tone">How the SDR version is tone mapped.</param>
internal sealed record EditorState(ImmutableList<Annotation> Items, PixelRect Crop, ToneMapSettings Tone)
{
    internal Annotation? Find(int id) => Items.Find(item => item.Id == id);

    /// <summary>Replaces the object with the same id.</summary>
    internal EditorState Replace(Annotation item) => this with { Items = Items.SetItem(Items.FindIndex(i => i.Id == item.Id), item) };

    internal EditorState Add(Annotation item) => this with { Items = Items.Add(item) };

    internal EditorState Remove(int id) => this with { Items = Items.RemoveAll(item => item.Id == id) };

    /// <summary>Returns the number a numbered item shows. Removing an item renumbers later ones.</summary>
    internal int NumberOf(NumberAnnotation item) => 1 + Items.Count(other => other is NumberAnnotation number && number.Order < item.Order);
}
