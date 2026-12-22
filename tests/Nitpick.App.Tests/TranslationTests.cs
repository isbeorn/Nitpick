using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.RegularExpressions;
using NUnit.Framework;

namespace Nitpick.App.Tests;

public sealed partial class TranslationTests
{
    [Test]
    public void Translation_EveryText_ExistsWithTheSamePlaceholders(
        [ValueSource(nameof(Languages))] string language, [ValueSource(nameof(Resources))] string name)
    {
        Dictionary<string, string> english = Read(name, CultureInfo.InvariantCulture);
        Dictionary<string, string> translated = Read(name, CultureInfo.GetCultureInfo(language));

        Assert.That(translated.Keys, Is.EquivalentTo(english.Keys));
        Assert.Multiple(() =>
        {
            foreach ((string key, string text) in english)
                Assert.That(Placeholders(translated[key]), Is.EquivalentTo(Placeholders(text)), key);
        });
    }

    private static IEnumerable<string> Languages() => UiLanguage.All.Where(language => language != "en");

    private static string[] Resources() => ["Nitpick.App", "Nitpick.Editor", "Nitpick.Recording", "Nitpick.Capture"];

    private static Dictionary<string, string> Read(string name, CultureInfo culture)
    {
        Assembly assembly = Assembly.Load(name == "Nitpick.App" ? "Nitpick" : name);
        ResourceSet? texts = new ResourceManager($"{name}.Strings", assembly).GetResourceSet(culture, createIfNotExists: true, tryParents: false);
        Assert.That(texts, Is.Not.Null, $"{name} has no texts for {culture.Name}");
        return texts!.Cast<DictionaryEntry>().ToDictionary(entry => (string)entry.Key, entry => (string)entry.Value!);
    }

    private static IEnumerable<string> Placeholders(string text) => Placeholder().Matches(text).Select(match => match.Value);

    [GeneratedRegex(@"\{\w+\}")]
    private static partial Regex Placeholder();
}
