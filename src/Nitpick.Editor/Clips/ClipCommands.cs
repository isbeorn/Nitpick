namespace Nitpick.Editor.Clips;

/// <summary>
/// What the window asked of the video thread since it last looked. Newer requests replace older ones, so the thread
/// never works through a backlog, for example while scrubbing.
/// </summary>
internal record struct ClipCommands
{
    /// <summary>The canvas window to draw into, once it exists.</summary>
    public nint Window { get; set; }

    public ClipScene? Scene { get; set; }

    /// <summary>A new resolution of the picture. Ends playback.</summary>
    public PreviewSize? Size { get; set; }

    /// <summary>A frame to show while paused. Ends playback.</summary>
    public long? Show { get; set; }

    public PlayRequest? Play { get; set; }

    public FrameCopy? Copy { get; set; }

    public bool Stop { get; set; }
}
