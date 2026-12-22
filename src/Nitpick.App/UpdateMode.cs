namespace Nitpick.App;

/// <summary>What happens when there is a new version.</summary>
internal enum UpdateMode
{
    /// <summary>A notification offers it.</summary>
    Notify,

    /// <summary>It is installed while the user is away.</summary>
    Automatic,

    /// <summary>Nitpick does not look for new versions.</summary>
    Off,
}
