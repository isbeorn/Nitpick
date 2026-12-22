using System.Media;

namespace Nitpick.App;

/// <summary>Plays the shutter sound.</summary>
internal static class CaptureSound
{
    /// <summary>Starts the sound and returns at once.</summary>
    /// <param name="file">A WAV file, see <see cref="AppSettings.SoundFile"/>.</param>
    /// <exception cref="IOException">The file does not exist.</exception>
    /// <exception cref="InvalidOperationException">The file is not a WAV file.</exception>
    internal static void Play(string file)
    {
        using var player = new SoundPlayer(AppPaths.Resolve(file));
        player.Play();
    }
}
