// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Unicode;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// Per-cluster fallback, emoji and symbol fonts (T12.02.08, FR-LYT-067 to FR-LYT-072, chapter 12 sections 6.4.1 step 8, 6.6 and 6.7):
/// which clusters need fallback, the order of caller rules, built-in chains, any covering face and <c>.notdef</c>, the style of the
/// fallback face, colour emoji, and the remapping of a missing symbol font. The expected results are worked out by hand from the
/// chapter; the fonts are small ones that the tests build byte by byte, each mapping exactly the code points that the test names.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontFallbackTests
{
    private const ushort Regular = 0x40;
    private const ushort Bold = 0x20;

    private const string Sheen = "\u0634";
    private const string HanOne = "\u4E00";
    private const string Smiley = "\u263A";
    private const string Grinning = "\U0001F600";
    private const string Family = "\U0001F468\u200D\U0001F469\u200D\U0001F467";

    private static readonly int[] s_advances = [300, 520, 610, 700];
    private static readonly (int X, int Y)[][] s_contours =
    [
        [],
        [(0, 0), (250, 700), (500, 0)],
        [(0, 0), (0, 100), (100, 100), (100, 0)],
        [(50, 0), (50, 200), (150, 200), (150, 0)],
    ];

    // ------------------------------------------------------------------ which clusters need fallback

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Covered_AFaceThatMapsEveryCluster_RendersTheWholeText()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')));

        FallbackResult result = Run(provider, "Latin Font", "ABCCBA");

        Assert.AreEqual("ABCCBA@Latin Font:Primary", Describe(result));
        Assert.AreEqual(0, result.Substitutions.Count);
        Assert.AreEqual(6, result.Segments[0].Length);
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Covered_EmptyText_HasNoSegments_AndNullArgumentsAreRejected()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')));
        ResolvedTypeface primary = new FontResolver().Resolve(provider, new FontRequest("Latin Font"));

        Assert.AreEqual(0, new FontFallback().Resolve(provider, primary, string.Empty).Segments.Count);
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontFallback().Resolve(null!, primary, "A"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new FontFallback().Resolve(provider, null!, "A"));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Covered_JoinersVariationSelectorsAndControlsNeedNoGlyph()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')));

        // A + variation selector 16, A + ZWJ, a tab, a line separator and a cluster of selectors only: the face of the run keeps them all.
        FallbackResult result = Run(provider, "Latin Font", "A\uFE0FA\u200D\t\u2028\uFE0F");

        Assert.AreEqual("A\uFE0FA\u200D\t\u2028\uFE0F@Latin Font:Primary", Describe(result));
        Assert.AreEqual(0, result.Substitutions.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Uncovered_OnlyTheClustersTheFaceCannotRenderLeaveIt()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]));

        FallbackResult result = Run(provider, "Latin Font", "AB" + Sheen + "C");

        Assert.AreEqual("AB@Latin Font:Primary|" + Sheen + "@Tahoma:BuiltIn|C@Latin Font:Primary", Describe(result));
        Assert.AreEqual("0,2|2,1|3,1", string.Join("|", result.Segments.Select(static s => s.Start + "," + s.Length)));
        Assert.AreEqual("Latin Font>Tahoma:Fallback", string.Join("|", result.Substitutions.Select(static s => $"{s.RequestedTypeface}>{s.UsedFamily}:{s.Reason}")));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Uncovered_ASurrogatePairClusterIsOneClusterAndStaysWhole()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Segoe UI Symbol", [0x1D11E]));

        FallbackResult result = Run(provider, "Latin Font", "A\U0001D11E");

        Assert.AreEqual("A@Latin Font:Primary|\U0001D11E@Segoe UI Symbol:BuiltIn", Describe(result));
        Assert.AreEqual(2, result.Segments[1].Length);
    }

    // ------------------------------------------------------------------ the order of the steps

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Order_ACallerRuleComesBeforeTheBuiltInChain()
    {
        FontOptions options = Options(fallbackRules: [new FontFallbackRule(0x600, 0x6FF, ["Missing Family", "Custom Arabic"])]);
        using FontProvider provider = ProviderOf(options, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]), Font("Custom Arabic", [0x634]));

        FallbackResult result = Run(provider, "Latin Font", Sheen);

        Assert.AreEqual(Sheen + "@Custom Arabic:CallerRule", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Order_ARuleThatDoesNotHoldTheCharacterOrCannotCoverTheClusterIsSkipped()
    {
        FontOptions options = Options(fallbackRules:
        [
            new FontFallbackRule(0x700, 0x7FF, ["Wrong Range"]),
            new FontFallbackRule(0x600, 0x6FF, ["Too Small"]),
        ]);
        using FontProvider provider = ProviderOf(options, Font("Latin Font", Codes('A', 'C')), Font("Wrong Range", [0x634]), Font("Too Small", [0x41]), Font("Tahoma", [0x634]));

        Assert.AreEqual(Sheen + "@Tahoma:BuiltIn", Describe(Run(provider, "Latin Font", Sheen)));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Order_TheBuiltInChainFollowsItsOrder()
    {
        // Arabic: Segoe UI, Arial, Tahoma, ... The first family of the chain that is installed and covers the cluster wins.
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("DejaVu Sans", [0x634]), Font("Tahoma", [0x634]), Font("Arial", [0x634]));
        using FontProvider without = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("DejaVu Sans", [0x634]), Font("Tahoma", [0x634]));

        Assert.AreEqual(Sheen + "@Arial:BuiltIn", Describe(Run(provider, "Latin Font", Sheen)));
        Assert.AreEqual(Sheen + "@Tahoma:BuiltIn", Describe(Run(without, "Latin Font", Sheen)));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Order_AnyFaceThatCoversTheClusterComesAfterTheChains_InFamilyNameOrder()
    {
        // No chain family is installed: the first family in ordinal order that covers the cluster serves it.
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Zulu", [0x634]), Font("Alpha", [0x634]), Font("Bravo", [0x41]));

        Assert.AreEqual(Sheen + "@Alpha:AnyFace", Describe(Run(provider, "Latin Font", Sheen)));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Order_SwitchingTheBuiltInChainsOff_GoesStraightToAnyFace()
    {
        FontOptions options = Options(useBuiltInFallbacks: false);
        using FontProvider provider = ProviderOf(options, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]), Font("Aaa Any", [0x634]));

        Assert.AreEqual(Sheen + "@Aaa Any:AnyFace", Describe(Run(provider, "Latin Font", Sheen)));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void NotDef_WhenNoFaceCoversTheCluster_TheFaceOfTheRunDrawsItsNotDef()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x41]));

        FallbackResult result = Run(provider, "Latin Font", "A" + Sheen + Sheen + "B", reporter: reporter);

        Assert.AreEqual("A@Latin Font:Primary|" + Sheen + Sheen + "@Latin Font:NotDef|B@Latin Font:Primary", Describe(result));
        Assert.AreEqual(0, result.Substitutions.Count);
        // PS1204 once per code point, however often the character occurs.
        IReadOnlyList<Diagnostic> reports = SfntTestFonts.Of(sink, "PS1204");
        Assert.AreEqual(1, reports.Count);
        Assert.IsTrue(reports[0].Arguments.Any(static a => a.Value == "U+0634"));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void NotDef_WithoutAnyFaceAtAll_TheSegmentHasNoFace()
    {
        using FontProvider provider = ProviderOf(null);
        ResolvedTypeface nothing = new FontResolver().Resolve(provider, new FontRequest("Nothing"));

        FallbackResult result = new FontFallback().Resolve(provider, nothing, "A");

        Assert.IsNull(result.Segments[0].Face);
        Assert.AreEqual(FallbackOrigin.NotDef, result.Segments[0].Origin);
    }

    // ------------------------------------------------------------------ the script chains and the language order

    [TestMethod]
    [Requirement("FR-LYT-067")]
    [DataRow("ja", "Noto Sans CJK JP")]
    [DataRow("ja-JP", "Noto Sans CJK JP")]
    [DataRow("zh-CN", "Noto Sans CJK SC")]
    [DataRow("zh", "Noto Sans CJK SC")]
    [DataRow("zh-Hant", "Noto Sans CJK TC")]
    [DataRow("zh-TW", "Noto Sans CJK TC")]
    [DataRow("ko", "Noto Sans CJK KR")]
    [DataRow(null, "Noto Sans CJK SC")]
    [DataRow("en", "Noto Sans CJK SC")]
    public void Chains_HanFollowsTheLanguageOfTheRun(string? language, string expected)
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Noto Sans CJK JP", [0x4E00]),
            Font("Noto Sans CJK SC", [0x4E00]),
            Font("Noto Sans CJK TC", [0x4E00]),
            Font("Noto Sans CJK KR", [0x4E00]));

        FallbackResult result = Run(provider, "Latin Font", HanOne, slot: FontSlot.EastAsian, language: language);

        Assert.AreEqual(expected, result.Segments[0].Face!.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Chains_HanWithoutALanguageFollowsDefaultHanScript_AndTheOtherChainsFollow()
    {
        FontOptions traditional = Options(defaultHanScript: "Hant");
        using FontProvider provider = ProviderOf(traditional, Font("Latin Font", Codes('A', 'C')), Font("Noto Sans CJK JP", [0x4E00]), Font("Noto Sans CJK TC", [0x4E00]));
        using FontProvider onlyJapanese = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Noto Sans CJK JP", [0x4E00]));

        Assert.AreEqual("Noto Sans CJK TC", Run(provider, "Latin Font", HanOne).Segments[0].Face!.FamilyName);
        // Korean is first for ko, and the chains of the other languages still serve when it has no installed family.
        Assert.AreEqual("Noto Sans CJK JP", Run(onlyJapanese, "Latin Font", HanOne, language: "ko").Segments[0].Face!.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Chains_KanaAndHangulStartWithTheirLanguage()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Malgun Gothic", [0x3042, 0xAC00]),
            Font("Yu Gothic", [0x3042, 0xAC00]));

        Assert.AreEqual("Yu Gothic", Run(provider, "Latin Font", "\u3042").Segments[0].Face!.FamilyName, "Hiragana is Japanese.");
        Assert.AreEqual("Malgun Gothic", Run(provider, "Latin Font", "\uAC00").Segments[0].Face!.FamilyName, "Hangul is Korean.");
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Chains_IndicScriptsEndWithTheNotoSansFamilyOfTheScript()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Noto Sans Devanagari", [0x0915]), Font("Noto Sans Tamil", [0x0B95]));

        Assert.AreEqual("Noto Sans Devanagari", Run(provider, "Latin Font", "\u0915").Segments[0].Face!.FamilyName);
        Assert.AreEqual("Noto Sans Tamil", Run(provider, "Latin Font", "\u0B95").Segments[0].Face!.FamilyName);
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Chains_CommonCharactersFollowTheScriptOfTheRun()
    {
        // The digit one is Common: in an Arabic run the Arabic chain serves it (Noto Naskh Arabic), not the Latin chain (Liberation Sans).
        using FontProvider provider = ProviderOf(null, Font("Arabic Font", [0x634]), Font("Liberation Sans", [0x31]), Font("Noto Naskh Arabic", [0x31]));
        ResolvedTypeface primary = new FontResolver().Resolve(provider, new FontRequest("Arabic Font", Slot: FontSlot.ComplexScript, Script: UnicodeScript.Arabic));

        FallbackResult result = new FontFallback().Resolve(provider, primary, "1");

        Assert.AreEqual("1@Noto Naskh Arabic:BuiltIn", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Chains_SymbolsAndMathTakeTheirOwnChains()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Cambria Math", [0x2211, 0x2605]),
            Font("Segoe UI Symbol", [0x2605, 0x2211]));

        Assert.AreEqual("Segoe UI Symbol", Run(provider, "Latin Font", "\u2605").Segments[0].Face!.FamilyName, "A star is a symbol.");
        Assert.AreEqual("Cambria Math", Run(provider, "Latin Font", "\u2211").Segments[0].Face!.FamilyName, "A summation sign is a math symbol.");
    }

    // ------------------------------------------------------------------ the style of the fallback face (FR-LYT-068)

    [TestMethod]
    [Requirement("FR-LYT-068")]
    public void Style_TheFallbackFamilyGivesItsBoldFace_WhenTheRunIsBold()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Tahoma", [0x634]),
            Font("Tahoma", [0x634], subfamily: "Bold", weight: 700, selection: Bold, macStyle: 1));

        FallbackResult bold = Run(provider, "Latin Font", Sheen, bold: true);
        FallbackResult regular = Run(provider, "Latin Font", Sheen);

        Assert.AreEqual("Bold", bold.Segments[0].Face!.SubfamilyName);
        Assert.IsFalse(bold.Segments[0].SyntheticBold);
        Assert.AreEqual("Regular", regular.Segments[0].Face!.SubfamilyName);
        Assert.AreEqual(1, bold.Substitutions.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-068")]
    public void Style_AFallbackFamilyWithoutTheStyle_IsSynthesizedAndRecorded()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]));

        FallbackResult result = Run(provider, "Latin Font", Sheen, bold: true, italic: true);

        Assert.IsTrue(result.Segments[0].SyntheticBold);
        Assert.IsTrue(result.Segments[0].SyntheticItalic);
        Assert.AreEqual("Fallback|SyntheticStyle", string.Join("|", result.Substitutions.Select(static s => s.Reason)));
    }

    [TestMethod]
    [Requirement("FR-LYT-068")]
    public void Style_TheFaceOfAnyFaceFallbackIsTheClosestOne()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Wide", [0x634]),
            Font("Wide", [0x634], subfamily: "Italic", selection: 0x41, macStyle: 2));

        FallbackResult result = Run(provider, "Latin Font", Sheen, italic: true);

        Assert.AreEqual("Italic", result.Segments[0].Face!.SubfamilyName);
        Assert.IsFalse(result.Segments[0].SyntheticItalic);
        Assert.AreEqual(FallbackOrigin.AnyFace, result.Segments[0].Origin);
    }

    // ------------------------------------------------------------------ emoji (FR-LYT-069)

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_AZwjSequenceIsOneClusterAndGoesToAColourEmojiFace()
    {
        // The monochrome symbol font comes later in the file order and in the chain; the emoji chain comes first anyway.
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Segoe UI Symbol", [0x1F468, 0x1F469, 0x1F467]),
            Font("Segoe UI Emoji", [0x1F468, 0x1F469, 0x1F467], colour: true));

        FallbackResult result = Run(provider, "Latin Font", "A" + Family + "B");

        Assert.AreEqual("A@Latin Font:Primary|" + Family + "@Segoe UI Emoji:BuiltIn|B@Latin Font:Primary", Describe(result));
        Assert.AreEqual(Family.Length, result.Segments[1].Length);
        Assert.AreEqual(1, result.Substitutions.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_WithoutAColourFace_TheSymbolChainServesTheSequence()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Segoe UI Symbol", [0x1F468, 0x1F469, 0x1F467]));

        Assert.AreEqual(Family + "@Segoe UI Symbol:BuiltIn", Describe(Run(provider, "Latin Font", Family)));
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_ASequenceThatTheFaceOfTheRunCoversInMonochromeStillPrefersAColourFace()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Mono Font", [0x1F600]),
            Font("Noto Color Emoji", [0x1F600], colour: true));

        Assert.AreEqual(Grinning + "@Noto Color Emoji:BuiltIn", Describe(Run(provider, "Mono Font", Grinning)));
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_ACoveringColourFaceOfTheRunIsKept_AndTheMonochromeFaceWhenNoColourFaceExists()
    {
        using FontProvider provider = ProviderOf(null, Font("Colour Font", [0x1F600], colour: true), Font("Noto Color Emoji", [0x1F600], colour: true));
        using FontProvider alone = ProviderOf(null, Font("Mono Font", [0x1F600]));

        Assert.AreEqual(Grinning + "@Colour Font:Primary", Describe(Run(provider, "Colour Font", Grinning)));
        Assert.AreEqual(Grinning + "@Mono Font:Primary", Describe(Run(alone, "Mono Font", Grinning)));
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_ACallerRuleServesAColourFaceBeforeTheEmojiChain()
    {
        FontOptions options = Options(fallbackRules: [new FontFallbackRule(0x1F300, 0x1FAFF, ["Twemoji Custom"])]);
        using FontProvider provider = ProviderOf(
            options,
            Font("Latin Font", Codes('A', 'C')),
            Font("Twemoji Custom", [0x1F600], colour: true),
            Font("Segoe UI Emoji", [0x1F600], colour: true));

        Assert.AreEqual(Grinning + "@Twemoji Custom:CallerRule", Describe(Run(provider, "Latin Font", Grinning)));
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_TextPresentationSelector_KeepsTheMonochromeSymbolFace()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Segoe UI Emoji", [0x263A], colour: true),
            Font("Segoe UI Symbol", [0x263A]));

        // U+FE0E asks for text presentation: the symbol chain comes before the emoji chain; U+FE0F asks for the emoji.
        Assert.AreEqual(Smiley + "\uFE0E@Segoe UI Symbol:BuiltIn", Describe(Run(provider, "Latin Font", Smiley + "\uFE0E")));
        Assert.AreEqual(Smiley + "\uFE0F@Segoe UI Emoji:BuiltIn", Describe(Run(provider, "Latin Font", Smiley + "\uFE0F")));
        // Without a selector U+263A is text by default.
        Assert.AreEqual(Smiley + "@Segoe UI Symbol:BuiltIn", Describe(Run(provider, "Latin Font", Smiley)));
    }

    /// <summary>The first font has the character in colors only, so it serves text only when there is no other.</summary>
    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void TextPresentation_TakesAFaceWithColorsOnlyLast()
    {
        byte[] colored = ColorTestFont.Create(("COLR", ColorTestFont.ColrV0((4, [(1, 0)]))), ("CPAL", ColorTestFont.Palette));
        using FontProvider both = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), colored, Font("Zed Font", [0x1F600]));
        using FontProvider one = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), colored);

        Assert.AreEqual(Grinning + "\uFE0E@Zed Font:AnyFace", Describe(Run(both, "Latin Font", Grinning + "\uFE0E")));
        Assert.AreEqual(Grinning + "@Color Test:AnyFace", Describe(Run(both, "Latin Font", Grinning)));
        Assert.AreEqual(Grinning + "\uFE0E@Color Test:AnyFace", Describe(Run(one, "Latin Font", Grinning + "\uFE0E")));
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_TextPresentationIsNotMovedToAColourFace_WhenTheFaceOfTheRunCoversIt()
    {
        using FontProvider provider = ProviderOf(null, Font("Mono Font", [0x263A]), Font("Segoe UI Emoji", [0x263A], colour: true));

        Assert.AreEqual(Smiley + "\uFE0E@Mono Font:Primary", Describe(Run(provider, "Mono Font", Smiley + "\uFE0E")));
        Assert.AreEqual(Smiley + "@Mono Font:Primary", Describe(Run(provider, "Mono Font", Smiley)));
        Assert.AreEqual(Smiley + "\uFE0F@Segoe UI Emoji:BuiltIn", Describe(Run(provider, "Mono Font", Smiley + "\uFE0F")));
    }

    [TestMethod]
    [Requirement("FR-LYT-069")]
    public void Emoji_KeycapAndFlagSequencesAreOneCluster()
    {
        using FontProvider provider = ProviderOf(
            null,
            Font("Latin Font", Codes('A', 'C')),
            Font("Segoe UI Emoji", [0x31, 0x20E3, 0x1F1E9, 0x1F1EA], colour: true));

        FallbackResult result = Run(provider, "Latin Font", "1\uFE0F\u20E3\U0001F1E9\U0001F1EA");

        // Two clusters (the keycap and the flag), one face: one segment.
        Assert.AreEqual("1\uFE0F\u20E3\U0001F1E9\U0001F1EA@Segoe UI Emoji:BuiltIn", Describe(result));
        Assert.AreEqual(7, result.Segments[0].Length);
    }

    // ------------------------------------------------------------------ symbol fonts (FR-LYT-070 to FR-LYT-072)

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Symbol_AMissingWingdingsBulletBecomesTheSmallBlackSquare()
    {
        using FontProvider provider = ProviderOf(null, Font("Calibri", [0x25AA]));

        // U+00A7 and U+F0A7 are the same Wingdings character; both become U+25AA, which the default font has.
        FallbackResult plain = Run(provider, "Wingdings", "\u00A7");
        FallbackResult privateUse = Run(provider, "Wingdings", "\uF0A7");

        Assert.AreEqual("\u25AA@Calibri:Primary", Describe(plain));
        Assert.AreEqual("\u25AA@Calibri:Primary", Describe(privateUse));
        Assert.AreEqual(1, plain.Segments[0].Length);
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Symbol_TheRemappedCharacterGoesThroughTheFallbackChain_WhenTheFaceCannotRenderIt()
    {
        using FontProvider provider = ProviderOf(null, Font("Calibri", Codes('A', 'C')), Font("Segoe UI Symbol", [0x25AA]));

        FallbackResult result = Run(provider, "Wingdings", "\uF0A7");

        Assert.AreEqual("\u25AA@Segoe UI Symbol:BuiltIn", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Symbol_TheSegmentKeepsTheSourceRangeWhenTheMappedTextIsLonger()
    {
        // Wingdings 0x21 is U+1F589 (two UTF-16 units) and 0xA7 is U+25AA (one).
        using FontProvider provider = ProviderOf(null, Font("Calibri", [0x1F589, 0x25AA]));

        FallbackResult result = Run(provider, "Wingdings", "!\u00A7");

        FallbackSegment segment = Assert.ContainsSingle(result.Segments);
        Assert.AreEqual("\U0001F589\u25AA", segment.Text);
        Assert.AreEqual(0, segment.Start);
        Assert.AreEqual(2, segment.Length);
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Symbol_SymbolAndWebdingsAndTheWingdingsFamiliesMapToo()
    {
        using FontProvider provider = ProviderOf(null, Font("Calibri", [0x03B1, 0x2714, 0x239B, 0x1F58A, 0x2B60]));

        Assert.AreEqual("\u03B1", Run(provider, "Symbol", "a").Segments[0].Text);
        Assert.AreEqual("\u239B", Run(provider, "Symbol", "\uF0E6").Segments[0].Text);
        Assert.AreEqual("\u2714", Run(provider, "Webdings", "a").Segments[0].Text);
        Assert.AreEqual("\U0001F58A", Run(provider, "Wingdings 2", "!").Segments[0].Text);
        Assert.AreEqual("\u2B60", Run(provider, "Wingdings 3", "!").Segments[0].Text);
        Assert.AreEqual("\u03B1", Run(provider, "  symbol ", "a").Segments[0].Text, "Case and spaces around the family do not matter.");
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Symbol_ACharacterWithoutAnEntryStaysAsItIs()
    {
        using FontProvider provider = ProviderOf(null, Font("Calibri", [0x25AA, 0xFF, 0x100, 0x41]));

        // Wingdings has no entry for 0xFF, and the characters outside U+0020 to U+00FF and U+F020 to U+F0FF are not touched.
        FallbackResult result = Run(provider, "Wingdings", "\u00FF\u0100");

        Assert.AreEqual("\u00FF\u0100", Assert.ContainsSingle(result.Segments).Text);
    }

    [TestMethod]
    [Requirement("FR-LYT-072")]
    public void Symbol_AnInstalledWingdingsIsUsedThroughItsOwnCmap_WithoutRemapping()
    {
        using FontProvider provider = ProviderOf(null, SymbolFont("Wingdings", 0xF0A7), Font("Calibri", [0x25AA]));

        FallbackResult result = Run(provider, "Wingdings", "\u00A7");

        Assert.AreEqual("\u00A7@Wingdings:Primary", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-070")]
    public void Symbol_APrivateUseCharacterOfASymbolFaceIsServedByItThroughTheProvider()
    {
        // The default font cannot render U+F0A7; the only face that maps it is a symbol font, which the search of any face allows for
        // this range.
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), SymbolFont("Odd Symbols", 0xF0A7));

        FallbackResult result = Run(provider, "Latin Font", "\uF0A7");

        Assert.AreEqual("\uF0A7@Odd Symbols:AnyFace", Describe(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-071")]
    public void Bullet_ABulletCharacterGoesThroughTheSamePipelineWithTheBulletTypeface()
    {
        // The bullet typeface Wingdings is missing and resolves to the default symbol font; the bullet U+00D8 (the arrowhead of the
        // Wingdings bullet list) becomes U+2B9A, which that font has.
        using FontProvider provider = ProviderOf(null, Font("Segoe UI Symbol", [0x2B9A]), Font("Calibri", Codes('A', 'C')));

        FallbackResult result = Run(provider, "Wingdings", "\u00D8", slot: FontSlot.Symbol);

        Assert.AreEqual("\u2B9A@Segoe UI Symbol:Primary", Describe(result));
    }

    // ------------------------------------------------------------------ the cache and the reports

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Cache_AClusterIsSearchedOnce_AndAChangedProviderVersionSearchesAgain()
    {
        var provider = new CountingProvider(ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634])));
        var fallback = new FontFallback();
        ResolvedTypeface primary = new FontResolver().Resolve(provider, new FontRequest("Latin Font"));

        _ = fallback.Resolve(provider, primary, Sheen + "A" + Sheen);
        int asked = provider.Resolves;
        FallbackResult again = fallback.Resolve(provider, primary, Sheen);

        Assert.AreEqual("Tahoma", again.Segments[0].Face!.FamilyName);
        Assert.AreEqual(asked, provider.Resolves, "The second answer comes from the cache.");
        Assert.AreEqual(1, fallback.CachedCount);

        provider.Version++;
        _ = fallback.Resolve(provider, primary, Sheen);
        Assert.IsTrue(provider.Resolves > asked, "A new provider version is searched again.");
        Assert.AreEqual(2, fallback.CachedCount);

        fallback.ClearCache();
        Assert.AreEqual(0, fallback.CachedCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void Cache_EachPartOfTheStyleAndLanguageMakesAnotherChoice()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]));
        var fallback = new FontFallback();
        var resolver = new FontResolver();

        foreach (FontRequest request in new[] { new FontRequest("Latin Font"), new FontRequest("Latin Font", Bold: true), new FontRequest("Latin Font", Italic: true), new FontRequest("Latin Font", Language: "ar") })
        {
            _ = fallback.Resolve(provider, resolver.Resolve(provider, request), Sheen);
        }

        Assert.AreEqual(4, fallback.CachedCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-073")]
    public void Report_AFallbackFaceIsReportedOnceWithItsFaceAndScript()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]));

        _ = Run(provider, "Latin Font", Sheen + "A" + Sheen, reporter: reporter);

        IReadOnlyList<Diagnostic> reports = SfntTestFonts.Of(sink, "PS1219");
        Assert.AreEqual(1, reports.Count);
        Assert.IsTrue(reports[0].Arguments.Any(static a => a.Value == "Tahoma"));
        Assert.IsTrue(reports[0].Arguments.Any(static a => a.Value == "Arabic"));
    }

    [TestMethod]
    [Requirement("FR-LYT-073")]
    public void Report_TheSubstitutionsNameTheRequestedTypefaceAndTheSlot()
    {
        using FontProvider provider = ProviderOf(null, Font("Latin Font", Codes('A', 'C')), Font("Tahoma", [0x634]));

        FallbackResult result = Run(provider, " @Latin Font ", Sheen, slot: FontSlot.ComplexScript);

        FontSubstitutionInfo info = Assert.ContainsSingle(result.Substitutions);
        Assert.AreEqual("Latin Font", info.RequestedTypeface);
        Assert.AreEqual(FontSlot.ComplexScript, info.Slot);
        Assert.AreEqual("Tahoma", info.UsedFamily);
        Assert.IsNotNull(info.UsedFace);
        Assert.AreEqual(SubstitutionReason.Fallback, info.Reason);
    }

    // ------------------------------------------------------------------ the built-in chains as data

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void BuiltInChains_AreTheTablesOfSection67()
    {
        Assert.AreEqual(Join("Segoe UI", "Arial", "Helvetica", "Liberation Sans", "DejaVu Sans", "Noto Sans"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Latin)));
        Assert.AreEqual(Join("Segoe UI", "Arial", "Tahoma", "Geeza Pro", "Noto Naskh Arabic", "Noto Sans Arabic", "DejaVu Sans"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Arabic)));
        Assert.AreEqual(Join("Segoe UI", "Arial", "Arial Hebrew", "Noto Sans Hebrew", "DejaVu Sans"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Hebrew)));
        Assert.AreEqual(Join("Leelawadee UI", "Tahoma", "Thonburi", "Noto Sans Thai", "Noto Sans Lao"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Thai)));
        Assert.AreEqual(Join("Nirmala UI", "Kohinoor Devanagari", "Noto Sans Devanagari"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Indic, UnicodeScript.Devanagari)));
        Assert.AreEqual(Join("Yu Gothic UI", "Yu Gothic", "Meiryo", "MS Gothic", "Hiragino Sans", "Hiragino Kaku Gothic ProN", "Noto Sans CJK JP", "Noto Sans JP"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Japanese)));
        Assert.AreEqual(Join("Microsoft YaHei", "SimSun", "PingFang SC", "Noto Sans CJK SC", "Noto Sans SC"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.SimplifiedChinese)));
        Assert.AreEqual(Join("Microsoft JhengHei", "PMingLiU", "PingFang TC", "Noto Sans CJK TC", "Noto Sans TC"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.TraditionalChinese)));
        Assert.AreEqual(Join("Malgun Gothic", "Gulim", "Apple SD Gothic Neo", "Noto Sans CJK KR", "Noto Sans KR"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Korean)));
        Assert.AreEqual(Join("Segoe UI Emoji", "Apple Color Emoji", "Noto Color Emoji", "Twemoji Mozilla"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Emoji)));
        Assert.AreEqual(Join("Segoe UI Symbol", "Apple Symbols", "Noto Sans Symbols 2", "Noto Sans Symbols", "DejaVu Sans"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.Symbols)));
        Assert.AreEqual(Join("Cambria Math", "STIX Two Math", "Noto Sans Math"), Join(BuiltInFallbacks.GetFamilies(FallbackChain.MathematicalSymbols)));
    }

    [TestMethod]
    [Requirement("FR-LYT-067")]
    public void BuiltInChains_ForACluster_AreOrderedWithoutRepeats()
    {
        // Han with ja: the Japanese chain, then Simplified, Traditional, Korean.
        string[] han = BuiltInFallbacks.GetChain([0x4E00], FontSlot.EastAsian, null, "ja", "Hans", null).ToArray();
        Assert.AreEqual("Yu Gothic UI", han[0]);
        Assert.AreEqual("Microsoft YaHei", han[8]);
        Assert.AreEqual("Microsoft JhengHei", han[13]);
        Assert.AreEqual("Malgun Gothic", han[18]);
        Assert.AreEqual(8 + 5 + 5 + 5, han.Length);
        // A script without a chain has none; an unknown script and slot give the Latin chain.
        Assert.AreEqual(0, BuiltInFallbacks.GetChain([0x10A0], FontSlot.Latin, null, null, "Hans", null).Count);
        Assert.AreEqual("Segoe UI", BuiltInFallbacks.GetChain([0x0020], FontSlot.Latin, null, null, "Hans", null)[0]);
        // The emoji chain and then the symbol chain for an emoji presentation, the other way round for text presentation.
        Assert.AreEqual("Segoe UI Emoji", BuiltInFallbacks.GetChain([0x1F600], FontSlot.Latin, null, null, "Hans", PowerSharp.Text.Unicode.EmojiPresentation.Emoji)[0]);
        Assert.AreEqual("Segoe UI Symbol", BuiltInFallbacks.GetChain([0x263A], FontSlot.Latin, null, null, "Hans", PowerSharp.Text.Unicode.EmojiPresentation.Text)[0]);
    }

    // ------------------------------------------------------------------ helpers

    private static string Join(params IEnumerable<string> families)
    {
        return string.Join(",", families);
    }

    private static IEnumerable<int> Codes(char first, char last)
    {
        return Enumerable.Range(first, last - first + 1);
    }

    private static FontOptions Options(
        IReadOnlyList<FontFallbackRule>? fallbackRules = null,
        bool useBuiltInFallbacks = true,
        string defaultHanScript = "Hans")
    {
        return new FontOptions
        {
            Sources = new FontSources { IncludeSystemFonts = false },
            FallbackRules = fallbackRules ?? [],
            UseBuiltInFallbacks = useBuiltInFallbacks,
            DefaultHanScript = defaultHanScript,
        };
    }

    private static FontProvider ProviderOf(FontOptions? options, params byte[][] fonts)
    {
        FontOptions effective = options ?? new FontOptions();
        effective = effective with
        {
            Sources = effective.Sources with { MemoryFonts = [.. fonts.Select(static f => (ReadOnlyMemory<byte>)f)], IncludeSystemFonts = false },
        };
        return FontProvider.Create(effective);
    }

    private static FallbackResult Run(
        IFontProvider provider,
        string typeface,
        string text,
        bool bold = false,
        bool italic = false,
        FontSlot slot = FontSlot.Latin,
        string? language = null,
        DiagnosticsReporter? reporter = null)
    {
        var request = new FontRequest(typeface, bold, italic, slot, Language: language);
        ResolvedTypeface primary = new FontResolver().Resolve(provider, request);
        return new FontFallback(reporter: reporter).Resolve(provider, primary, text);
    }

    /// <summary>Writes the segments as "text@family:Origin", joined by '|'.</summary>
    private static string Describe(FallbackResult result)
    {
        return string.Join("|", result.Segments.Select(static s => $"{s.Text}@{s.Face?.FamilyName}:{s.Origin}"));
    }

    private static byte[] Font(
        string family,
        IEnumerable<int> codes,
        string subfamily = "Regular",
        int weight = 400,
        ushort selection = Regular,
        ushort macStyle = 0,
        bool colour = false)
    {
        List<(uint Start, uint End, uint Glyph)> groups = [.. codes.Distinct().Order().Select(static c => ((uint)c, (uint)c, 1u))];
        byte[] cmap = TableBytes.Cmap((3, 10, TableBytes.CmapFormat12(12, groups)));
        return Build(family, subfamily, weight, selection, macStyle, cmap, colour);
    }

    /// <summary>A symbol font: its <c>cmap</c> is the platform 3 encoding 0 subtable, with one glyph for each of the given private-use codes.</summary>
    private static byte[] SymbolFont(string family, params int[] codes)
    {
        var segments = new List<TableBytes.Segment>();
        foreach (int code in codes.Order())
        {
            segments.Add(new TableBytes.Segment(code, code, (short)unchecked(1 - code)));
        }

        segments.Add(new TableBytes.Segment(0xFFFF, 0xFFFF, 1));
        byte[] cmap = TableBytes.Cmap((3, 0, TableBytes.CmapFormat4([.. segments])));
        return Build(family, "Regular", 400, Regular, 0, cmap, colour: false);
    }

    private static byte[] Build(string family, string subfamily, int weight, ushort selection, ushort macStyle, byte[] cmap, bool colour)
    {
        (byte[] glyf, byte[] loca) = GlyfTestData.Tables([.. s_contours.Select(static c => c.Length == 0 ? [] : GlyfTestData.Simple(GlyfTestData.On(c)))]);
        FontTableWriter hmtx = new();
        foreach (int advance in s_advances)
        {
            hmtx.U16(advance).S16(0);
        }

        List<(int Platform, int Encoding, int Language, int NameId, string Value)> names =
        [
            (3, 1, 0x409, 1, family),
            (3, 1, 0x409, 2, subfamily),
            (3, 1, 0x409, 4, family + " " + subfamily),
            (3, 1, 0x409, 6, family.Replace(" ", string.Empty, StringComparison.Ordinal) + "-" + subfamily.Replace(" ", string.Empty, StringComparison.Ordinal)),
        ];
        List<(string Tag, byte[] Data)> tables =
        [
            ("head", TableBytes.Head(unitsPerEm: 1000, macStyle: macStyle, indexToLocFormat: 1, xMin: 0, yMin: 0, xMax: 500, yMax: 700)),
            ("hhea", TableBytes.Hhea(ascender: 800, descender: -200, lineGap: 0, numberOfMetrics: 4)),
            ("maxp", TableBytes.Maxp10(4)),
            ("hmtx", hmtx.ToArray()),
            ("cmap", cmap),
            ("loca", loca),
            ("glyf", glyf),
            ("OS/2", TableBytes.Os2(4, weight: weight, width: 5, selection: selection)),
            ("post", TableBytes.PostHeader(0x00030000).ToArray()),
            ("name", NameTable(names)),
        ];
        if (colour)
        {
            // A colour bitmap table: the face reports Cbdt; its content is never read here.
            tables.Add(("CBDT", [0, 3, 0, 0]));
        }

        return SfntTestFonts.Font(SfntTestFonts.TrueType, tables);
    }

    private static byte[] NameTable(List<(int Platform, int Encoding, int Language, int NameId, string Value)> records)
    {
        var values = new List<byte[]>();
        foreach ((_, _, _, _, string value) in records)
        {
            values.Add(Encoding.BigEndianUnicode.GetBytes(value));
        }

        FontTableWriter writer = new FontTableWriter().U16(0).U16(records.Count).U16(6 + (12 * records.Count));
        int offset = 0;
        for (int i = 0; i < records.Count; i++)
        {
            (int platform, int encoding, int language, int nameId, _) = records[i];
            writer.U16(platform).U16(encoding).U16(language).U16(nameId).U16(values[i].Length).U16(offset);
            offset += values[i].Length;
        }

        foreach (byte[] value in values)
        {
            writer.Bytes(value);
        }

        return writer.ToArray();
    }

    /// <summary>A provider that wraps a real one, with a version that the test changes, and counts the families it is asked for.</summary>
    private sealed class CountingProvider : IFontProvider
    {
        private readonly FontProvider _inner;
        private int _resolves;

        public CountingProvider(FontProvider inner)
        {
            _inner = inner;
            Version = 1000;
        }

        public long Version { get; set; }

        public int Resolves => Volatile.Read(ref _resolves);

        public FontResolution Resolve(in FontRequest request)
        {
            _ = Interlocked.Increment(ref _resolves);
            return _inner.Resolve(request);
        }

        public FontFace? FindFallback(in FallbackRequest request)
        {
            _ = Interlocked.Increment(ref _resolves);
            return _inner.FindFallback(request);
        }

        public IReadOnlyList<FontFamilyInfo> GetFamilies()
        {
            return _inner.GetFamilies();
        }
    }
}
