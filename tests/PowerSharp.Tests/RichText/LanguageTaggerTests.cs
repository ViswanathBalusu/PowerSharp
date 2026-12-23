// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Unicode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>Languages by script (T11.22.01). The expected languages are those of the table of spec 11 section 6.11.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-215")]
public sealed class LanguageTaggerTests
{
    [TestMethod]
    [DataRow("\u041F\u0440\u0438\u0432\u0435\u0442, 2026!", "ru-RU")]
    [DataRow("\u0645\u0631\u062D\u0628\u0627", "ar-SA")]
    [DataRow("\u05E9\u05DC\u05D5\u05DD", "he-IL")]
    [DataRow("\u0394\u03B5\u03BB\u03C4\u03B1", "el-GR")]
    [DataRow("ABC \u041F\u0440\u0438\u0432\u0435\u0442", "ru-RU")]
    [DataRow("English text \u041F\u0440", null)]
    [DataRow("\u6F22\u5B57", null)]
    [DataRow("\u6771\u4EAC\u90FD\u5E81\u306E", "ja-JP")]
    [DataRow("\u5927\u97D3\u6C11\u570B \uC740", "ko-KR")]
    [DataRow("12.5 % \u2014", null)]
    [DataRow("\u0928\u092E\u0938\u094D\u0924\u0947", "hi-IN")]
    public void Run_GetsTheLanguageOfItsScript(string text, string? expected)
    {
        using Presentation deck = Deck(out TextBody body, text);

        LanguageTaggingResult result = body.TagLanguages();

        var run = (Run)body.Paragraphs[0].Items[0];
        Assert.AreEqual(expected, run.Properties.Language);
        Assert.AreEqual(expected is null ? 0 : 1, result.Tagged);
        Assert.AreEqual(expected is null && text.Any(char.IsLetter) ? 1 : 0, result.Undecided);
    }

    [TestMethod]
    public void EachRun_IsJudgedOnItsOwn()
    {
        using Presentation deck = Deck(out TextBody body, "\u041F\u0440\u0438\u0432\u0435\u0442 ");
        body.Paragraphs[0].AppendRun("\u0645\u0631\u062D\u0628\u0627");
        body.Paragraphs[0].AppendRun(" hello");

        Assert.AreEqual(new LanguageTaggingResult(2, 1), body.TagLanguages());

        Assert.AreEqual("ru-RU,ar-SA,", string.Join(",", body.Paragraphs[0].Items.Cast<Run>().Select(static run => run.Properties.Language)));
        Assert.AreEqual(0, deck.TagLanguages().Tagged);
    }

    [TestMethod]
    public void TheMapOfTheCaller_GoesFirst()
    {
        using Presentation deck = Deck(out TextBody body, "\u041F\u0440\u0438\u0432\u0435\u0442");
        body.AddParagraph("Guten Tag");
        body.AddParagraph("\u6F22\u5B57");
        body.AddParagraph("\u0394\u03B5\u03BB\u03C4\u03B1");

        _ = body.TagLanguages(new LanguageTaggingOptions { Map = new Dictionary<string, string> { ["cyrl"] = "uk-UA", ["Latn"] = "de-DE", ["Hani"] = "zh-CN" } });

        Assert.AreEqual("uk-UA,de-DE,zh-CN,el-GR", string.Join(",", body.Paragraphs.Select(static paragraph => ((Run)paragraph.Items[0]).Properties.Language)));
    }

    [TestMethod]
    public void ALanguageOfTheDocument_IsKept()
    {
        using Presentation deck = Deck(out TextBody body, "\u041F\u0440\u0438\u0432\u0435\u0442");
        ((Run)body.Paragraphs[0].Items[0]).Properties.Language = "en-US";
        Paragraph inherits = body.AddParagraph("\u041F\u0440\u0438\u0432\u0435\u0442");
        inherits.Properties.DefaultRunProperties.Language = "bg-BG";

        Assert.AreEqual(new LanguageTaggingResult(0, 0), body.TagLanguages());

        Assert.AreEqual("en-US", ((Run)body.Paragraphs[0].Items[0]).Properties.Language);
        Assert.IsNull(((Run)inherits.Items[0]).Properties.Language);
    }

    [TestMethod]
    [DataRow("Xxxx", "de-DE")]
    [DataRow("Latin", "de-DE")]
    [DataRow("Latn", "not a tag")]
    public void AWrongMap_ChangesNothing(string code, string tag)
    {
        using Presentation deck = Deck(out TextBody body, "\u041F\u0440\u0438\u0432\u0435\u0442");
        long version = deck.Version;

        Assert.ThrowsExactly<ArgumentException>(() => body.TagLanguages(new LanguageTaggingOptions { Map = new Dictionary<string, string> { [code] = tag } }));

        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void EveryScript_HasACode()
    {
        // Codes of the ISO 15924 registry with their Unicode aliases, and every value of the enumeration once.
        foreach ((string code, UnicodeScript script) in new[] { ("Aghb", UnicodeScript.CaucasianAlbanian), ("Hani", UnicodeScript.Han), ("Nkoo", UnicodeScript.Nko), ("Latn", UnicodeScript.Latin), ("Laoo", UnicodeScript.Lao) })
        {
            Assert.IsTrue(ScriptCodes.TryGet(code, out UnicodeScript found));
            Assert.AreEqual(script, found);
        }

        Assert.IsTrue(LanguageTaggingOptions.DefaultMap.Keys.All(static code => ScriptCodes.TryGet(code, out _)));
        Assert.HasCount(24, LanguageTaggingOptions.DefaultMap);
    }

    // The styles of a new presentation name a language, so they are cleared: only the built-in default is left.
    private static Presentation Deck(out TextBody body, string text)
    {
        var deck = Presentation.Create();
        AutoShape box = deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddTextBox(default, text);
        body = box.TextBody!;
        ((Run)body.Paragraphs[0].Items[0]).Properties.Language = null;
        ClearLanguages(deck);
        return deck;
    }

    /// <summary>Takes the languages out of the default text style, from which text boxes inherit.</summary>
    internal static void ClearLanguages(Presentation deck)
    {
        for (int level = 0; level < ListStyle.LevelCount; level++)
        {
            if (deck.DefaultTextStyle.GetLevel(level)?.DefaultRunPropertiesOrNull is { Language: not null } properties)
            {
                properties.Language = null;
            }
        }
    }
}
