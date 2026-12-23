// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Styles;

namespace PowerSharp.Tests.Formats.Odf.Text;

/// <summary>
/// An <see cref="OdfTextReader"/> with the text mappers of T23.08.04 and T23.08.05 over a document whose styles are written by hand: what the tests of
/// the two mappers read their paragraphs with.
/// </summary>
internal sealed class OdfTextMapperRun : IDisposable
{
    public const string PartName = "content.xml";

    private const string MasterStart =
        "<office:font-face-decls>"
        + "<style:font-face style:name=\"Arial\" svg:font-family=\"Arial\"/>"
        + "<style:font-face style:name=\"MS Mincho\" svg:font-family=\"'MS Mincho'\"/>"
        + "<style:font-face style:name=\"Tahoma\" svg:font-family=\"Tahoma\"/>"
        + "</office:font-face-decls>"
        + "<office:styles>"
        + "<style:default-style style:family=\"graphic\"><style:text-properties fo:font-size=\"18pt\" style:font-name=\"Arial\"/></style:default-style>"
        + "<style:default-style style:family=\"paragraph\"><style:text-properties fo:font-size=\"12pt\"/></style:default-style>"
        + "<style:style style:name=\"Base\" style:family=\"paragraph\"><style:text-properties fo:font-size=\"20pt\"/></style:style>";

    private const string MasterEnd = "</office:styles>";

    private readonly StyleEmissionRun _run;

    public OdfTextMapperRun(string stylesPart = "", string automaticStyles = "", bool inheritModelDefaults = false, Func<OdfTextMapperRun, IOdfTextExtension>? extension = null, ResourceLimits? limits = null)
    {
        _run = new StyleEmissionRun(limits);
        _run.ReadStylesPart(MasterStart + stylesPart + MasterEnd);
        _run.ReadContentPart("<office:automatic-styles>" + automaticStyles + "</office:automatic-styles>");
        Capture = new OdfPreservationCapture(_run.Scope, true, PartName);
        Names = new StyleNameMemory(_run.Scope, PartName);
        Emitter = new TextStyleEmitter(_run.Resolver, _run.Index);
        Mapper = new OdfTextPropertiesMapper(
            _run.Scope,
            Emitter,
            _run.Resolver,
            _run.Index.FontFaces,
            null,
            inheritModelDefaults ? Emitter.ModelDefaultLayers() : null);
        Extension = extension is null ? Mapper : extension(this);
        Reader = new OdfTextReader(_run.Scope, OdfStyleSource.Content, Capture, Names, PartName, Extension);
    }

    public OperationScope Scope => _run.Scope;

    public OdfStyleIndex Index => _run.Index;

    public OdfStyleResolver Resolver => _run.Resolver;

    public OdfPreservationCapture Capture { get; }

    public StyleNameMemory Names { get; }

    public TextStyleEmitter Emitter { get; }

    public OdfTextPropertiesMapper Mapper { get; }

    public IOdfTextExtension Extension { get; }

    public OdfTextReader Reader { get; }

    public string[] Codes => _run.Codes;

    public CollectingDiagnosticsSink Sink => _run.Sink;

    public XmlReader Open(string body)
    {
        string xml = "<office:document-content " + StyleEmissionRun.Namespaces + " xmlns:xlink=\"http://www.w3.org/1999/xlink\" office:version=\"1.4\">"
            + "<draw:text-box>" + body + "</draw:text-box><text:p>after</text:p></office:document-content>";
        XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, PartName);
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "text-box")
            {
                return reader;
            }
        }

        throw new InvalidOperationException("No text box");
    }

    public Paragraph ReadParagraph(string content, string attributes = "")
    {
        using XmlReader reader = Open("<text:p" + attributes + ">" + content + "</text:p>");
        return Reader.ReadTextBody(reader).Paragraphs[0];
    }

    public void Dispose()
    {
        _run.Dispose();
    }
}

/// <summary>
/// Tests of <see cref="OdfTextPropertiesMapper"/> and <see cref="UnderlineMap"/> (T23.08.04, FR-ODP-196, FR-ODP-197, SR-ODP-030): one case for each
/// property of <c>style:text-properties</c> that maps, one for each row of table 5.7 (underlines), and one for each property that is reported as
/// preserved only (PS2325). The expected values are worked out from ODF 1.4 part 3 and spec 23 section 5.7, not from the mapper.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-196")]
[Requirement("FR-ODP-197")]
[Requirement("SR-ODP-030")]
public sealed class OdfTextPropertiesMapperTests
{
    // The run properties of the one run of a paragraph that has a span with the given text properties.
    private static RunProperties Map(string textProperties, out string[] codes, string stylesPart = "", string? paragraphStyle = null)
    {
        using var run = new OdfTextMapperRun(
            stylesPart,
            "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties " + textProperties + "/></style:style>"
            + "<style:style style:name=\"P1\" style:family=\"paragraph\"" + (paragraphStyle is null ? string.Empty : " style:parent-style-name=\"" + paragraphStyle + "\"") + "/>");
        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\">x</text:span>", " text:style-name=\"P1\"");
        codes = run.Codes;
        return ((Run)paragraph.Items[0]).Properties;
    }

    private static RunProperties Map(string textProperties)
    {
        return Map(textProperties, out _);
    }

    // ---- Fonts and size ----

    [TestMethod]
    public void FontNames_OfAllThreeScripts_ResolveThroughTheFontFaces()
    {
        RunProperties properties = Map(
            "style:font-name=\"Tahoma\" style:font-name-asian=\"MS Mincho\" style:font-name-complex=\"Arial\"");

        Assert.AreEqual("Tahoma", properties.Latin?.Typeface);
        Assert.AreEqual("MS Mincho", properties.EastAsian?.Typeface);
        Assert.AreEqual("Arial", properties.ComplexScript?.Typeface);
    }

    [TestMethod]
    public void FontFamily_WithoutAFontName_GivesTheFirstFamily()
    {
        RunProperties properties = Map("fo:font-family=\"Verdana, sans-serif\"");

        Assert.AreEqual("Verdana", properties.Latin?.Typeface);
    }

    [TestMethod]
    public void FontSize_InPoints_IsTheSize()
    {
        RunProperties properties = Map("fo:font-size=\"24pt\"");

        Assert.AreEqual(Length.FromPoints(24), properties.Size);
    }

    [TestMethod]
    public void FontSize_InCentimeters_IsConvertedToCentipoints()
    {
        // 1 cm is 28.3465 pt; the model keeps hundredths of a point.
        RunProperties properties = Map("fo:font-size=\"1cm\"");

        Assert.AreEqual(Length.FromCentipoints(2835), properties.Size);
    }

    [TestMethod]
    public void FontSize_AsPercent_IsOfTheParagraphSize()
    {
        // The paragraph style P1 has the parent Base (20 pt); 150 % of 20 pt is 30 pt.
        RunProperties properties = Map("fo:font-size=\"150%\"", out _, paragraphStyle: "Base");

        Assert.AreEqual(Length.FromPoints(30), properties.Size);
    }

    [TestMethod]
    public void FontSize_AsPercent_InAStyleWithAParent_IsOfTheParentsSize()
    {
        // T2 is 50 % of its parent T0 (40 pt): 20 pt; the span's own 200 % would be relative to the paragraph, so use T2 itself.
        using var run = new OdfTextMapperRun(
            "<style:style style:name=\"T0\" style:family=\"text\"><style:text-properties fo:font-size=\"40pt\"/></style:style>",
            "<style:style style:name=\"T2\" style:family=\"text\" style:parent-style-name=\"T0\"><style:text-properties fo:font-size=\"50%\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T2\">x</text:span>");

        Assert.AreEqual(Length.FromPoints(20), ((Run)paragraph.Items[0]).Properties.Size);
    }

    [TestMethod]
    public void FontSize_OutOfRange_IsReported()
    {
        RunProperties properties = Map("fo:font-size=\"0.2pt\"", out string[] codes);

        Assert.AreNotEqual(Length.FromCentipoints(20), properties.Size);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    public void FontSize_EqualToTheInheritedSize_IsNotDeclared()
    {
        using var run = new OdfTextMapperRun(inheritModelDefaults: true);

        Paragraph paragraph = run.ReadParagraph("x");

        Assert.IsNull(((Run)paragraph.Items[0]).Properties.Size);
    }

    [TestMethod]
    public void FontSize_DifferentFromTheInheritedSize_IsDeclared()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-size=\"30pt\"/></style:style>",
            inheritModelDefaults: true);

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\">x</text:span>");

        Assert.AreEqual(Length.FromPoints(30), ((Run)paragraph.Items[0]).Properties.Size);
    }

    // ---- Weight and slant ----

    [TestMethod]
    [DataRow("bold", true)]
    [DataRow("700", true)]
    [DataRow("600", true)]
    [DataRow("500", false)]
    [DataRow("400", false)]
    [DataRow("normal", false)]
    public void FontWeight_FromSixHundred_IsBold(string weight, bool expected)
    {
        RunProperties properties = Map("fo:font-weight=\"" + weight + "\"");

        Assert.AreEqual(expected, properties.Bold);
    }

    [TestMethod]
    public void FontWeight_ThatIsNotAWeight_IsReported()
    {
        RunProperties properties = Map("fo:font-weight=\"heavy\"", out string[] codes);

        Assert.IsNull(properties.Bold);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    [DataRow("italic", true)]
    [DataRow("oblique", true)]
    [DataRow("normal", false)]
    public void FontStyle_ItalicAndOblique_AreItalic(string style, bool expected)
    {
        RunProperties properties = Map("fo:font-style=\"" + style + "\"");

        Assert.AreEqual(expected, properties.Italic);
    }

    // ---- Underline (table 5.7) ----

    [TestMethod]
    [DataRow("none", "none", "auto", null, TextUnderline.None)]
    [DataRow("solid", "single", "auto", "skip-white-space", TextUnderline.Words)]
    [DataRow("solid", "single", "auto", null, TextUnderline.Single)]
    [DataRow("solid", "double", "auto", null, TextUnderline.Double)]
    [DataRow("solid", "single", "bold", null, TextUnderline.Heavy)]
    [DataRow("dotted", "single", "auto", null, TextUnderline.Dotted)]
    [DataRow("dotted", "single", "bold", null, TextUnderline.DottedHeavy)]
    [DataRow("dash", "single", "auto", null, TextUnderline.Dash)]
    [DataRow("dash", "single", "bold", null, TextUnderline.DashHeavy)]
    [DataRow("long-dash", "single", "auto", null, TextUnderline.DashLong)]
    [DataRow("long-dash", "single", "bold", null, TextUnderline.DashLongHeavy)]
    [DataRow("dot-dash", "single", "auto", null, TextUnderline.DotDash)]
    [DataRow("dot-dash", "single", "bold", null, TextUnderline.DotDashHeavy)]
    [DataRow("dot-dot-dash", "single", "auto", null, TextUnderline.DotDotDash)]
    [DataRow("dot-dot-dash", "single", "bold", null, TextUnderline.DotDotDashHeavy)]
    [DataRow("wave", "single", "auto", null, TextUnderline.Wavy)]
    [DataRow("wave", "single", "bold", null, TextUnderline.WavyHeavy)]
    [DataRow("wave", "double", "auto", null, TextUnderline.WavyDouble)]
    public void Underline_EachRowOfTable57_MapsToItsValue(string style, string type, string width, string? mode, TextUnderline expected)
    {
        string attributes = "style:text-underline-style=\"" + style + "\" style:text-underline-type=\"" + type + "\" style:text-underline-width=\"" + width + "\""
            + (mode is null ? string.Empty : " style:text-underline-mode=\"" + mode + "\"");

        RunProperties properties = Map(attributes, out string[] codes);

        Assert.AreEqual(expected, properties.Underline);
        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void Underline_WithAStyleOnly_IsASingleLine()
    {
        // ODF: a style without a type is a single line.
        Assert.AreEqual(TextUnderline.Dash, Map("style:text-underline-style=\"dash\"").Underline);
    }

    [TestMethod]
    public void Underline_WithATypeOnly_IsASolidLine()
    {
        Assert.AreEqual(TextUnderline.Double, Map("style:text-underline-type=\"double\"").Underline);
    }

    [TestMethod]
    public void Underline_ThickAndBoldWidths_AreHeavy()
    {
        Assert.AreEqual(TextUnderline.Heavy, Map("style:text-underline-style=\"solid\" style:text-underline-width=\"thick\"").Underline);
    }

    [TestMethod]
    public void Underline_WithAnyOtherWidth_IsNormal()
    {
        Assert.AreEqual(TextUnderline.Single, Map("style:text-underline-style=\"solid\" style:text-underline-width=\"2pt\"").Underline);
    }

    [TestMethod]
    public void Underline_DoubleDotted_IsApproximatedBySingleDotted()
    {
        RunProperties properties = Map("style:text-underline-style=\"dotted\" style:text-underline-type=\"double\"", out string[] codes);

        Assert.AreEqual(TextUnderline.Dotted, properties.Underline);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void Underline_UnknownStyle_IsReported()
    {
        RunProperties properties = Map("style:text-underline-style=\"zigzag\"", out string[] codes);

        Assert.IsNull(properties.Underline);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    public void Underline_InheritedFromAParagraphStyle_AppliesToTheRun()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties style:text-underline-style=\"solid\" style:text-underline-type=\"single\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph("x", " text:style-name=\"P1\"");

        Assert.AreEqual(TextUnderline.Single, ((Run)paragraph.Items[0]).Properties.Underline);
    }

    [TestMethod]
    public void UnderlineColor_OtherThanFontColor_IsTheFillOfTheUnderline()
    {
        RunProperties properties = Map("style:text-underline-style=\"solid\" style:text-underline-color=\"#ff0000\"", out string[] codes);

        Assert.AreEqual("FF0000", ((SolidFill)((UnderlineFill.Explicit)properties.UnderlineFill!).Fill).Color.Srgb.ToHex());
        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void UnderlineColor_FontColor_IsNotReported()
    {
        _ = Map("style:text-underline-style=\"solid\" style:text-underline-color=\"font-color\"", out string[] codes);

        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void UnderlineMap_ReverseLookup_IsTheLeftInverseOfTheForwardLookup()
    {
        // SR-ODP-030: forward(reverse(v)) = v for every value the table has.
        Assert.HasCount(18, UnderlineMap.Values);
        foreach (TextUnderline value in UnderlineMap.Values)
        {
            OdfUnderline odf = UnderlineMap.FromModel(value);

            Assert.AreEqual(value, UnderlineMap.ToModel(odf, out bool approximated), value.ToString());
            Assert.IsFalse(approximated, value.ToString());
        }
    }

    [TestMethod]
    public void UnderlineMap_ForwardLookup_ProducesEveryValueOfTheTable()
    {
        // The table is onto the 18 values: some combination of the ODF tokens gives each of them.
        var produced = new HashSet<TextUnderline>();
        foreach (OdfUnderlineStyle style in Enum.GetValues<OdfUnderlineStyle>())
        {
            foreach (OdfUnderlineType type in Enum.GetValues<OdfUnderlineType>())
            {
                foreach (OdfUnderlineWidth width in Enum.GetValues<OdfUnderlineWidth>())
                {
                    _ = produced.Add(UnderlineMap.ToModel(new OdfUnderline(style, type, width), out _));
                    _ = produced.Add(UnderlineMap.ToModel(new OdfUnderline(style, type, width, WordsOnly: true), out _));
                }
            }
        }

        CollectionAssert.AreEquivalent(UnderlineMap.Values.ToArray(), produced.ToArray());
    }

    [TestMethod]
    public void UnderlineMap_TokensRoundTrip()
    {
        foreach (OdfUnderlineStyle style in Enum.GetValues<OdfUnderlineStyle>())
        {
            Assert.IsTrue(UnderlineMap.TryParseStyle(UnderlineMap.StyleToken(style), out OdfUnderlineStyle parsed));
            Assert.AreEqual(style, parsed);
        }

        foreach (OdfUnderlineType type in Enum.GetValues<OdfUnderlineType>())
        {
            Assert.IsTrue(UnderlineMap.TryParseType(UnderlineMap.TypeToken(type), out OdfUnderlineType parsed));
            Assert.AreEqual(type, parsed);
        }

        Assert.AreEqual(OdfUnderlineWidth.Bold, UnderlineMap.ParseWidth(UnderlineMap.WidthToken(OdfUnderlineWidth.Bold)));
        Assert.AreEqual(OdfUnderlineWidth.Normal, UnderlineMap.ParseWidth(UnderlineMap.WidthToken(OdfUnderlineWidth.Normal)));
    }

    [TestMethod]
    public void UnderlineMap_DrawingMlTokens_AreTheOnesOfTheSchema()
    {
        // The 18 values of ST_TextUnderlineType, as ECMA-376 part 1 section 20.1.10.82 spells them.
        string[] expected =
        [
            "none", "words", "sng", "dbl", "heavy", "dotted", "dottedHeavy", "dash", "dashHeavy", "dashLong", "dashLongHeavy",
            "dotDash", "dotDashHeavy", "dotDotDash", "dotDotDashHeavy", "wavy", "wavyHeavy", "wavyDbl",
        ];

        CollectionAssert.AreEquivalent(expected, UnderlineMap.Values.Select(UnderlineMap.DrawingMlToken).ToArray());
    }

    // ---- Strike ----

    [TestMethod]
    [DataRow("solid", "single", TextStrike.Single)]
    [DataRow("solid", "double", TextStrike.Double)]
    [DataRow("none", "none", TextStrike.None)]
    [DataRow("solid", "none", TextStrike.None)]
    public void LineThrough_MapsToTheStrike(string style, string type, TextStrike expected)
    {
        RunProperties properties = Map("style:text-line-through-style=\"" + style + "\" style:text-line-through-type=\"" + type + "\"", out string[] codes);

        Assert.AreEqual(expected, properties.Strike);
        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void LineThrough_WithAStyleOnly_IsSingle()
    {
        Assert.AreEqual(TextStrike.Single, Map("style:text-line-through-style=\"solid\"").Strike);
    }

    [TestMethod]
    public void LineThrough_Dotted_IsASingleLineAndReported()
    {
        RunProperties properties = Map("style:text-line-through-style=\"dotted\"", out string[] codes);

        Assert.AreEqual(TextStrike.Single, properties.Strike);
        CollectionAssert.Contains(codes, "PS2325");
    }

    // ---- Capitals ----

    [TestMethod]
    public void FontVariant_SmallCaps_IsSmallCapitals()
    {
        Assert.AreEqual(TextCaps.Small, Map("fo:font-variant=\"small-caps\"").Caps);
    }

    [TestMethod]
    public void TextTransform_Uppercase_IsAllCapitals()
    {
        Assert.AreEqual(TextCaps.All, Map("fo:text-transform=\"uppercase\"").Caps);
    }

    [TestMethod]
    public void TextTransform_None_AndNormalVariant_AreNoCapitals()
    {
        Assert.AreEqual(TextCaps.None, Map("fo:text-transform=\"none\" fo:font-variant=\"normal\"").Caps);
    }

    [TestMethod]
    [DataRow("lowercase")]
    [DataRow("capitalize")]
    public void TextTransform_LowercaseAndCapitalize_ArePreservedOnly(string transform)
    {
        RunProperties properties = Map("fo:text-transform=\"" + transform + "\"", out string[] codes);

        Assert.IsNull(properties.Caps);
        CollectionAssert.Contains(codes, "PS2325");
    }

    // ---- Position, spacing, kerning ----

    [TestMethod]
    [DataRow("super", 33.0)]
    [DataRow("sub", -33.0)]
    [DataRow("super 58%", 33.0)]
    [DataRow("sub 58%", -33.0)]
    [DataRow("20% 80%", 20.0)]
    [DataRow("-15%", -15.0)]
    [DataRow("0% 100%", 0.0)]
    public void TextPosition_IsTheBaselineShift(string position, double percent)
    {
        RunProperties properties = Map("style:text-position=\"" + position + "\"");

        Assert.AreEqual(percent, properties.Baseline?.Percent ?? double.NaN, 0.001);
    }

    [TestMethod]
    public void TextPosition_BeyondTheModelsRange_IsClampedAndReported()
    {
        RunProperties properties = Map("style:text-position=\"250%\"", out string[] codes);

        Assert.AreEqual(100.0, properties.Baseline?.Percent ?? double.NaN, 0.001);
        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void TextPosition_ThatIsNotAPosition_IsReported()
    {
        RunProperties properties = Map("style:text-position=\"high\"", out string[] codes);

        Assert.IsNull(properties.Baseline);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    public void LetterSpacing_IsTheCharacterSpacing()
    {
        // 0.1 cm is 2.83465 pt, which the model keeps as 283 centipoints.
        Assert.AreEqual(Length.FromCentipoints(283), Map("fo:letter-spacing=\"0.1cm\"").Spacing);
    }

    [TestMethod]
    public void LetterSpacing_Normal_IsZero()
    {
        Assert.AreEqual(Length.FromCentipoints(0), Map("fo:letter-spacing=\"normal\"").Spacing);
    }

    [TestMethod]
    public void LetterSpacing_Negative_IsKept()
    {
        Assert.AreEqual(Length.FromPoints(-1), Map("fo:letter-spacing=\"-1pt\"").Spacing);
    }

    [TestMethod]
    public void LetterKerning_True_TurnsKerningOnForEverySize()
    {
        Assert.AreEqual(Length.FromPoints(1), Map("style:letter-kerning=\"true\"").KerningMinSize);
    }

    [TestMethod]
    public void LetterKerning_False_TurnsKerningOff()
    {
        Assert.AreEqual(Length.FromCentipoints(0), Map("style:letter-kerning=\"false\"").KerningMinSize);
    }

    // ---- Language, highlight ----

    [TestMethod]
    [DataRow("fo:language=\"en\" fo:country=\"US\"", "en-US")]
    [DataRow("fo:language=\"de\"", "de")]
    [DataRow("fo:language=\"SR\" fo:script=\"latn\" fo:country=\"rs\"", "sr-Latn-RS")]
    [DataRow("fo:language=\"zh\" fo:script=\"Hans\"", "zh-Hans")]
    public void Language_IsABcp47Tag(string attributes, string expected)
    {
        Assert.AreEqual(expected, Map(attributes).Language);
    }

    [TestMethod]
    public void Language_None_IsNoLanguage()
    {
        Assert.IsNull(Map("fo:language=\"none\" fo:country=\"none\"").Language);
    }

    [TestMethod]
    public void Language_ThatIsNotWellFormed_IsReported()
    {
        RunProperties properties = Map("fo:language=\"e!\"", out string[] codes);

        Assert.IsNull(properties.Language);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    public void BackgroundColor_IsTheHighlight()
    {
        RunProperties properties = Map("fo:background-color=\"#ffff00\"");

        Assert.AreEqual(new Rgb24(255, 255, 0), properties.Highlight?.Srgb);
    }

    [TestMethod]
    public void BackgroundColor_Transparent_IsNoHighlight()
    {
        Assert.IsNull(Map("fo:background-color=\"transparent\"").Highlight);
    }

    // ---- Preserved only: the model has no slot for them yet ----

    [TestMethod]
    public void Color_IsTheFillOfTheText()
    {
        RunProperties properties = Map("fo:color=\"#ff0000\"", out string[] codes);

        Assert.AreEqual("FF0000", ((SolidFill)properties.Fill!).Color.Srgb.ToHex());
        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void Color_ThatIsNoColor_IsReported()
    {
        RunProperties properties = Map("fo:color=\"reddish\"", out string[] codes);

        Assert.IsNull(properties.Fill);
        CollectionAssert.Contains(codes, "PS2308");
    }

    [TestMethod]
    public void UseWindowFontColor_True_InheritsTheColor()
    {
        RunProperties properties = Map("fo:color=\"#ff0000\" style:use-window-font-color=\"true\" loext:opacity=\"0%\"", out string[] codes);

        Assert.IsNull(properties.Fill);
        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    [DataRow("fo:color=\"#ff0000\"", "style:use-window-font-color=\"true\"", "scheme")]
    [DataRow("style:use-window-font-color=\"true\"", "fo:color=\"#ff0000\"", "FF0000")]
    [DataRow("fo:color=\"#ff0000\"", "fo:font-size=\"20pt\"", "FF0000")]
    public void Color_OfTheNearestStyle_Wins(string paragraph, string span, string expected)
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties " + paragraph + "/></style:style>"
            + "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties " + span + "/></style:style>");

        Paragraph read = run.ReadParagraph("<text:span text:style-name=\"T1\">x</text:span>", " text:style-name=\"P1\"");

        ColorSpec color = ((SolidFill)((Run)read.Items[0]).Properties.Fill!).Color;
        Assert.AreEqual(expected, color.Kind == ColorKind.Scheme && color.Scheme == SchemeColor.Text1 ? "scheme" : color.Srgb.ToHex());
    }

    [TestMethod]
    public void TextShadow_IsPreservedOnly()
    {
        _ = Map("fo:text-shadow=\"1pt 1pt\"", out string[] codes);

        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void TextShadow_None_IsNotReported()
    {
        _ = Map("fo:text-shadow=\"none\"", out string[] codes);

        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void TextOutline_True_IsPreservedOnly()
    {
        _ = Map("style:text-outline=\"true\"", out string[] codes);

        CollectionAssert.Contains(codes, "PS2325");
    }

    [TestMethod]
    public void Opacity_BelowOneHundredPercent_IsTheAlphaOfTheColor()
    {
        RunProperties properties = Map("fo:color=\"#ff0000\" loext:opacity=\"50%\"", out string[] codes);

        Assert.AreEqual(ColorSpec.FromHex("FF0000").WithAlpha(Ratio.FromPercent(50)), ((SolidFill)properties.Fill!).Color);
        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    public void Opacity_OneHundredPercent_IsNotReported()
    {
        _ = Map("loext:opacity=\"100%\"", out string[] codes);

        CollectionAssert.DoesNotContain(codes, "PS2325");
    }

    [TestMethod]
    [DataRow("style:font-relief=\"embossed\"")]
    [DataRow("style:text-scale=\"80%\"")]
    [DataRow("style:text-rotation-angle=\"90\"")]
    [DataRow("style:text-emphasize=\"dot above\"")]
    [DataRow("style:text-combine=\"letters\"")]
    [DataRow("fo:font-size=\"12pt\" style:font-size-asian=\"14pt\"")]
    [DataRow("fo:font-size=\"12pt\" style:font-size-complex=\"14pt\"")]
    [DataRow("fo:font-weight=\"bold\" style:font-weight-asian=\"normal\"")]
    [DataRow("fo:font-style=\"italic\" style:font-style-complex=\"normal\"")]
    public void Properties_OfFrOdp197_AreReportedAsPreservedOnly(string attributes)
    {
        _ = Map(attributes, out string[] codes);

        Assert.IsTrue(codes.Contains("PS2325"), attributes);
    }

    [TestMethod]
    [DataRow("style:font-relief=\"none\"")]
    [DataRow("style:text-scale=\"100%\"")]
    [DataRow("style:text-rotation-angle=\"0\"")]
    [DataRow("style:text-emphasize=\"none\"")]
    [DataRow("style:text-combine=\"none\"")]
    [DataRow("fo:font-size=\"12pt\" style:font-size-asian=\"12pt\" style:font-size-complex=\"12pt\"")]
    [DataRow("fo:font-weight=\"bold\" style:font-weight-asian=\"bold\"")]
    public void Properties_AtTheirNeutralValue_AreNotReported(string attributes)
    {
        _ = Map(attributes, out string[] codes);

        CollectionAssert.DoesNotContain(codes, "PS2325", attributes);
    }

    [TestMethod]
    public void Reports_OfOnePropertyKind_AreDeduplicated()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties style:font-relief=\"embossed\"/></style:style>");

        _ = run.ReadParagraph("<text:span text:style-name=\"T1\">a</text:span><text:span text:style-name=\"T1\">b</text:span>");

        Assert.AreEqual(1, run.Codes.Count(static c => c == "PS2325"));
    }

    // ---- Layers ----

    [TestMethod]
    public void ParagraphStyle_Properties_ApplyToTheRuns()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-weight=\"bold\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph("x", " text:style-name=\"P1\"");

        Assert.IsTrue(((Run)paragraph.Items[0]).Properties.Bold);
    }

    [TestMethod]
    public void NestedSpans_InheritFromTheEnclosingSpan()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\"/></style:style>"
            + "<style:style style:name=\"T2\" style:family=\"text\"><style:text-properties fo:font-style=\"italic\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\">a<text:span text:style-name=\"T2\">b</text:span></text:span>");

        RunProperties inner = ((Run)paragraph.Items[1]).Properties;
        Assert.IsTrue(inner.Bold);
        Assert.IsTrue(inner.Italic);
        Assert.IsNull(((Run)paragraph.Items[0]).Properties.Italic);
    }

    [TestMethod]
    public void SpanStyle_OverridesTheParagraphStyle()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-weight=\"bold\"/></style:style>"
            + "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"normal\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\">a</text:span>", " text:style-name=\"P1\"");

        Assert.IsFalse(((Run)paragraph.Items[0]).Properties.Bold);
    }

    [TestMethod]
    public void EmptyParagraph_GetsItsEndPropertiesFromTheParagraphStyle()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"P1\" style:family=\"paragraph\"><style:text-properties fo:font-style=\"italic\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph(string.Empty, " text:style-name=\"P1\"");

        Assert.IsTrue(paragraph.EndProperties.Italic);
    }

    [TestMethod]
    public void SameStyles_GiveTheSameProperties_TheSecondTimeFromTheCache()
    {
        using var run = new OdfTextMapperRun(
            automaticStyles: "<style:style style:name=\"T1\" style:family=\"text\"><style:text-properties fo:font-weight=\"bold\" fo:font-size=\"30pt\"/></style:style>");

        Paragraph paragraph = run.ReadParagraph("<text:span text:style-name=\"T1\">a</text:span> <text:span text:style-name=\"T1\">b</text:span>");

        RunProperties first = ((Run)paragraph.Items[0]).Properties;
        RunProperties second = ((Run)paragraph.Items[2]).Properties;
        Assert.AreEqual(first.Size, second.Size);
        Assert.AreEqual(first.Bold, second.Bold);
        Assert.AreEqual(Length.FromPoints(30), second.Size);
    }

    [TestMethod]
    public void FormatRun_WithoutArguments_Throws()
    {
        using var run = new OdfTextMapperRun();
        var refs = new OdfParagraphStyleRefs(null, null, null, OdfStyleSource.Content);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Mapper.FormatRun(null!, in refs, []));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Mapper.FormatRun(new Run(string.Empty).Properties, in refs, null!));
    }

    [TestMethod]
    public void Constructor_WithoutArguments_Throws()
    {
        using var run = new OdfTextMapperRun();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextPropertiesMapper(null!, run.Emitter, run.Resolver, run.Index.FontFaces));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextPropertiesMapper(run.Scope, null!, run.Resolver, run.Index.FontFaces));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextPropertiesMapper(run.Scope, run.Emitter, null!, run.Index.FontFaces));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfTextPropertiesMapper(run.Scope, run.Emitter, run.Resolver, null!));
    }
}
