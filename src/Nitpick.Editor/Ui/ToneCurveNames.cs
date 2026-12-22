namespace Nitpick.Editor.Ui;

/// <summary>What the lists of tone curves show.</summary>
internal static class ToneCurveNames
{
    /// <summary>The names in the order of <see cref="Imaging.ToneCurve"/>.</summary>
    internal static IReadOnlyList<string> All { get; } = [Strings.ToneExact, Strings.ToneBalanced, Strings.ToneSoft];
}
