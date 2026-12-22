using Nitpick.Imaging;

namespace Nitpick.App;

/// <summary>A detected game.</summary>
/// <param name="Curve">The user's tone curve for this game, or null for the default.</param>
internal sealed record GameIdentity(string Name, ToneCurve? Curve = null);
