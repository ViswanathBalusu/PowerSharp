// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Tests of the writer of <c>a:rPr</c>, <c>a:defRPr</c> and <c>a:endParaRPr</c> (<see cref="RunPropertiesWriter"/>, T11.02.06, SR-TXT-092, SR-TXT-094, SR-TXT-099, SR-TXT-103). The
/// expected texts are written by hand from the attribute order of <c>CT_TextCharacterProperties</c> in ECMA-376 Part 1 section 21.1.2.3.9 (<c>kumimoji</c>, <c>lang</c>,
/// <c>altLang</c>, <c>sz</c>, <c>b</c>, <c>i</c>, <c>u</c>, <c>strike</c>, <c>kern</c>, <c>cap</c>, <c>spc</c>, <c>normalizeH</c>, <c>baseline</c>, <c>noProof</c>, <c>dirty</c>, <c>err</c>,
/// <c>smtClean</c>, <c>smtId</c>, <c>bmk</c>), its child order (SR-TXT-094) and the <c>xsd:byte</c> range of <c>charset</c> and <c>pitchFamily</c> (-128 to 127, so 134 is written as
/// -122); the round-trip tests read the fixtures of the reader tests with <see cref="RunPropertiesReader"/>, write them and read the result again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-TXT-092")]
[Requirement("SR-TXT-094")]
[Requirement("SR-TXT-099")]
[Requirement("SR-TXT-103")]
public sealed class RunPropertiesWriteTests
{
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";
    private const string ExtLst = "<a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst>";

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipCollection NewRelationships(Action<RelationshipCollection>? relationships = null)
    {
        var collection = new RelationshipCollection(PartName.Parse(TextPropertiesWriteHarness.PartName));
        relationships?.Invoke(collection);
        return collection;
    }

    // Runs the callback inside a part root that declares the given prefixes, with the emitter planned for the nodes, and returns the content of the root without namespace declarations.
    private static string Run(
        Action<PptxXmlWriter, PreservedXmlEmitter, OperationScope> write,
        IEnumerable<ModelNode> planned,
        Action<NamespaceOrder> register,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        RecordingDiagnosticsSink? sink = null)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextPropertiesWriteHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName, conformance))
        {
            foreach (ModelNode node in planned)
            {
                _ = emitter.Plan(node);
            }

            var namespaces = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
            register(namespaces);
            emitter.StartRoot(writer, "txBody", namespaces);
            write(writer, emitter, scope);
            writer.EndElement();
            writer.Complete();
        }

        return TextPropertiesWriteHarness.WithoutDeclarations(Between(Encoding.UTF8.GetString(stream.ToArray())));
    }

    private static string Write(
        RunProperties source,
        string element = "rPr",
        RelationshipCollection? relationships = null,
        OoxmlConformance conformance = OoxmlConformance.Transitional,
        bool withEmitter = true,
        bool omitWhenEmpty = false,
        RunPropertiesReadResult extensions = default)
    {
        var host = new RelationshipHyperlinkHost(relationships ?? NewRelationships());
        return Run(
            (writer, emitter, scope) =>
            {
                _ = RunPropertiesWriter.Write(writer, element, source, host, withEmitter ? emitter : null, extensions, omitWhenEmpty: omitWhenEmpty);
            },
            [source],
            namespaces => RunPropertiesWriter.RegisterNamespaces(namespaces, source),
            conformance);
    }

    private static string Between(string part)
    {
        int start = part.IndexOf("<a:txBody", StringComparison.Ordinal);
        Assert.IsTrue(start >= 0, "The part has no root: " + part);
        int close = part.IndexOf('>', start);
        if (part[close - 1] == '/')
        {
            return string.Empty;
        }

        start = close + 1;
        int end = part.LastIndexOf("</a:txBody>", StringComparison.Ordinal);
        Assert.IsTrue(end >= start, "The root of the part is empty: " + part);
        return part[start..end];
    }

    private static RunProperties Read(string rPr, RelationshipCollection relationships, out RunPropertiesReadResult extensions)
    {
        using TextReadHarness harness = new(rPr);
        var target = new RunProperties();
        extensions = RunPropertiesReader.Read(harness.Context, harness.Reader, target, new RelationshipHyperlinkHost(relationships), harness.Recorder);
        harness.Finish();
        return target;
    }

    // Reads a fixture, writes it and reads the written text; both reads must give the same model, and the written text is returned.
    private static string RoundTrip(string rPr, Action<RelationshipCollection>? relationships = null)
    {
        RelationshipCollection collection = NewRelationships(relationships);
        RunProperties first = Read(rPr, collection, out RunPropertiesReadResult firstExtensions);
        string element = rPr[1..rPr.IndexOfAny([' ', '>', '/'], 1)];
        element = element[(element.IndexOf(':', StringComparison.Ordinal) + 1)..];
        string written = Write(first, element, collection, extensions: firstExtensions);
        RunProperties second = Read(written, collection, out RunPropertiesReadResult secondExtensions);
        Assert.AreEqual(Dump(first, firstExtensions), Dump(second, secondExtensions), "Written: " + written);
        Assert.AreEqual(written, Write(second, element, collection, extensions: secondExtensions), "A second write differs.");
        return written;
    }

    private static string Dump(RunProperties p, RunPropertiesReadResult extensions)
    {
        string preserved = string.Join(
            ",",
            p.Preserved.Select(static x => TextReadHarness.Describe(x) + "=" + TextPropertiesWriteHarness.WithoutDeclarations(x.Text ?? string.Empty)));
        return string.Join(
            ";",
            "kumimoji=" + p.Kumimoji,
            "lang=" + p.Language,
            "altLang=" + p.AlternateLanguage,
            "sz=" + p.Size?.Emu,
            "b=" + p.Bold,
            "i=" + p.Italic,
            "u=" + p.Underline + "/" + p.UnderlineRawToken,
            "strike=" + p.Strike + "/" + p.StrikeRawToken,
            "kern=" + p.KerningMinSize?.Emu,
            "cap=" + p.Caps + "/" + p.CapsRawToken,
            "spc=" + p.Spacing?.Emu,
            "normalizeH=" + p.NormalizeHeight,
            "baseline=" + p.Baseline?.Units,
            "noProof=" + p.NoProof,
            "dirty=" + p.Dirty,
            "err=" + p.SpellingError,
            "smtClean=" + p.SmartTagClean,
            "smtId=" + p.SmartTagId,
            "bmk=" + p.Bookmark,
            "latin=" + p.Latin,
            "ea=" + p.EastAsian,
            "cs=" + p.ComplexScript,
            "sym=" + p.Symbol,
            "highlight=" + Describe(p.Highlight),
            "click=" + Describe(p.ClickHyperlink),
            "hover=" + Describe(p.HoverHyperlink),
            "rtl=" + p.RightToLeft,
            "clickExt=" + Normalize(extensions.ClickExtensions),
            "hoverExt=" + Normalize(extensions.HoverExtensions),
            "preserved=" + preserved);
    }

    // The raw XML of an extension may be serialised with its attributes in another order and its namespaces declared again.
    private static string Normalize(ImmutableArray<string> extensions)
    {
        return extensions.IsDefault ? string.Empty : string.Join("|", extensions.Select(static e => System.Text.RegularExpressions.Regex.Replace(TextPropertiesWriteHarness.WithoutDeclarations(e), "\\s*/>", "/>", System.Text.RegularExpressions.RegexOptions.CultureInvariant)));
    }

    private static string Describe(ColorSpec? color)
    {
        return color is null ? "-" : color.Kind + ":" + color.Srgb + ":" + color.Scheme + ":" + color.Transforms.Count;
    }

    private static string Describe(Hyperlink? link)
    {
        return link is null ? "-" : link.ActionType + ":" + link.Url + ":" + link.Tooltip + ":" + link.ColorSource + ":" + link.RawAction;
    }

    private static int Index(string text, string value)
    {
        int index = text.IndexOf(value, StringComparison.Ordinal);
        Assert.IsTrue(index >= 0, "Missing " + value + " in " + text);
        return index;
    }

    // ---- element and attributes ------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NothingDeclared_IsWrittenAsAnEmptyElement()
    {
        Assert.AreEqual("<a:rPr />", Write(new RunProperties()));
    }

    [TestMethod]
    [DataRow("rPr")]
    [DataRow("defRPr")]
    [DataRow("endParaRPr")]
    public void TheSameWriterServesTheThreeElementNames(string name)
    {
        var source = new RunProperties { Size = Length.FromCentipoints(1400), Bold = true, Latin = new TextFont("Aptos") };

        Assert.AreEqual("<a:" + name + " sz=\"1400\" b=\"1\"><a:latin typeface=\"Aptos\" /></a:" + name + ">", Write(source, name));
    }

    [TestMethod]
    public void All19Attributes_AreWrittenInTheOrderOfTheSchema()
    {
        var source = new RunProperties
        {
            Kumimoji = true,
            Language = "en-US",
            AlternateLanguage = "ja-JP",
            Size = Length.FromCentipoints(2400),
            Bold = true,
            Italic = false,
            Underline = TextUnderline.Double,
            Strike = TextStrike.Single,
            KerningMinSize = Length.FromCentipoints(1200),
            Caps = TextCaps.Small,
            Spacing = Length.FromCentipoints(-150),
            NormalizeHeight = true,
            Baseline = new Ratio(30_000),
            NoProof = true,
            Dirty = false,
            SpellingError = true,
            SmartTagClean = false,
            SmartTagId = 7,
            Bookmark = "_GoBack",
        };

        Assert.AreEqual(
            "<a:rPr kumimoji=\"1\" lang=\"en-US\" altLang=\"ja-JP\" sz=\"2400\" b=\"1\" i=\"0\" u=\"dbl\" strike=\"sngStrike\" kern=\"1200\" cap=\"small\" spc=\"-150\" "
            + "normalizeH=\"1\" baseline=\"30000\" noProof=\"1\" dirty=\"0\" err=\"1\" smtClean=\"0\" smtId=\"7\" bmk=\"_GoBack\" />",
            Write(source));
    }

    [TestMethod]
    public void DeclaredValuesThatHoldTheirDefault_AreStillWritten()
    {
        var source = new RunProperties
        {
            Kumimoji = false,
            Bold = false,
            Underline = TextUnderline.None,
            Strike = TextStrike.None,
            Caps = TextCaps.None,
            Spacing = Length.Zero,
            KerningMinSize = Length.Zero,
            Baseline = new Ratio(0),
            NoProof = false,
            NormalizeHeight = false,
        };

        Assert.AreEqual(
            "<a:rPr kumimoji=\"0\" b=\"0\" u=\"none\" strike=\"noStrike\" kern=\"0\" cap=\"none\" spc=\"0\" normalizeH=\"0\" baseline=\"0\" noProof=\"0\" />",
            Write(source));
    }

    [TestMethod]
    public void ProofingAttributes_AreWrittenOnlyWhenDeclared_AndNeverAsTheirSchemaDefaults()
    {
        // The schema defaults are dirty="1", err="0", smtClean="1" and smtId="0"; a RunProperties that declares none of them writes none (SR-TXT-092).
        var undeclared = new RunProperties { Size = Length.FromCentipoints(1000) };
        Assert.IsTrue(undeclared.EffectiveDirty);
        Assert.AreEqual("<a:rPr sz=\"1000\" />", Write(undeclared));

        // Declared, even with the value of the default, they are written.
        var declared = new RunProperties { Dirty = true, SpellingError = false, SmartTagClean = true, SmartTagId = 0 };
        Assert.AreEqual("<a:rPr dirty=\"1\" err=\"0\" smtClean=\"1\" smtId=\"0\" />", Write(declared));

        // Each one alone.
        Assert.AreEqual("<a:rPr dirty=\"0\" />", Write(new RunProperties { Dirty = false }));
        Assert.AreEqual("<a:rPr err=\"1\" />", Write(new RunProperties { SpellingError = true }));
        Assert.AreEqual("<a:rPr smtClean=\"0\" />", Write(new RunProperties { SmartTagClean = false }));
        Assert.AreEqual("<a:rPr smtId=\"4294967295\" />", Write(new RunProperties { SmartTagId = uint.MaxValue }));
    }

    [TestMethod]
    public void ProofingAttributes_OfAFileThatDeclaresNone_StayUndeclaredThroughARoundTrip()
    {
        Assert.AreEqual("<a:rPr lang=\"de-DE\" />", RoundTrip("<a:rPr lang=\"de-DE\" />"));
        Assert.AreEqual("<a:rPr lang=\"de-DE\" dirty=\"0\" err=\"1\" />", RoundTrip("<a:rPr lang=\"de-DE\" dirty=\"0\" err=\"1\" />"));
    }

    [TestMethod]
    [DataRow(TextUnderline.None, "none")]
    [DataRow(TextUnderline.Words, "words")]
    [DataRow(TextUnderline.Single, "sng")]
    [DataRow(TextUnderline.Double, "dbl")]
    [DataRow(TextUnderline.Heavy, "heavy")]
    [DataRow(TextUnderline.Dotted, "dotted")]
    [DataRow(TextUnderline.DottedHeavy, "dottedHeavy")]
    [DataRow(TextUnderline.Dash, "dash")]
    [DataRow(TextUnderline.DashHeavy, "dashHeavy")]
    [DataRow(TextUnderline.DashLong, "dashLong")]
    [DataRow(TextUnderline.DashLongHeavy, "dashLongHeavy")]
    [DataRow(TextUnderline.DotDash, "dotDash")]
    [DataRow(TextUnderline.DotDashHeavy, "dotDashHeavy")]
    [DataRow(TextUnderline.DotDotDash, "dotDotDash")]
    [DataRow(TextUnderline.DotDotDashHeavy, "dotDotDashHeavy")]
    [DataRow(TextUnderline.Wavy, "wavy")]
    [DataRow(TextUnderline.WavyHeavy, "wavyHeavy")]
    [DataRow(TextUnderline.WavyDouble, "wavyDbl")]
    public void Underline_IsWrittenAsTheSchemaToken(TextUnderline value, string token)
    {
        Assert.AreEqual("<a:rPr u=\"" + token + "\" />", Write(new RunProperties { Underline = value }));
    }

    [TestMethod]
    [DataRow(TextStrike.None, "noStrike")]
    [DataRow(TextStrike.Single, "sngStrike")]
    [DataRow(TextStrike.Double, "dblStrike")]
    public void Strike_IsWrittenAsTheSchemaToken(TextStrike value, string token)
    {
        Assert.AreEqual("<a:rPr strike=\"" + token + "\" />", Write(new RunProperties { Strike = value }));
    }

    [TestMethod]
    [DataRow(TextCaps.None, "none")]
    [DataRow(TextCaps.Small, "small")]
    [DataRow(TextCaps.All, "all")]
    public void Caps_IsWrittenAsTheSchemaToken(TextCaps value, string token)
    {
        Assert.AreEqual("<a:rPr cap=\"" + token + "\" />", Write(new RunProperties { Caps = value }));
    }

    [TestMethod]
    public void UnknownTokens_AreWrittenBackAsRead()
    {
        Assert.AreEqual("<a:rPr u=\"squiggle\" strike=\"tripleStrike\" cap=\"ALL\" />", RoundTrip("<a:rPr u=\"squiggle\" strike=\"tripleStrike\" cap=\"ALL\"/>"));
    }

    [TestMethod]
    public void LanguageTags_AreWrittenVerbatim()
    {
        Assert.AreEqual("<a:rPr lang=\"EN-us\" altLang=\"zh-Hans-CN\" />", RoundTrip("<a:rPr lang=\"EN-us\" altLang=\"zh-Hans-CN\"/>"));

        // What a file holds is kept even when it is not a language tag (FR-TXT-210).
        Assert.AreEqual("<a:rPr lang=\"en_US\" altLang=\"\" />", RoundTrip("<a:rPr lang=\"en_US\" altLang=\"\"/>"));
    }

    [TestMethod]
    public void Bookmark_IsWrittenAsHeld_AndACharacterXmlForbidsIsReplaced()
    {
        Assert.AreEqual("<a:rPr bmk=\"  Mark_x005F_1 \" />", RoundTrip("<a:rPr bmk=\"  Mark_x005F_1 \"/>"));
        Assert.AreEqual("<a:rPr bmk=\"a\uFFFDb\" />", Write(new RunProperties { Bookmark = "a\u0001b" }));
    }

    [TestMethod]
    [DataRow(100, "100")]
    [DataRow(1800, "1800")]
    [DataRow(400_000, "400000")]
    public void Size_IsWrittenAsHundredthsOfAPoint(int centipoints, string text)
    {
        Assert.AreEqual("<a:rPr sz=\"" + text + "\" />", Write(new RunProperties { Size = Length.FromCentipoints(centipoints) }));
    }

    [TestMethod]
    public void KernAndSpacing_AreWrittenAsHundredthsOfAPoint()
    {
        Assert.AreEqual(
            "<a:rPr kern=\"400000\" spc=\"-400000\" />",
            Write(new RunProperties { KerningMinSize = Length.FromCentipoints(400_000), Spacing = Length.FromCentipoints(-400_000) }));
        Assert.AreEqual("<a:rPr spc=\"200\" />", RoundTrip("<a:rPr spc=\"2pt\"/>"));
    }

    [TestMethod]
    public void ValuesTheReaderClamped_AreWrittenBackAsInTheFile_WhileUnedited()
    {
        // SR-TXT-162: the model holds the clamped values, and the lexical values of the file are written back while the properties are unedited (TextValueForms).
        Assert.AreEqual("<a:rPr sz=\"0\" kern=\"-1\" spc=\"999999\" smtId=\"4294967296\" />", RoundTrip("<a:rPr sz=\"0\" kern=\"-1\" spc=\"999999\" smtId=\"4294967296\"/>"));
    }

    [TestMethod]
    [DataRow("0", "0")]
    [DataRow("30000", "30000")]
    [DataRow("-25000", "-25000")]
    [DataRow("-25%", "-25000")]
    [DataRow("12.5%", "12500")]
    public void Baseline_IsWrittenAsThousandthsOfAPercent_InTransitional(string read, string written)
    {
        Assert.AreEqual("<a:rPr baseline=\"" + written + "\" />", RoundTrip("<a:rPr baseline=\"" + read + "\"/>"));
    }

    [TestMethod]
    public void Baseline_IsWrittenAsAPercentString_InStrict()
    {
        Assert.AreEqual("<a:rPr baseline=\"-25%\" />", Write(new RunProperties { Baseline = new Ratio(-25_000) }, conformance: OoxmlConformance.Strict));
        Assert.AreEqual("<a:rPr baseline=\"30%\" />", Write(new RunProperties { Baseline = new Ratio(30_000) }, conformance: OoxmlConformance.Strict));
    }

    [TestMethod]
    public void Baseline_BeyondTheSetterRange_IsWrittenAsTheFileHeldIt()
    {
        Assert.AreEqual("<a:rPr baseline=\"250000\" />", RoundTrip("<a:rPr baseline=\"250000\"/>"));
    }

    // ---- fonts and the xsd:byte conversion (SR-TXT-099) ------------------------------------------------------------------------------

    [TestMethod]
    public void FourFonts_AreWrittenInTheirOrder_WithTheDeclaredAttributes()
    {
        var source = new RunProperties
        {
            Symbol = new TextFont("Wingdings", charset: 2),
            ComplexScript = new TextFont("Arial"),
            EastAsian = new TextFont("MS Gothic", pitchFamily: 49, charset: 128),
            Latin = new TextFont("Calibri", "020F0502020204030204", 34, 0),
        };

        Assert.AreEqual(
            "<a:rPr><a:latin typeface=\"Calibri\" panose=\"020F0502020204030204\" pitchFamily=\"34\" charset=\"0\" /><a:ea typeface=\"MS Gothic\" pitchFamily=\"49\" charset=\"-128\" />"
            + "<a:cs typeface=\"Arial\" /><a:sym typeface=\"Wingdings\" charset=\"2\" /></a:rPr>",
            Write(source));
    }

    [TestMethod]
    [DataRow((byte)0, "0")]
    [DataRow((byte)1, "1")]
    [DataRow((byte)127, "127")]
    [DataRow((byte)128, "-128")]
    [DataRow((byte)134, "-122")]
    [DataRow((byte)204, "-52")]
    [DataRow((byte)255, "-1")]
    public void CharsetAndPitchFamily_AboveSbyteMax_AreWrittenAsNegativeBytes(byte value, string text)
    {
        var source = new RunProperties { Latin = new TextFont("x", pitchFamily: value, charset: value) };

        Assert.AreEqual("<a:rPr><a:latin typeface=\"x\" pitchFamily=\"" + text + "\" charset=\"" + text + "\" /></a:rPr>", Write(source));
    }

    [TestMethod]
    public void NegativeBytes_OfAFile_RoundTrip()
    {
        Assert.AreEqual(
            "<a:rPr><a:ea typeface=\"SimSun\" pitchFamily=\"-1\" charset=\"-122\" /></a:rPr>",
            RoundTrip("<a:rPr><a:ea typeface=\"SimSun\" charset=\"-122\" pitchFamily=\"255\"/></a:rPr>"));
    }

    [TestMethod]
    public void FontWithoutTypeface_IsWrittenWithAnEmptyTypeface()
    {
        Assert.AreEqual("<a:rPr><a:ea typeface=\"\" charset=\"-122\" /></a:rPr>", Write(new RunProperties { EastAsian = new TextFont(string.Empty, charset: 134) }));
    }

    [TestMethod]
    public void ThemeFontReferences_AreWrittenAsTheTypeface()
    {
        Assert.AreEqual(
            "<a:rPr><a:latin typeface=\"+mj-lt\" /><a:ea typeface=\"+mn-ea\" /></a:rPr>",
            RoundTrip("<a:rPr><a:latin typeface=\"+mj-lt\"/><a:ea typeface=\"+mn-ea\"/></a:rPr>"));
    }

    // ---- highlight and right to left -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Highlight_IsWrittenAsItsColourChoice()
    {
        Assert.AreEqual(
            "<a:rPr><a:highlight><a:srgbClr val=\"FFFF00\" /></a:highlight></a:rPr>",
            Write(new RunProperties { Highlight = ColorSpec.FromSrgb(new Rgb24(0xFF, 0xFF, 0x00)) }));
        Assert.AreEqual(
            "<a:rPr><a:highlight><a:schemeClr val=\"accent2\" /></a:highlight></a:rPr>",
            Write(new RunProperties { Highlight = ColorSpec.FromScheme(SchemeColor.Accent2) }));
    }

    [TestMethod]
    public void Highlight_WithTransforms_RoundTrips()
    {
        string written = RoundTrip("<a:rPr><a:highlight><a:srgbClr val=\"FFFF00\"><a:alpha val=\"50000\"/></a:srgbClr></a:highlight></a:rPr>");

        Assert.AreEqual("<a:rPr><a:highlight><a:srgbClr val=\"FFFF00\"><a:alpha val=\"50000\" /></a:srgbClr></a:highlight></a:rPr>", written);
    }

    [TestMethod]
    [DataRow(true, "1")]
    [DataRow(false, "0")]
    public void Rtl_IsWrittenWithItsVal(bool value, string text)
    {
        Assert.AreEqual("<a:rPr><a:rtl val=\"" + text + "\" /></a:rPr>", Write(new RunProperties { RightToLeft = value }));
    }

    [TestMethod]
    public void Rtl_WithoutVal_ReadsAsTrue_AndIsWrittenAsTrue()
    {
        Assert.AreEqual("<a:rPr><a:rtl val=\"1\" /></a:rPr>", RoundTrip("<a:rPr><a:rtl/></a:rPr>"));
    }

    // ---- hyperlinks -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Hyperlinks_AreWrittenThroughTheHyperlinkMapping_AfterTheFontsAndBeforeRtl()
    {
        RelationshipCollection relationships = NewRelationships();
        var source = new RunProperties
        {
            RightToLeft = false,
            HoverHyperlink = Hyperlink.ToUrl("https://example.org/hover"),
            ClickHyperlink = Hyperlink.ToUrl("https://example.org/click") with { Tooltip = "Go" },
            Symbol = new TextFont("S"),
        };

        string written = Write(source, relationships: relationships);

        Relationship click = relationships.GetByType(HyperlinkType).Single(static r => r.Target == "https://example.org/click");
        Relationship hover = relationships.GetByType(HyperlinkType).Single(static r => r.Target == "https://example.org/hover");
        Assert.AreEqual(TargetMode.External, click.TargetMode);
        Assert.AreEqual(
            "<a:rPr><a:sym typeface=\"S\" /><a:hlinkClick r:id=\"" + click.Id + "\" tooltip=\"Go\" /><a:hlinkMouseOver r:id=\"" + hover.Id + "\" /><a:rtl val=\"0\" /></a:rPr>",
            written);
    }

    [TestMethod]
    public void HyperlinkOfAFile_RoundTrips_WithItsExtensions()
    {
        string written = RoundTrip(
            "<a:rPr><a:hlinkClick r:id=\"rId1\" tooltip=\"Go\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst></a:hlinkClick>"
            + "<a:hlinkMouseOver r:id=\"rId1\"/></a:rPr>",
            relationships => _ = relationships.Add(HyperlinkType, "https://example.org/", TargetMode.External, "rId1"));

        Assert.Contains("<a:hlinkClick r:id=\"rId1\" tooltip=\"Go\"><a:extLst><a:ext uri=\"{11111111-2222-3333-4444-555555555555}\">", written);
        Assert.Contains("<a:hlinkMouseOver r:id=\"rId1\" />", written);
        Assert.IsLessThan(Index(written, "<a:hlinkMouseOver"), Index(written, "<a:hlinkClick"));
    }

    [TestMethod]
    public void HyperlinkWithAnActionAndNoRelationship_RoundTrips()
    {
        string written = RoundTrip("<a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\"/></a:rPr>");

        Assert.AreEqual("<a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" /></a:rPr>", written);
    }

    [TestMethod]
    public void HyperlinkThatDoesNothing_IsNotWritten_AndTheChildrenAroundItKeepTheirPlaces()
    {
        // The model holds Hyperlink.None for an empty link, which the mapping does not write (SR-DOM-084); the content after it stays in front of its neighbours.
        RelationshipCollection relationships = NewRelationships();
        RunProperties source = Read("<a:rPr><a:latin typeface=\"A\"/><a:hlinkClick r:id=\"\"/><x:after/><a:rtl val=\"0\"/></a:rPr>", relationships, out _);
        Assert.IsNotNull(source.ClickHyperlink);

        string written = Write(source, relationships: relationships);

        Assert.IsFalse(written.Contains("hlinkClick", StringComparison.Ordinal), written);
        Assert.IsLessThan(Index(written, "<x:after"), Index(written, "<a:latin"));
        Assert.IsLessThan(Index(written, "<a:rtl"), Index(written, "<x:after"));
    }

    // ---- order (SR-TXT-094), preserved content and extensions (SR-TXT-103, SR-TXT-163, SR-TXT-164) -----------------------------------

    [TestMethod]
    public void Children_AreWrittenInTheOrderOfSr094_WhateverTheOrderOfTheFile()
    {
        string written = RoundTrip(
            "<a:rPr><a:extLst><a:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"><x:data xmlns:x=\"urn:test:x\" v=\"1\"/></a:ext></a:extLst><a:rtl/><a:hlinkMouseOver r:id=\"rId1\"/>"
            + "<a:hlinkClick r:id=\"rId1\"/><a:sym typeface=\"S\"/><a:cs typeface=\"C\"/><a:ea typeface=\"E\"/><a:latin typeface=\"L\"/>"
            + "<a:highlight><a:srgbClr val=\"010203\"/></a:highlight></a:rPr>",
            static r => _ = r.Add(HyperlinkType, "https://example.org/", TargetMode.External, "rId1"));

        string[] names = ["<a:highlight", "<a:latin", "<a:ea ", "<a:cs ", "<a:sym", "<a:hlinkClick", "<a:hlinkMouseOver", "<a:rtl", "<a:extLst"];
        int last = -1;
        foreach (string name in names)
        {
            int at = Index(written, name);
            Assert.IsGreaterThan(last, at, name + " is out of order in " + written);
            last = at;
        }

        Assert.IsTrue(written.EndsWith("</a:extLst></a:rPr>", StringComparison.Ordinal), written);
    }

    [TestMethod]
    [DataRow("<a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></a:ln>", "a:ln")]
    [DataRow("<a:noFill/>", "a:noFill")]
    [DataRow("<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>", "a:solidFill")]
    [DataRow("<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs></a:gsLst></a:gradFill>", "a:gradFill")]
    [DataRow("<a:pattFill prst=\"pct5\"/>", "a:pattFill")]
    [DataRow("<a:grpFill/>", "a:grpFill")]
    [DataRow("<a:effectLst><a:glow rad=\"63500\"/></a:effectLst>", "a:effectLst")]
    [DataRow("<a:effectDag/>", "a:effectDag")]
    [DataRow("<a:uLnTx/>", "a:uLnTx")]
    [DataRow("<a:uLn w=\"9525\"/>", "a:uLn")]
    [DataRow("<a:uFillTx/>", "a:uFillTx")]
    [DataRow("<a:uFill><a:solidFill><a:srgbClr val=\"00B050\"/></a:solidFill></a:uFill>", "a:uFill")]
    public void LineFillEffectAndUnderlineChildren_AreWrittenBackFirst(string child, string name)
    {
        string written = RoundTrip("<a:rPr>" + child + "<a:latin typeface=\"A\"/></a:rPr>");

        Assert.IsTrue(written.StartsWith("<a:rPr><" + name, StringComparison.Ordinal), written);
        Assert.IsLessThan(Index(written, "<a:latin"), Index(written, "<" + name));
    }

    [TestMethod]
    public void MappedChildren_AreInSchemaOrder_AndPreservedOnesStayBehindTheChildInFrontOfThem()
    {
        string written = RoundTrip(
            "<a:rPr><a:ln/><a:solidFill/><a:effectLst/><a:highlight><a:srgbClr val=\"FFFF00\"/></a:highlight><a:uLnTx/><a:uFillTx/><a:latin typeface=\"A\"/><x:extra/><a:rtl/></a:rPr>");

        string[] names = ["<a:ln", "<a:solidFill", "<a:effectLst", "<a:highlight", "<a:uLnTx", "<a:uFillTx", "<a:latin", "<x:extra", "<a:rtl"];
        int last = -1;
        foreach (string name in names)
        {
            int at = Index(written, name);
            Assert.IsGreaterThan(last, at, name + " is out of order in " + written);
            last = at;
        }
    }

    [TestMethod]
    public void UnknownChildren_AreWrittenBack()
    {
        string written = RoundTrip("<a:rPr><x:first/><a:latin typeface=\"A\"/><a:unknownThing val=\"1\"/><x:third a=\"1\"/></a:rPr>");

        Assert.IsLessThan(Index(written, "<a:latin"), Index(written, "<x:first"));
        Assert.IsLessThan(Index(written, "<a:unknownThing"), Index(written, "<a:latin"));
        Assert.IsLessThan(Index(written, "<x:third"), Index(written, "<a:unknownThing"));
    }

    [TestMethod]
    public void PreservedContent_BehindARemovedChild_IsStillWritten()
    {
        RelationshipCollection relationships = NewRelationships();
        RunProperties source = Read("<a:rPr><a:latin typeface=\"A\"/><x:late/></a:rPr>", relationships, out _);
        source.Latin = null;

        Assert.AreEqual("<a:rPr><x:late /></a:rPr>", Write(source).Replace("<x:late/>", "<x:late />", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ExtensionList_IsWrittenLast_WithItsContentAsRead()
    {
        string written = RoundTrip("<a:rPr><a:latin typeface=\"A\"/><x:between/>" + ExtLst + "</a:rPr>");

        Assert.IsLessThan(Index(written, "<x:between"), Index(written, "<a:latin"));
        Assert.IsLessThan(Index(written, "<a:extLst"), Index(written, "<x:between"));
        Assert.IsTrue(written.EndsWith("</a:extLst></a:rPr>", StringComparison.Ordinal), written);
        Assert.Contains("uri=\"{AAAAAAAA-0000-0000-0000-000000000002}\"", written);
        Assert.Contains("v=\"1\"", written);
    }

    [TestMethod]
    public void UnknownAttributes_AreWrittenAfterTheKnownOnes()
    {
        string written = RoundTrip("<a:rPr bmk=\"m\" x:note=\"n\" extra=\"e\" sz=\"1200\" lang=\"en-US\"/>");

        Assert.IsTrue(written.StartsWith("<a:rPr lang=\"en-US\" sz=\"1200\" bmk=\"m\" ", StringComparison.Ordinal), written);
        Assert.Contains("note=\"n\"", written);
        Assert.Contains("extra=\"e\"", written);
    }

    [TestMethod]
    public void WithoutAnEmitter_PreservedContentIsDropped_AndTheKnownContentIsWritten()
    {
        RunProperties source = Read("<a:rPr foo=\"1\" b=\"1\"><x:extra/><a:ln/><a:latin typeface=\"A\"/>" + ExtLst + "</a:rPr>", NewRelationships(), out _);
        Assert.IsTrue(source.HasPreserved);

        Assert.AreEqual("<a:rPr b=\"1\"><a:ln /><a:latin typeface=\"A\" /></a:rPr>", Write(source, withEmitter: false));
    }

    // ---- round trips of the reader fixtures (T11.02.05) ------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("<a:rPr />")]
    [DataRow("<a:endParaRPr lang=\"en-US\" dirty=\"0\" />")]
    [DataRow("<a:rPr kumimoji=\"0\" lang=\"en-US\" altLang=\"de-DE\" sz=\"1800\" b=\"0\" i=\"0\" u=\"none\" strike=\"noStrike\" kern=\"0\" cap=\"none\" spc=\"0\" normalizeH=\"0\" baseline=\"0\" noProof=\"0\" dirty=\"0\" err=\"0\" smtClean=\"0\" smtId=\"0\" bmk=\"m\" />")]
    [DataRow("<a:defRPr sz=\"1400\" b=\"1\"><a:latin typeface=\"Aptos\" /></a:defRPr>")]
    [DataRow("<a:rPr><a:latin typeface=\"Calibri\" panose=\"020F0502020204030204\" pitchFamily=\"34\" charset=\"0\" /><a:ea typeface=\"MS Gothic\" pitchFamily=\"49\" charset=\"-128\" /><a:cs typeface=\"Arial\" /><a:sym typeface=\"Wingdings\" charset=\"2\" /></a:rPr>")]
    [DataRow("<a:rPr><a:ln w=\"12700\"><a:solidFill><a:srgbClr val=\"FF0000\" /></a:solidFill></a:ln><a:solidFill><a:schemeClr val=\"tx1\" /></a:solidFill><a:highlight><a:srgbClr val=\"FFFF00\" /></a:highlight><a:latin typeface=\"A\" /></a:rPr>")]
    public void CanonicalFixtures_WriteBackToTheSameText(string fixture)
    {
        Assert.AreEqual(fixture, RoundTrip(fixture));
    }

    [TestMethod]
    public void TheSameModel_WritesTheSameBytes()
    {
        RunProperties source = Read("<a:rPr b=\"1\" x:n=\"1\"><a:latin typeface=\"A\"/><x:late/>" + ExtLst + "</a:rPr>", NewRelationships(), out _);

        Assert.AreEqual(Write(source), Write(source));
    }

    // ---- the seam of the paragraph property writer (a:defRPr, SR-TXT-055) --------------------------------------------------------------

    private static string WriteParagraphProperties(ParagraphProperties source, RelationshipCollection? relationships = null, RunPropertiesReadResult extensions = default)
    {
        var host = new RelationshipHyperlinkHost(relationships ?? NewRelationships());
        return Run(
            (writer, emitter, scope) => ParagraphPropertiesWriter.Write(
                writer,
                scope,
                TextPropertiesWriteHarness.PartName,
                "lvl1pPr",
                source,
                emitter,
                RunPropertiesWriter.CreateElementWriter(host, extensions)),
            [source, source.DefaultRunProperties],
            namespaces => RunPropertiesWriter.RegisterNamespaces(namespaces, source.DefaultRunProperties));
    }

    [TestMethod]
    public void CreateElementWriter_WritesDefRPr_AfterTheTabs()
    {
        var source = new ParagraphProperties { Bullet = new Bullet.None() };
        source.SetTabStops([new TabStop(new Length(100), TabAlignment.Left)]);
        source.DefaultRunProperties.Size = Length.FromCentipoints(1_800);
        source.DefaultRunProperties.Italic = true;
        source.DefaultRunProperties.Latin = new TextFont("Aptos");

        Assert.AreEqual(
            "<a:lvl1pPr><a:buNone /><a:tabLst><a:tab pos=\"100\" algn=\"l\" /></a:tabLst><a:defRPr sz=\"1800\" i=\"1\"><a:latin typeface=\"Aptos\" /></a:defRPr></a:lvl1pPr>",
            WriteParagraphProperties(source));
    }

    [TestMethod]
    public void CreateElementWriter_LeavesOutAnEmptyDefRPr()
    {
        var source = new ParagraphProperties { Bullet = new Bullet.None() };

        Assert.AreEqual("<a:lvl1pPr><a:buNone /></a:lvl1pPr>", WriteParagraphProperties(source));
    }

    [TestMethod]
    public void CreateElementWriter_RoundTripsDefRPrOfAFile_WithPreservedContentInPlace()
    {
        RelationshipCollection relationships = NewRelationships(static r => _ = r.Add(HyperlinkType, "https://example.org/d", TargetMode.External, "rId1"));
        var host = new RelationshipHyperlinkHost(relationships);
        using TextReadHarness harness = new(
            "<a:lvl1pPr algn=\"ctr\"><a:buNone/><a:defRPr sz=\"2000\" i=\"1\" x:note=\"n\"><a:uLnTx/><a:hlinkClick r:id=\"rId1\"/><x:inner/></a:defRPr><x:extra/></a:lvl1pPr>");
        var first = new ParagraphProperties();
        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, first, harness.Recorder, RunPropertiesReader.CreateElementReader(host));
        harness.Finish();

        string written = WriteParagraphProperties(first, relationships);

        Assert.AreEqual(
            "<a:lvl1pPr algn=\"ctr\"><a:buNone /><a:defRPr sz=\"2000\" i=\"1\" x:note=\"n\"><a:uLnTx /><a:hlinkClick r:id=\"rId1\" /><x:inner /></a:defRPr><x:extra /></a:lvl1pPr>",
            written.Replace("<x:inner/>", "<x:inner />", StringComparison.Ordinal).Replace("<x:extra/>", "<x:extra />", StringComparison.Ordinal).Replace("<a:uLnTx/>", "<a:uLnTx />", StringComparison.Ordinal));
    }

    [TestMethod]
    public void CreateElementWriter_WritesAnElementThatOnlyHasPreservedContent()
    {
        RelationshipCollection relationships = NewRelationships();
        var host = new RelationshipHyperlinkHost(relationships);
        using TextReadHarness harness = new("<a:lvl1pPr><a:defRPr><x:only/></a:defRPr></a:lvl1pPr>");
        var first = new ParagraphProperties();
        ParagraphPropertiesReader.Read(harness.Context, harness.Reader, first, harness.Recorder, RunPropertiesReader.CreateElementReader(host));
        harness.Finish();

        string written = WriteParagraphProperties(first, relationships);

        Assert.AreEqual("<a:lvl1pPr><a:defRPr><x:only /></a:defRPr></a:lvl1pPr>", written.Replace("<x:only/>", "<x:only />", StringComparison.Ordinal));
    }

    // ---- omitWhenEmpty and arguments ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void OmitWhenEmpty_WritesNothingForEmptyProperties_AndTheElementOtherwise()
    {
        Assert.AreEqual(string.Empty, Write(new RunProperties(), omitWhenEmpty: true));
        Assert.AreEqual("<a:rPr b=\"0\" />", Write(new RunProperties { Bold = false }, omitWhenEmpty: true));
        Assert.AreEqual("<a:rPr />", Write(new RunProperties(), omitWhenEmpty: false));
    }

    [TestMethod]
    public void OmitWhenEmpty_ReturnsWhetherTheElementWasWritten()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        var host = new RelationshipHyperlinkHost(NewRelationships());
        using var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName);
        writer.StartRoot("txBody", new NamespaceOrder("a", TextPropertiesWriteHarness.A));

        Assert.IsFalse(RunPropertiesWriter.Write(writer, "defRPr", new RunProperties(), host, omitWhenEmpty: true));
        Assert.IsTrue(RunPropertiesWriter.Write(writer, "defRPr", new RunProperties { Bold = true }, host, omitWhenEmpty: true));
        Assert.IsTrue(RunPropertiesWriter.Write(writer, "rPr", new RunProperties(), host));
    }

    [TestMethod]
    public void Write_RejectsNullArguments()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        var host = new RelationshipHyperlinkHost(NewRelationships());
        using var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName);
        writer.StartRoot("txBody", new NamespaceOrder("a", TextPropertiesWriteHarness.A));
        var source = new RunProperties();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.Write(null!, "rPr", source, host));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.Write(writer, null!, source, host));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.Write(writer, "rPr", null!, host));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.Write(writer, "rPr", source, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.Write(writer, "rPr", source, host, prefix: null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.CreateElementWriter(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.RegisterNamespaces(null!, source));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => RunPropertiesWriter.RegisterNamespaces(new NamespaceOrder("a", TextPropertiesWriteHarness.A), null!));
    }

    [TestMethod]
    public void RegisterNamespaces_DeclaresWhatTheHyperlinksUse()
    {
        var plain = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
        RunPropertiesWriter.RegisterNamespaces(plain, new RunProperties { Bold = true });
        var linked = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
        RunPropertiesWriter.RegisterNamespaces(linked, new RunProperties { ClickHyperlink = Hyperlink.ToUrl("https://example.org/") });

        Assert.IsFalse(plain.Contains("r"));
        Assert.IsTrue(linked.Contains("r"));
    }

    [TestMethod]
    public void ImmutableArrayDefault_AsHyperlinkExtensions_IsAccepted()
    {
        var source = new RunProperties { ClickHyperlink = Hyperlink.NextSlide };

        Assert.IsTrue(default(RunPropertiesReadResult).ClickExtensions.IsDefault);
        Assert.AreEqual(
            "<a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" /></a:rPr>",
            Write(source, extensions: new RunPropertiesReadResult(ImmutableArray<string>.Empty, ImmutableArray<string>.Empty)));
        Assert.AreEqual(
            "<a:rPr><a:hlinkClick r:id=\"\" action=\"ppaction://hlinkshowjump?jump=nextslide\" /></a:rPr>",
            Write(source));
    }
}
