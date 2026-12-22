using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed class ClipLibraryTests
{
    private static readonly RecordedClip Info = new() { Game = "Some Game", Time = new DateTime(2026, 5, 1, 20, 0, 0), SdrWhiteNits = 200 };

    private string _folder = null!;
    private string _infos = null!;

    [SetUp]
    public void CreateFolder()
    {
        _folder = Directory.CreateTempSubdirectory("nitpick-tests").FullName;
        _infos = Path.Combine(_folder, "infos");
    }

    [TearDown]
    public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

    [Test]
    public void Load_AfterRestart_KeepsOnlyUnsavedRecordings()
    {
        var library = new ClipLibrary(_infos);
        List<RecordedClip> clips = [.. Enumerable.Range(0, 3).Select(_ => Record(library, "scratch"))];
        library.Add(clips[0], TimeSpan.FromSeconds(5));
        library.Add(clips[1], TimeSpan.FromSeconds(6));
        library.SetExported(clips[1].File);

        var restarted = new ClipLibrary(_infos);

        // The third one was still being recorded when the app ended.
        Assert.That(restarted.Unsaved, Is.EqualTo(new[] { clips[0] with { Length = TimeSpan.FromSeconds(5) }, clips[2] }));
        Assert.That(File.Exists(clips[1].File), Is.False);
    }

    [Test]
    public void Load_VideosFolderChanged_FindsRecordingsInBoth()
    {
        var library = new ClipLibrary(_infos);
        RecordedClip first = Record(library, "old");
        RecordedClip second = Record(library, "new");

        Assert.That(new ClipLibrary(_infos).Unsaved, Is.EquivalentTo(new[] { first, second }));
        Assert.That(Path.GetDirectoryName(second.File), Is.EqualTo(Path.Combine(_folder, "new")));
    }

    [Test]
    public void Load_DriveIsMissing_RemembersTheRecording()
    {
        char missing = "ZYXWVUT".First(letter => !Directory.Exists($@"{letter}:\"));
        Directory.CreateDirectory(_infos);
        string info = Path.Combine(_infos, "a.json");
        File.WriteAllText(info, $$"""{ "File": "{{missing}}:\\a.mp4" }""");

        Assert.That(new ClipLibrary(_infos).Unsaved, Is.Empty);
        Assert.That(File.Exists(info));
    }

    [TestCase("{ \"Game\"")]
    [TestCase("""{ "Game": null, "SdrWhiteNits": 200 }""")]
    public void Load_InformationWithoutPath_FindsVideoNextToIt(string text)
    {
        Directory.CreateDirectory(_infos);
        File.WriteAllText(Path.Combine(_infos, "a.json"), text);
        string video = Path.Combine(_infos, "a.mp4");
        File.WriteAllText(video, "video");

        Assert.That(new ClipLibrary(_infos).Unsaved.Select(clip => clip.File), Is.EqualTo(new[] { video }));
    }

    private RecordedClip Record(ClipLibrary library, string folder)
    {
        RecordedClip clip = library.Prepare(Info, Path.Combine(_folder, folder));
        File.WriteAllText(clip.File, "video");
        return clip;
    }
}
