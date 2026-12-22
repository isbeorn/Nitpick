using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>A user correction for one executable.</summary>
/// <param name="Path">Full path of the executable.</param>
/// <param name="Name">Folder name to use instead of the detected one.</param>
/// <param name="IsGame">Set to false to treat a detected game as a normal app.</param>
/// <param name="Curve">Tone curve to use instead of the game default.</param>
/// <param name="Hindsight">Set to false to leave this game out of <see cref="HindsightSettings"/>.</param>
internal sealed record GameOverride(
    string Path, string? Name = null, bool IsGame = true, ToneCurve? Curve = null, bool Hindsight = true)
{
    internal bool Matches(string executable) => Path.Equals(executable, StringComparison.OrdinalIgnoreCase);
}
