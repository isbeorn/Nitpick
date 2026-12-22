using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>A detected game.</summary>
/// <param name="Curve">The user's tone curve for this game, or null for the default.</param>
/// <param name="Hindsight">Whether the last moments of this game may be kept.</param>
internal sealed record GameIdentity(string Name, ToneCurve? Curve = null, bool Hindsight = true);
