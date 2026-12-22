namespace Nitpick.Recording;

/// <summary>What desktop sound a recording contains.</summary>
public enum SoundSource
{
    /// <summary>No desktop sound.</summary>
    None,

    /// <summary>The sound of one process and its child processes.</summary>
    App,

    /// <summary>Everything played on the default output device.</summary>
    All,
}
