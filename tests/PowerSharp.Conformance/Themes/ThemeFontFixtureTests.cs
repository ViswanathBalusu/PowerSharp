// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Themes;

namespace PowerSharp.Conformance.Themes;

/// <summary>
/// The typefaces of theme text whose East Asian and complex-script slots are empty, against those that PowerPoint puts into its PDF export of
/// the same decks (T08.12.03, TR-THM-005). The decks are built here; corpus/fixtures/themes/fonts holds what PowerPoint did with them and the
/// script that records it.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
public sealed class ThemeFontFixtureTests
{
    // The script of a:font, the language of the text, the text, and the script font of the major and of the minor collection.
    private static readonly (string Name, string? Script, string Language, string Text, string Major, string Minor)[] s_fixtures =
    [
        ("latin", null, "en-US", "Typography", "Georgia", "Verdana"),
        ("japanese", "Jpan", "ja-JP", "かな漢字", "MS Gothic", "Yu Gothic"),
        ("korean", "Hang", "ko-KR", "한국어", "Malgun Gothic", "Malgun Gothic"),
        ("chinese-simplified", "Hans", "zh-CN", "中文大小", "NSimSun", "Microsoft JhengHei"),
        ("chinese-traditional", "Hant", "zh-TW", "中文大小", "SimSun", "Microsoft YaHei"),
        ("arabic", "Arab", "ar-SA", "العربية", "Times New Roman", "Microsoft Sans Serif"),
        ("hebrew", "Hebr", "he-IL", "עברית", "Arial", "Times New Roman"),
        ("thai", "Thai", "th-TH", "ภาษาไทย", "Tahoma", "Leelawadee UI"),
        ("vietnamese", "Viet", "vi-VN", "Tiếngviệt", "Courier New", "Tahoma"),
    ];

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-THM-005")]
    public void TextOfEveryScript_TakesTheTypefaceThatPowerPointTakes()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "theme-fonts-expected.json");
        using var recorded = JsonDocument.Parse(File.ReadAllText(path));
        string? output = Environment.GetEnvironmentVariable("POWERSHARP_FIXTURES_OUT");
        using var fonts = FontProvider.Create();
        var installed = fonts.GetFamilies().Select(static family => family.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var differences = new List<string>();
        foreach ((string name, string? script, string language, string text, string major, string minor) in s_fixtures)
        {
            foreach (bool isMajor in new[] { true, false })
            {
                string deckName = name + (isMajor ? "-major" : "-minor");
                using Presentation deck = Deck(script, language, text, isMajor, major, minor);
                if (!string.IsNullOrEmpty(output))
                {
                    deck.Save(Path.Combine(output, deckName + ".pptx"));
                }

                var recording = new RecordingFonts(fonts, script switch
                {
                    "Jpan" or "Hang" or "Hans" or "Hant" => FontSlot.EastAsian,
                    "Arab" or "Hebr" or "Thai" => FontSlot.ComplexScript,
                    _ => FontSlot.Latin,
                });
                Shape shape = deck.Slides[0].Shapes.Shapes[0];
                _ = ((AutoShape)shape).TextBody!.MeasureText(new MeasureOptions { Fonts = recording });

                string expected = recorded.RootElement.TryGetProperty(deckName, out JsonElement value) ? value.GetString()! : "nothing recorded";

                // Without the typeface of PowerPoint on the machine the layout goes on to the fallbacks; the one that it asks for first is the choice.
                string actual = installed.Contains(expected) ? string.Join(", ", recording.Families) : recording.First ?? "nothing";
                if (expected != actual)
                {
                    differences.Add($"{deckName}: PowerPoint {expected}, PowerSharp {actual}");
                }
            }
        }

        Assert.AreEqual(string.Empty, string.Join(Environment.NewLine, differences));
    }

    private static Presentation Deck(string? script, string language, string text, bool isMajor, string major, string minor)
    {
        var deck = Presentation.Create();
        Theme theme = deck.Masters[0].Theme;
        Fill(theme.Fonts.Major, script, "Georgia", major);
        Fill(theme.Fonts.Minor, script, "Verdana", minor);

        // The title placeholder takes the major collection, the body placeholder the minor one.
        Slide slide = deck.Slides.Add(deck.Layouts[1]);
        AutoShape shape = slide.Shapes.Shapes.OfType<AutoShape>().ElementAt(isMajor ? 0 : 1);
        foreach (Shape other in slide.Shapes.Shapes.ToArray())
        {
            if (!ReferenceEquals(other, shape))
            {
                _ = slide.Shapes.Shapes.Remove(other);
            }
        }

        Paragraph paragraph = shape.TextBody!.Paragraphs[0];
        paragraph.Properties.Bullet = new Bullet.None();
        Run run = paragraph.AppendRun(text);
        run.Properties.Language = language;
        paragraph.EndProperties.Language = language;
        return deck;
    }

    private static void Fill(ThemeFontCollection collection, string? script, string latin, string typeface)
    {
        collection.Latin = new ThemeFont(latin);
        collection.EastAsian = new ThemeFont(string.Empty);
        collection.ComplexScript = new ThemeFont(string.Empty);
        foreach (PowerSharp.Themes.ScriptFont entry in collection.Scripts.ToArray())
        {
            _ = collection.RemoveScriptFont(entry.Script);
        }

        if (script is not null)
        {
            collection.SetScriptFont(script, typeface);
        }
    }

    // The families that the layout asks the fonts for in one font slot, which is the slot of the text of the fixture.
    private sealed class RecordingFonts(IFontProvider inner, FontSlot slot) : IFontProvider
    {
        public SortedSet<string> Families { get; } = new(StringComparer.Ordinal);

        public string? First { get; private set; }

        public long Version => inner.Version;

        public FontResolution Resolve(in FontRequest request)
        {
            if (request.Slot == slot)
            {
                First ??= request.Family;
                _ = Families.Add(request.Family);
            }

            return inner.Resolve(request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            return inner.FindFallback(request);
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return inner.GetFamilies();
        }
    }
}
