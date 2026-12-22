using Nitpick.Editor.Clips;
using Nitpick.Recording;
using Nitpick.Recording.Clips;
using NUnit.Framework;

namespace Nitpick.Editor.Tests;

[SetCulture("de-DE")]
public sealed class PresetListTests
{
    [Test]
    public void Build_WithoutChanges_GivesTheSamePresets()
    {
        var list = new PresetList(ExportPreset.Defaults);

        Assert.That(list.FindProblem(), Is.Null);
        Assert.That(list.Build(), Is.EqualTo(ExportPreset.Defaults));
    }

    [TestCase("12,5", 12.5)]
    [TestCase("12.5", 12.5)]
    [TestCase(" 8 ", 8)]
    public void Build_TypedSizeLimit_AcceptsEitherDecimalSeparator(string typed, double expected)
    {
        var list = new PresetList(ExportPreset.Defaults);

        list.Items[0].Megabytes = typed;

        Assert.That(list.FindProblem(), Is.Null);
        Assert.That(list.Build()[0].MaxMegabytes, Is.EqualTo(expected));
    }

    [TestCase("")]
    [TestCase("0")]
    [TestCase("-5")]
    [TestCase("lots")]
    [TestCase("1e9")]
    public void FindProblem_UnusableSizeLimit_NamesThePreset(string typed)
    {
        var list = new PresetList(ExportPreset.Defaults);

        list.Items[1].Megabytes = typed;

        Assert.That(list.FindProblem()?.Index, Is.EqualTo(1));
    }

    [Test]
    public void FindProblem_WrongSizeLimitThatIsSwitchedOff_IsIgnored()
    {
        var list = new PresetList(ExportPreset.Defaults);
        list.Items[0].Megabytes = "lots";

        list.Items[0].HasLimit = false;

        Assert.That(list.FindProblem(), Is.Null);
        Assert.That(list.Build()[0].MaxMegabytes, Is.Null);
    }

    [TestCase("   ")]
    [TestCase("discord, 20 mb")]
    public void FindProblem_EmptyOrRepeatedName_NamesTheLaterPreset(string name)
    {
        var list = new PresetList(ExportPreset.Defaults);

        list.Items[2].Name = name;

        Assert.That(list.FindProblem()?.Index, Is.EqualTo(2));
    }

    [Test]
    public void AddAndDuplicate_Repeatedly_KeepNamesDifferent()
    {
        var list = new PresetList(ExportPreset.Defaults);

        list.Add();
        list.Add();
        list.Duplicate(0);
        list.Duplicate(0);

        Assert.That(list.FindProblem(), Is.Null);
    }

    [Test]
    public void Remove_TheOnlyPreset_KeepsIt()
    {
        var list = new PresetList([new ExportPreset { Name = "Only" }]);

        list.Remove(0);

        Assert.That(list.Items, Has.Count.EqualTo(1));
    }

    [Test]
    public void Build_KeptHdrWithOtherCodec_DropsHdr()
    {
        var list = new PresetList(ExportPreset.Defaults);
        PresetDraft hdr = list.Items[^1];

        hdr.Codec = VideoCodec.Av1;

        Assert.That(list.Build()[^1].KeepHdr, Is.False);
    }
}
