using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Recording.Tests;

public sealed class VideoFileTests
{
    [Test]
    public void Open_RecordingWithoutIndex_ExplainsTheProblem()
    {
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".mp4");
        try
        {
            // What is left of a recording when the app is stopped: the header and a part of the media data.
            File.WriteAllBytes(file, [0, 0, 0, 16, .. "ftypmp42"u8, 0, 0, 0, 0, 0, 0, 0x40, 0, .. "mdat"u8, .. new byte[5000]]);

            Assert.That(() => VideoFile.Open(file), Throws.InstanceOf<InvalidDataException>().With.Message.Contains("incomplete"));
        }
        finally
        {
            File.Delete(file);
        }
    }
}
