// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.RichText;

/// <summary>
/// Tests of the run properties (T11.01.06, FR-TXT-080 to FR-TXT-085, FR-TXT-087, FR-TXT-089 to FR-TXT-092): declared values,
/// size rounding and every range limit, enumeration slots with raw tokens, fonts, highlight, hyperlinks, the proofing defaults and
/// <c>ClearAll</c>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-080")]
[Requirement("FR-TXT-081")]
[Requirement("FR-TXT-082")]
[Requirement("FR-TXT-083")]
[Requirement("FR-TXT-084")]
[Requirement("FR-TXT-085")]
[Requirement("FR-TXT-087")]
[Requirement("FR-TXT-089")]
[Requirement("FR-TXT-090")]
[Requirement("FR-TXT-091")]
[Requirement("FR-TXT-092")]
public sealed class RunPropertiesTests
{
    private const string MainNamespace = "http://schemas.openxmlformats.org/drawingml/2006/main";

    // ---- Fixtures ----

    private static Length Centipoints(long value)
    {
        return Length.FromCentipoints(value);
    }

    private static (Presentation Presentation, RunProperties Properties) Attached()
    {
        var presentation = new Presentation();
        var properties = new RunProperties();
        properties.AttachTo(presentation);
        return (presentation, properties);
    }

    private static PreservedPayload Payload(string name)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, PreservedAnchor.BeforeChild(0), MainNamespace, name, "<a:" + name + " xmlns:a=\"" + MainNamespace + "\"/>", "a");
    }

    // ---- Declared values ----

    [TestMethod]
    public void NewProperties_DeclareNothing()
    {
        var properties = new RunProperties();

        Assert.IsNull(properties.Size);
        Assert.IsNull(properties.Bold);
        Assert.IsNull(properties.Italic);
        Assert.IsNull(properties.Underline);
        Assert.IsNull(properties.UnderlineRawToken);
        Assert.IsNull(properties.Strike);
        Assert.IsNull(properties.StrikeRawToken);
        Assert.IsNull(properties.Caps);
        Assert.IsNull(properties.CapsRawToken);
        Assert.IsNull(properties.Spacing);
        Assert.IsNull(properties.KerningMinSize);
        Assert.IsNull(properties.Baseline);
        Assert.IsNull(properties.Language);
        Assert.IsNull(properties.AlternateLanguage);
        Assert.IsNull(properties.Kumimoji);
        Assert.IsNull(properties.NormalizeHeight);
        Assert.IsNull(properties.NoProof);
        Assert.IsNull(properties.Dirty);
        Assert.IsNull(properties.SpellingError);
        Assert.IsNull(properties.SmartTagClean);
        Assert.IsNull(properties.SmartTagId);
        Assert.IsNull(properties.Bookmark);
        Assert.IsNull(properties.Latin);
        Assert.IsNull(properties.EastAsian);
        Assert.IsNull(properties.ComplexScript);
        Assert.IsNull(properties.Symbol);
        Assert.IsNull(properties.Highlight);
        Assert.IsNull(properties.ClickHyperlink);
        Assert.IsNull(properties.HoverHyperlink);
        Assert.IsNull(properties.RightToLeft);
        Assert.IsNull(properties.Parent);
    }

    [TestMethod]
    public void SimpleFlags_StoreDeclaredValuesAndFalseIsDistinctFromNull()
    {
        var properties = new RunProperties
        {
            Bold = false,
            Italic = true,
            Kumimoji = false,
            NormalizeHeight = true,
            NoProof = false,
            RightToLeft = false,
        };

        Assert.AreEqual(false, properties.Bold);
        Assert.AreEqual(true, properties.Italic);
        Assert.AreEqual(false, properties.Kumimoji);
        Assert.AreEqual(true, properties.NormalizeHeight);
        Assert.AreEqual(false, properties.NoProof);
        Assert.AreEqual(false, properties.RightToLeft);

        properties.Bold = null;
        Assert.IsNull(properties.Bold);
    }

    [TestMethod]
    public void LanguageBookmarkAndAlternateLanguage_AreKeptVerbatim()
    {
        var properties = new RunProperties { Language = "EN-us", AlternateLanguage = "zh-Hans-CN", Bookmark = " Mark 1 " };

        Assert.AreEqual("EN-us", properties.Language);
        Assert.AreEqual("zh-Hans-CN", properties.AlternateLanguage);
        Assert.AreEqual(" Mark 1 ", properties.Bookmark);
    }

    // ---- Size ----

    [TestMethod]
    public void Size_StoresWholeCentipointsAndKeepsTheValueExactly()
    {
        var properties = new RunProperties { Size = Length.FromPoints(18) };

        Assert.AreEqual(Centipoints(1800), properties.Size);

        properties.Size = Centipoints(1234);
        Assert.AreEqual(Centipoints(1234), properties.Size);
    }

    [TestMethod]
    public void Size_RoundsToCentipointsHalfAwayFromZeroAtTheTie()
    {
        // One centipoint is 127 EMU, so the exact tie 0.5 cp is not a whole EMU; the values around it round to the nearest.
        var properties = new RunProperties { Size = new Length((127 * 1234) + 63) };
        Assert.AreEqual(Centipoints(1234), properties.Size);

        properties.Size = new Length((127 * 1234) + 64);
        Assert.AreEqual(Centipoints(1235), properties.Size);
    }

    [TestMethod]
    public void Size_RangeIsOnePointToFourThousandPointsAfterRounding()
    {
        var properties = new RunProperties { Size = Length.FromPoints(1) };
        Assert.AreEqual(Centipoints(100), properties.Size);

        properties.Size = Length.FromPoints(4000);
        Assert.AreEqual(Centipoints(400_000), properties.Size);

        // Just below 1 pt that still rounds up to it is accepted; one EMU less rounds to 0.99 pt and is refused.
        properties.Size = new Length((127 * 100) - 63);
        Assert.AreEqual(Centipoints(100), properties.Size);

        properties.Size = Centipoints(500);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = new Length((127 * 100) - 64));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = Centipoints(99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = Length.Zero);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = Centipoints(-100));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = Centipoints(400_001));
        Assert.AreEqual(Centipoints(500), properties.Size, "A refused value leaves the property unchanged.");

        properties.Size = new Length((127 * 400_000) + 63);
        Assert.AreEqual(Centipoints(400_000), properties.Size);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = new Length((127 * 400_000) + 64));
    }

    [TestMethod]
    public void Size_NullRemovesTheDeclaredValue()
    {
        var properties = new RunProperties { Size = Length.FromPoints(12) };

        properties.Size = null;

        Assert.IsNull(properties.Size);
    }

    // ---- Spacing and kerning ----

    [TestMethod]
    public void Spacing_AcceptsMinusFourThousandToFourThousandPointsAndRounds()
    {
        var properties = new RunProperties { Spacing = Length.FromPoints(-4000) };
        Assert.AreEqual(Centipoints(-400_000), properties.Spacing);

        properties.Spacing = Length.FromPoints(4000);
        Assert.AreEqual(Centipoints(400_000), properties.Spacing);

        properties.Spacing = Length.Zero;
        Assert.AreEqual(Length.Zero, properties.Spacing);

        properties.Spacing = new Length((127 * -150) - 64);
        Assert.AreEqual(Centipoints(-151), properties.Spacing, "Negative values round away from zero too.");

        properties.Spacing = new Length((127 * -150) - 63);
        Assert.AreEqual(Centipoints(-150), properties.Spacing);
    }

    [TestMethod]
    public void Spacing_RefusesValuesBeyondFourThousandPoints()
    {
        var properties = new RunProperties { Spacing = Centipoints(25) };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Spacing = Centipoints(400_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Spacing = Centipoints(-400_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Spacing = new Length((127 * -400_000) - 64));
        Assert.AreEqual(Centipoints(25), properties.Spacing);

        properties.Spacing = new Length((127 * 400_000) + 63);
        Assert.AreEqual(Centipoints(400_000), properties.Spacing);
    }

    [TestMethod]
    public void KerningMinSize_AcceptsZeroToFourThousandPoints()
    {
        var properties = new RunProperties { KerningMinSize = Length.Zero };
        Assert.AreEqual(Length.Zero, properties.KerningMinSize, "Zero is a declared value: kerning off.");

        properties.KerningMinSize = Length.FromPoints(4000);
        Assert.AreEqual(Centipoints(400_000), properties.KerningMinSize);

        properties.KerningMinSize = new Length((127 * 1200) + 64);
        Assert.AreEqual(Centipoints(1201), properties.KerningMinSize);
    }

    [TestMethod]
    public void KerningMinSize_RefusesNegativeAndTooLargeValues()
    {
        var properties = new RunProperties { KerningMinSize = Centipoints(1200) };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.KerningMinSize = Centipoints(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.KerningMinSize = new Length(-64));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.KerningMinSize = Centipoints(400_001));
        Assert.AreEqual(Centipoints(1200), properties.KerningMinSize);

        properties.KerningMinSize = new Length(-63);
        Assert.AreEqual(Length.Zero, properties.KerningMinSize, "A value that rounds to zero is zero.");
    }

    // ---- Baseline ----

    [TestMethod]
    public void Baseline_SetterAcceptsMinusHundredToHundredPercent()
    {
        var properties = new RunProperties { Baseline = Ratio.FromPercent(30) };
        Assert.AreEqual(30_000, properties.Baseline!.Value.Units);

        properties.Baseline = Ratio.FromPercent(-25);
        Assert.AreEqual(-25_000, properties.Baseline!.Value.Units);

        properties.Baseline = new Ratio(100_000);
        properties.Baseline = new Ratio(-100_000);
        properties.Baseline = Ratio.Zero;
        Assert.AreEqual(0, properties.Baseline!.Value.Units, "Zero is a declared value.");

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Baseline = new Ratio(100_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Baseline = new Ratio(-100_001));
        Assert.AreEqual(0, properties.Baseline!.Value.Units);
    }

    [TestMethod]
    public void Baseline_ReaderKeepsAnyPercentageAndTheSetterCanReplaceIt()
    {
        var properties = new RunProperties();

        properties.SetBaselineFromFile(new Ratio(250_000));
        Assert.AreEqual(250_000, properties.Baseline!.Value.Units);

        properties.SetBaselineFromFile(new Ratio(int.MinValue));
        Assert.AreEqual(int.MinValue, properties.Baseline!.Value.Units);

        properties.Baseline = Ratio.FromPercent(10);
        Assert.AreEqual(10_000, properties.Baseline!.Value.Units);

        properties.SetBaselineFromFile(null);
        Assert.IsNull(properties.Baseline);
    }

    // ---- Underline, strike and caps ----

    [TestMethod]
    public void Underline_HoldsEverySchemaStyle()
    {
        var properties = new RunProperties();
        TextUnderline[] styles = Enum.GetValues<TextUnderline>().Where(style => style != TextUnderline.Unknown).ToArray();

        Assert.HasCount(18, styles);
        foreach (TextUnderline style in styles)
        {
            properties.Underline = style;
            Assert.AreEqual(style, properties.Underline);
            Assert.IsNull(properties.UnderlineRawToken);
        }

        properties.Underline = null;
        Assert.IsNull(properties.Underline);
    }

    [TestMethod]
    public void Strike_HoldsEverySchemaValue()
    {
        var properties = new RunProperties();
        TextStrike[] values = Enum.GetValues<TextStrike>().Where(value => value != TextStrike.Unknown).ToArray();

        Assert.HasCount(3, values);
        foreach (TextStrike value in values)
        {
            properties.Strike = value;
            Assert.AreEqual(value, properties.Strike);
            Assert.IsNull(properties.StrikeRawToken);
        }
    }

    [TestMethod]
    public void Caps_HoldsEverySchemaValue()
    {
        var properties = new RunProperties();
        TextCaps[] values = Enum.GetValues<TextCaps>().Where(value => value != TextCaps.Unknown).ToArray();

        Assert.HasCount(3, values);
        foreach (TextCaps value in values)
        {
            properties.Caps = value;
            Assert.AreEqual(value, properties.Caps);
            Assert.IsNull(properties.CapsRawToken);
        }
    }

    [TestMethod]
    public void EnumSetters_RefuseUnknownAndUndefinedMembers()
    {
        var properties = new RunProperties { Underline = TextUnderline.Single, Strike = TextStrike.Double, Caps = TextCaps.Small };

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Underline = TextUnderline.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Underline = (TextUnderline)99);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Strike = TextStrike.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Strike = (TextStrike)(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Caps = TextCaps.Unknown);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Caps = (TextCaps)12);

        Assert.AreEqual(TextUnderline.Single, properties.Underline);
        Assert.AreEqual(TextStrike.Double, properties.Strike);
        Assert.AreEqual(TextCaps.Small, properties.Caps);
    }

    [TestMethod]
    public void UnknownTokens_AreKeptWithTheirRawTokenAndReplacedByASchemaMember()
    {
        var properties = new RunProperties();

        properties.SetUnknownUnderline("wavyTriple");
        properties.SetUnknownStrike("tripleStrike");
        properties.SetUnknownCaps("titlecase");

        Assert.AreEqual(TextUnderline.Unknown, properties.Underline);
        Assert.AreEqual("wavyTriple", properties.UnderlineRawToken);
        Assert.AreEqual(TextStrike.Unknown, properties.Strike);
        Assert.AreEqual("tripleStrike", properties.StrikeRawToken);
        Assert.AreEqual(TextCaps.Unknown, properties.Caps);
        Assert.AreEqual("titlecase", properties.CapsRawToken);

        properties.Underline = TextUnderline.Dash;
        properties.Strike = null;
        properties.Caps = TextCaps.All;

        Assert.AreEqual(TextUnderline.Dash, properties.Underline);
        Assert.IsNull(properties.UnderlineRawToken);
        Assert.IsNull(properties.Strike);
        Assert.IsNull(properties.StrikeRawToken);
        Assert.AreEqual(TextCaps.All, properties.Caps);
        Assert.IsNull(properties.CapsRawToken);
    }

    [TestMethod]
    public void UnknownTokens_AreCaseSensitive()
    {
        var properties = new RunProperties();

        properties.SetUnknownUnderline("SNG");

        Assert.AreEqual(TextUnderline.Unknown, properties.Underline);
        Assert.AreEqual("SNG", properties.UnderlineRawToken);
    }

    [TestMethod]
    public void UnknownTokenSetters_RejectNullEmptyAndSchemaTokens()
    {
        var properties = new RunProperties();

        Assert.ThrowsExactly<ArgumentNullException>(() => properties.SetUnknownUnderline(null!));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetUnknownUnderline(string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetUnknownUnderline("sng"));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetUnknownStrike("noStrike"));
        Assert.ThrowsExactly<ArgumentException>(() => properties.SetUnknownCaps("all"));
        Assert.IsNull(properties.Underline);
        Assert.IsNull(properties.Strike);
        Assert.IsNull(properties.Caps);
    }

    // ---- Fonts ----

    [TestMethod]
    public void FontSlots_AreIndependentAndKeepTheirDetails()
    {
        var latin = new TextFont("Calibri", "020F0502020204030204", 34, 0);
        var eastAsian = new TextFont("+mn-ea");
        var complexScript = new TextFont("Arial", null, null, 178);
        var symbol = new TextFont("Wingdings", null, 2, 2);
        var properties = new RunProperties { Latin = latin, EastAsian = eastAsian, ComplexScript = complexScript, Symbol = symbol };

        Assert.AreEqual(latin, properties.Latin);
        Assert.AreEqual(eastAsian, properties.EastAsian);
        Assert.AreEqual(ThemeFontRef.MinorEastAsian, properties.EastAsian!.ThemeReference);
        Assert.AreEqual(complexScript, properties.ComplexScript);
        Assert.AreEqual(symbol, properties.Symbol);

        properties.EastAsian = null;
        Assert.IsNull(properties.EastAsian);
        Assert.AreEqual(latin, properties.Latin);
        Assert.AreEqual(symbol, properties.Symbol);
    }

    [TestMethod]
    public void FontSlots_RecognizeTheSixThemeTypefaces()
    {
        var properties = new RunProperties();
        (string Typeface, ThemeFontRef Reference)[] cases =
        [
            ("+mj-lt", ThemeFontRef.MajorLatin),
            ("+mn-lt", ThemeFontRef.MinorLatin),
            ("+mj-ea", ThemeFontRef.MajorEastAsian),
            ("+mn-ea", ThemeFontRef.MinorEastAsian),
            ("+mj-cs", ThemeFontRef.MajorComplexScript),
            ("+mn-cs", ThemeFontRef.MinorComplexScript),
        ];

        foreach ((string typeface, ThemeFontRef reference) in cases)
        {
            properties.Latin = new TextFont(typeface);
            Assert.AreEqual(reference, properties.Latin.ThemeReference, typeface);
        }

        properties.Latin = new TextFont("Calibri");
        Assert.IsNull(properties.Latin.ThemeReference);
    }

    // ---- Highlight and hyperlinks ----

    [TestMethod]
    public void Highlight_HoldsAColorSpecWithItsTransforms()
    {
        ColorSpec highlight = ColorSpec.FromHex("FFFF00").WithAlpha(Ratio.FromPercent(50));
        var properties = new RunProperties { Highlight = highlight };

        Assert.AreSame(highlight, properties.Highlight);
        Assert.HasCount(1, properties.Highlight!.Transforms);

        properties.Highlight = null;
        Assert.IsNull(properties.Highlight);
    }

    [TestMethod]
    public void Hyperlinks_ClickAndHoverAreSeparateSlots()
    {
        var click = Hyperlink.ToUrl("https://example.com/a");
        Hyperlink hover = Hyperlink.NextSlide;
        var properties = new RunProperties { ClickHyperlink = click, HoverHyperlink = hover };

        Assert.AreEqual(click, properties.ClickHyperlink);
        Assert.AreEqual(hover, properties.HoverHyperlink);

        properties.ClickHyperlink = null;
        Assert.IsNull(properties.ClickHyperlink);
        Assert.AreEqual(hover, properties.HoverHyperlink);
    }

    // ---- Proofing and tagging defaults ----

    [TestMethod]
    public void ProofingAttributes_ReportSchemaDefaultsWhenNotDeclared()
    {
        var properties = new RunProperties();

        Assert.IsTrue(properties.EffectiveDirty);
        Assert.IsFalse(properties.EffectiveSpellingError);
        Assert.IsTrue(properties.EffectiveSmartTagClean);
        Assert.AreEqual(0u, properties.EffectiveSmartTagId);

        Assert.IsNull(properties.Dirty, "A default is not a declared value.");
        Assert.IsNull(properties.SpellingError);
        Assert.IsNull(properties.SmartTagClean);
        Assert.IsNull(properties.SmartTagId);
    }

    [TestMethod]
    public void ProofingAttributes_ReportDeclaredValuesIncludingTheDefaultValue()
    {
        var properties = new RunProperties { Dirty = false, SpellingError = true, SmartTagClean = false, SmartTagId = uint.MaxValue };

        Assert.IsFalse(properties.EffectiveDirty);
        Assert.IsTrue(properties.EffectiveSpellingError);
        Assert.IsFalse(properties.EffectiveSmartTagClean);
        Assert.AreEqual(uint.MaxValue, properties.EffectiveSmartTagId);

        // A declared value that equals the default is still declared and is written back.
        properties.Dirty = true;
        properties.SmartTagId = 0;
        Assert.AreEqual(true, properties.Dirty);
        Assert.AreEqual(0u, properties.SmartTagId);

        properties.Dirty = null;
        properties.SmartTagId = null;
        Assert.IsTrue(properties.EffectiveDirty);
        Assert.AreEqual(0u, properties.EffectiveSmartTagId);
    }

    // ---- Mutation recording ----

    [TestMethod]
    public void Setters_RecordOneMutationEachAndNothingForTheSameValue()
    {
        (Presentation presentation, RunProperties properties) = Attached();
        Action[] changes =
        [
            () => properties.Size = Length.FromPoints(20),
            () => properties.Bold = true,
            () => properties.Italic = true,
            () => properties.Underline = TextUnderline.Wavy,
            () => properties.Strike = TextStrike.Single,
            () => properties.Caps = TextCaps.All,
            () => properties.Spacing = Length.FromPoints(1),
            () => properties.KerningMinSize = Length.FromPoints(12),
            () => properties.Baseline = Ratio.FromPercent(30),
            () => properties.Language = "en-US",
            () => properties.AlternateLanguage = "de-DE",
            () => properties.Kumimoji = true,
            () => properties.NormalizeHeight = true,
            () => properties.NoProof = true,
            () => properties.Dirty = false,
            () => properties.SpellingError = true,
            () => properties.SmartTagClean = false,
            () => properties.SmartTagId = 7,
            () => properties.Bookmark = "b",
            () => properties.Latin = new TextFont("Calibri"),
            () => properties.EastAsian = new TextFont("MS Gothic"),
            () => properties.ComplexScript = new TextFont("Arial"),
            () => properties.Symbol = new TextFont("Wingdings"),
            () => properties.Highlight = ColorSpec.FromHex("00FF00"),
            () => properties.ClickHyperlink = Hyperlink.ToUrl("https://example.com"),
            () => properties.HoverHyperlink = Hyperlink.LastSlide,
            () => properties.RightToLeft = true,
        ];

        foreach (Action change in changes)
        {
            long before = presentation.Version;
            change();
            Assert.AreEqual(before + 1, presentation.Version);

            long after = presentation.Version;
            change();
            Assert.AreEqual(after, presentation.Version, "Assigning the value a property already holds records nothing.");
        }
    }

    [TestMethod]
    public void RefusedValues_RecordNothing()
    {
        (Presentation presentation, RunProperties properties) = Attached();
        long before = presentation.Version;

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Size = Length.Zero);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Spacing = Centipoints(400_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.KerningMinSize = Centipoints(-1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Baseline = new Ratio(100_001));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => properties.Underline = TextUnderline.Unknown);

        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void UnknownTokenSetters_RecordOneMutationAndNothingForTheSameToken()
    {
        (Presentation presentation, RunProperties properties) = Attached();
        long before = presentation.Version;

        properties.SetUnknownUnderline("zigzag");
        Assert.AreEqual(before + 1, presentation.Version);

        properties.SetUnknownUnderline("zigzag");
        Assert.AreEqual(before + 1, presentation.Version);

        properties.SetUnknownUnderline("zigzag2");
        Assert.AreEqual(before + 2, presentation.Version);
        Assert.AreEqual("zigzag2", properties.UnderlineRawToken);
    }

    // ---- ClearAll ----

    private static RunProperties FullyDeclared()
    {
        var properties = new RunProperties
        {
            Size = Length.FromPoints(24),
            Bold = true,
            Italic = false,
            Underline = TextUnderline.WavyDouble,
            Strike = TextStrike.Double,
            Caps = TextCaps.Small,
            Spacing = Length.FromPoints(-2),
            KerningMinSize = Length.Zero,
            Baseline = Ratio.FromPercent(-25),
            Language = "fr-FR",
            AlternateLanguage = "en-GB",
            Kumimoji = true,
            NormalizeHeight = true,
            NoProof = true,
            Dirty = false,
            SpellingError = true,
            SmartTagClean = false,
            SmartTagId = 99,
            Bookmark = "mark",
            Latin = new TextFont("Calibri"),
            EastAsian = new TextFont("MS Gothic"),
            ComplexScript = new TextFont("Arial"),
            Symbol = new TextFont("Wingdings"),
            Highlight = ColorSpec.FromHex("FFFF00"),
            ClickHyperlink = Hyperlink.ToUrl("https://example.com/click"),
            HoverHyperlink = Hyperlink.ToUrl("https://example.com/hover"),
            RightToLeft = true,
        };

        properties.SetUnknownStrike("x");
        properties.SetUnknownCaps("y");
        properties.SetUnknownUnderline("z");
        return properties;
    }

    private static void AssertDeclaresNothing(RunProperties properties)
    {
        Assert.IsNull(properties.Size);
        Assert.IsNull(properties.Bold);
        Assert.IsNull(properties.Italic);
        Assert.IsNull(properties.Underline);
        Assert.IsNull(properties.UnderlineRawToken);
        Assert.IsNull(properties.Strike);
        Assert.IsNull(properties.StrikeRawToken);
        Assert.IsNull(properties.Caps);
        Assert.IsNull(properties.CapsRawToken);
        Assert.IsNull(properties.Spacing);
        Assert.IsNull(properties.KerningMinSize);
        Assert.IsNull(properties.Baseline);
        Assert.IsNull(properties.Language);
        Assert.IsNull(properties.AlternateLanguage);
        Assert.IsNull(properties.Kumimoji);
        Assert.IsNull(properties.NormalizeHeight);
        Assert.IsNull(properties.NoProof);
        Assert.IsNull(properties.Dirty);
        Assert.IsNull(properties.SpellingError);
        Assert.IsNull(properties.SmartTagClean);
        Assert.IsNull(properties.SmartTagId);
        Assert.IsNull(properties.Bookmark);
        Assert.IsNull(properties.Latin);
        Assert.IsNull(properties.EastAsian);
        Assert.IsNull(properties.ComplexScript);
        Assert.IsNull(properties.Symbol);
        Assert.IsNull(properties.Highlight);
        Assert.IsNull(properties.ClickHyperlink);
        Assert.IsNull(properties.HoverHyperlink);
        Assert.IsNull(properties.RightToLeft);
    }

    [TestMethod]
    public void ClearAll_RemovesEveryDeclaredValue()
    {
        RunProperties properties = FullyDeclared();
        Assert.AreEqual(TextUnderline.Unknown, properties.Underline, "The fixture declares an unknown underline last.");

        properties.ClearAll();

        AssertDeclaresNothing(properties);
        Assert.IsTrue(properties.EffectiveDirty);
        Assert.AreEqual(0u, properties.EffectiveSmartTagId);
    }

    [TestMethod]
    public void ClearAll_KeepsPreservedPayloads()
    {
        RunProperties properties = FullyDeclared();
        PreservedPayload first = Payload("first");
        PreservedPayload second = Payload("second");
        properties.Preserved.Add(first);
        properties.Preserved.Add(second);

        properties.ClearAll();

        AssertDeclaresNothing(properties);
        Assert.IsTrue(properties.HasPreserved);
        Assert.HasCount(2, properties.Preserved);
        Assert.AreSame(first, properties.Preserved[0]);
        Assert.AreSame(second, properties.Preserved[1]);
    }

    [TestMethod]
    public void ClearAll_RecordsOneMutationAndNothingWhenThereIsNothingToClear()
    {
        (Presentation presentation, RunProperties properties) = Attached();

        long before = presentation.Version;
        properties.ClearAll();
        Assert.AreEqual(before, presentation.Version, "Clearing properties that declare nothing changes nothing.");

        properties.Bold = true;
        properties.Language = "en-US";
        properties.Size = Length.FromPoints(10);
        before = presentation.Version;
        properties.ClearAll();
        Assert.AreEqual(before + 1, presentation.Version);

        before = presentation.Version;
        properties.ClearAll();
        Assert.AreEqual(before, presentation.Version);
    }

    [TestMethod]
    public void ClearAll_DoesNotClearAPropertySetBack()
    {
        var properties = new RunProperties { Dirty = true, SmartTagId = 0 };

        properties.ClearAll();
        properties.Dirty = true;

        Assert.AreEqual(true, properties.Dirty, "A default-valued declaration made after ClearAll is a declaration.");
        Assert.IsNull(properties.SmartTagId);
    }

    // ---- Clone ----

    [TestMethod]
    public void Clone_CopiesDeclaredValuesAndPreservedPayloadsIntoADetachedNode()
    {
        (Presentation presentation, RunProperties original) = Attached();
        original.Size = Length.FromPoints(30);
        original.Latin = new TextFont("Calibri");
        original.Highlight = ColorSpec.FromHex("FFFF00");
        original.ClickHyperlink = Hyperlink.ToUrl("https://example.com");
        original.SetUnknownCaps("fancy");
        PreservedPayload payload = Payload("extra");
        original.Preserved.Add(payload);
        long version = presentation.Version;

        RunProperties copy = original.Clone();

        Assert.AreNotSame(original, copy);
        Assert.IsNull(copy.Parent);
        Assert.IsNull(copy.Presentation);
        Assert.AreEqual(original.Size, copy.Size);
        Assert.AreEqual(original.Latin, copy.Latin);
        Assert.AreSame(original.Highlight, copy.Highlight);
        Assert.AreEqual(original.ClickHyperlink, copy.ClickHyperlink);
        Assert.AreEqual(TextCaps.Unknown, copy.Caps);
        Assert.AreEqual("fancy", copy.CapsRawToken);
        Assert.HasCount(1, copy.Preserved);
        Assert.AreSame(payload, copy.Preserved[0]);
        Assert.AreEqual(version, presentation.Version, "Cloning does not mutate the source.");

        copy.Size = Length.FromPoints(8);
        copy.ClearAll();
        Assert.AreEqual(Length.FromPoints(30), original.Size, "The copy does not share state with the original.");
        Assert.HasCount(1, original.Preserved);
    }

    [TestMethod]
    public void Clone_OfEmptyPropertiesDoesNotAllocatePreservedContent()
    {
        var original = new RunProperties();

        RunProperties copy = original.Clone();

        AssertDeclaresNothing(copy);
        Assert.IsFalse(copy.HasPreserved);
    }
}
