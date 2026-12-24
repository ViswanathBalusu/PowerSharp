// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OutlineStyleWriter"/> and <see cref="OdfThemeResolver"/> (T23.16.03, FR-ODP-372, FR-ODP-373, FR-ODP-440, spec 23 section 6.8):
/// the fourteen presentation styles of a master with the names of the outline-style convention, the parent chain of the outline levels, safe and unique
/// names, what a level writes against what the chain gives it, and the resolution of theme colors and fonts with one PS2340. The expected names are
/// the literals of the specification and of the ODF name encoding; lengths are computed by hand from the EMU values (360,000 EMU per centimeter); the
/// XML is parsed with the framework.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-372")]
[Requirement("FR-ODP-373")]
[Requirement("FR-ODP-440")]
public sealed class OutlineStyleWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private static readonly XNamespace s_fo = "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0";
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private static readonly string[] s_suffixes =
    [
        "title", "subtitle", "outline1", "outline2", "outline3", "outline4", "outline5", "outline6", "outline7", "outline8", "outline9",
        "notes", "background", "backgroundobjects",
    ];

    private static readonly string[] s_themeTypefaces = ["Calibri", "Calibri Light"];
    private static readonly string[] s_usedPrefixes = ["draw", "fo", "office", "style", "text"];
    private static readonly string[] s_propertyElementOrder = ["graphic-properties", "paragraph-properties", "text-properties"];

    private sealed class FakeTheme : IColorContext
    {
        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return slot switch
            {
                SchemeColor.Accent1 => ColorSpec.FromHex("4472C4"),
                SchemeColor.Accent2 => ColorSpec.FromHex("ED7D31"),
                _ => null,
            };
        }
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Theme = new OdfThemeResolver(new FakeTheme(), ThemeFont, Scope.Diagnostics);
            Writer = new OutlineStyleWriter(Theme, Scope);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfThemeResolver Theme { get; }

        public OutlineStyleWriter Writer { get; }

        public int Count(string code)
        {
            return Sink.Diagnostics.Count(d => d.Code.Value == code);
        }

        public XElement Xml()
        {
            var builder = new StringBuilder();
            using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
            {
                xml.WriteStartElement("office", "styles", OfficeNs);
                Writer.Write(xml);
                xml.WriteEndElement();
            }

            return XElement.Parse(builder.ToString());
        }

        public void Dispose()
        {
            Scope.Dispose();
        }

        private static string? ThemeFont(ThemeFontRef reference)
        {
            return reference switch
            {
                ThemeFontRef.MajorLatin => "Calibri Light",
                ThemeFontRef.MinorLatin => "Calibri",
                _ => null,
            };
        }
    }

    private static MasterTextStyleSource Source(string name, MasterTextStyles? styles = null, ColorSpec? background = null)
    {
        return new MasterTextStyleSource(name, styles ?? new MasterTextStyles(), Background: background);
    }

    private static XElement Style(XElement styles, string name)
    {
        return styles.Elements(s_style + "style").Single(e => (string?)e.Attribute(s_style + "name") == name);
    }

    private static string? Prop(XElement style, string group, XNamespace ns, string name)
    {
        return (string?)style.Element(s_style + group)?.Attribute(ns + name);
    }

    private static Length Pt(long centipoints)
    {
        return Length.FromCentipoints(centipoints);
    }

    // ---- Names, family and the parent chain (FR-ODP-372, FR-ODP-440) ----

    [TestMethod]
    public void Add_WritesTheFourteenStylesOfTheOutlineConvention()
    {
        using var run = new Run();

        OutlineStyleSet set = run.Writer.Add(Source("Office Theme"));

        Assert.AreEqual("Office_20_Theme", set.BaseName);
        string[] expected = [.. s_suffixes.Select(static s => "Office_20_Theme-" + s)];
        CollectionAssert.AreEqual(expected, set.Styles.Select(static s => s.Name).ToArray());
        Assert.AreEqual("Office_20_Theme-outline3", set.NameOf(OutlineStyleRole.Outline3));
        Assert.AreEqual("Office_20_Theme-backgroundobjects", set[OutlineStyleRole.BackgroundObjects].Name);
        XElement styles = run.Xml();
        CollectionAssert.AreEqual(expected, styles.Elements(s_style + "style").Select(static e => (string)e.Attribute(s_style + "name")!).ToArray());
        Assert.IsTrue(styles.Elements(s_style + "style").All(static e => (string?)e.Attribute(s_style + "family") == "presentation"));
    }

    [TestMethod]
    public void Add_KeepsTheUserVisibleNameInTheDisplayNameWhenTheNameDiffers()
    {
        using var run = new Run();

        OutlineStyleSet set = run.Writer.Add(Source("Office Theme"));
        OutlineStyleSet plain = run.Writer.Add(Source("Default"));

        Assert.AreEqual("Office Theme-title", set[OutlineStyleRole.Title].DisplayName);
        Assert.AreEqual("Office Theme-backgroundobjects", set[OutlineStyleRole.BackgroundObjects].DisplayName);
        Assert.IsNull(plain[OutlineStyleRole.Title].DisplayName);
        XElement styles = run.Xml();
        Assert.AreEqual("Office Theme-outline2", (string?)Style(styles, "Office_20_Theme-outline2").Attribute(s_style + "display-name"));
        Assert.IsNull(Style(styles, "Default-outline2").Attribute(s_style + "display-name"));
    }

    [TestMethod]
    public void Add_EachOutlineLevelIsParentedByThePreviousOne()
    {
        using var run = new Run();

        OutlineStyleSet set = run.Writer.Add(Source("Default"));

        Assert.IsNull(set[OutlineStyleRole.Outline1].ParentName);
        for (int level = 2; level <= 9; level++)
        {
            // The two styles before the outline levels are the title and the subtitle.
            Assert.AreEqual("Default-outline" + (level - 1), set.Styles[level + 1].ParentName, "outline" + level);
            Assert.AreEqual("Default-outline" + level, set.Styles[level + 1].Name);
        }

        foreach (OutlineStyleRole role in new[] { OutlineStyleRole.Title, OutlineStyleRole.Subtitle, OutlineStyleRole.Notes, OutlineStyleRole.Background, OutlineStyleRole.BackgroundObjects })
        {
            Assert.IsNull(set[role].ParentName, role.ToString());
        }

        XElement styles = run.Xml();
        Assert.IsNull(Style(styles, "Default-outline1").Attribute(s_style + "parent-style-name"));
        Assert.AreEqual("Default-outline8", (string?)Style(styles, "Default-outline9").Attribute(s_style + "parent-style-name"));
        Assert.IsNull(Style(styles, "Default-title").Attribute(s_style + "parent-style-name"));
    }

    [TestMethod]
    public void Add_NamesAreNcNamesAndUniqueAcrossMasters()
    {
        using var run = new Run();

        OutlineStyleSet first = run.Writer.Add(Source("Office Theme"));
        OutlineStyleSet second = run.Writer.Add(Source("Office Theme"));
        OutlineStyleSet third = run.Writer.Add(Source("Office_20_Theme"));
        OutlineStyleSet fourth = run.Writer.Add(Source("Office Theme 2"));
        OutlineStyleSet digit = run.Writer.Add(Source("1st <b> & \u00e9"));
        OutlineStyleSet empty = run.Writer.Add(Source(string.Empty));

        // A second master with the name of the first takes the suffix " 2" of its user-visible name; a literal "Office_20_Theme" keeps its underscore as
        // _5F_ so that it cannot be mistaken for the encoded space; a name that is already taken by a suffixed master counts on.
        Assert.AreEqual("Office_20_Theme", first.BaseName);
        Assert.AreEqual("Office_20_Theme_20_2", second.BaseName);
        Assert.AreEqual("Office_5F_20_Theme", third.BaseName);
        Assert.AreEqual("Office_20_Theme_20_2_20_2", fourth.BaseName);
        Assert.AreEqual("_31_st_20__3C_b_3E__20__26__20_\u00e9", digit.BaseName);
        Assert.AreEqual("Master", empty.BaseName);
        Assert.AreEqual("Office Theme 2-title", second[OutlineStyleRole.Title].DisplayName);
        var all = new HashSet<string>(StringComparer.Ordinal);
        foreach (OutlineStyleSet set in run.Writer.Sets)
        {
            foreach (OutlineStyle style in set.Styles)
            {
                Assert.IsTrue(all.Add(style.Name), style.Name);
                _ = XmlConvert.VerifyNCName(style.Name);
            }
        }

        Assert.AreEqual(6 * 14, all.Count);
    }

    // ---- What a level writes (FR-ODP-372, spec 23 section 6.8) ----

    [TestMethod]
    public void Write_PropertyElementsFollowTheOrderGraphicParagraphText()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties level = styles.Title.GetOrCreateLevel(0);
        level.Alignment = TextAlignment.Center;
        level.DefaultRunProperties.Size = Pt(4400);
        _ = run.Writer.Add(Source("Default", styles));

        XElement title = Style(run.Xml(), "Default-title");

        CollectionAssert.AreEqual(s_propertyElementOrder, title.Elements().Select(static e => e.Name.LocalName).ToArray());
        Assert.AreEqual("none", Prop(title, "graphic-properties", s_draw, "stroke"));
        Assert.AreEqual("none", Prop(title, "graphic-properties", s_draw, "fill"));
        Assert.AreEqual("center", Prop(title, "paragraph-properties", s_fo, "text-align"));
        Assert.AreEqual("44pt", Prop(title, "text-properties", s_fo, "font-size"));
    }

    [TestMethod]
    public void Write_TheLevelsOwnValueWinsOverTheDefaultLevelPropertyByProperty()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties defaults = styles.Body.GetOrCreateDefaultLevel();
        defaults.DefaultRunProperties.Size = Pt(1800);
        defaults.DefaultRunProperties.Italic = true;
        defaults.MarginLeft = new Length(360_000);
        ParagraphProperties own = styles.Body.GetOrCreateLevel(0);
        own.DefaultRunProperties.Size = Pt(3200);
        _ = run.Writer.Add(Source("Default", styles));

        XElement outline1 = Style(run.Xml(), "Default-outline1");

        Assert.AreEqual("32pt", Prop(outline1, "text-properties", s_fo, "font-size"));
        Assert.AreEqual("italic", Prop(outline1, "text-properties", s_fo, "font-style"));
        Assert.AreEqual("1cm", Prop(outline1, "paragraph-properties", s_fo, "margin-left"));
    }

    [TestMethod]
    public void Write_ALevelWritesWhatDiffersFromTheChainAndTakesBackWhatItDoesNotDeclare()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties one = styles.Body.GetOrCreateLevel(0);
        one.DefaultRunProperties.Size = Pt(2800);
        one.DefaultRunProperties.Bold = true;
        one.MarginLeft = new Length(285_750);
        ParagraphProperties two = styles.Body.GetOrCreateLevel(1);
        two.DefaultRunProperties.Size = Pt(2400);
        two.MarginLeft = new Length(685_800);
        _ = styles.Body.GetOrCreateLevel(2);
        _ = run.Writer.Add(Source("Default", styles));

        XElement all = run.Xml();
        XElement outline1 = Style(all, "Default-outline1");
        XElement outline2 = Style(all, "Default-outline2");
        XElement outline3 = Style(all, "Default-outline3");

        Assert.AreEqual("28pt", Prop(outline1, "text-properties", s_fo, "font-size"));
        Assert.AreEqual("bold", Prop(outline1, "text-properties", s_fo, "font-weight"));
        Assert.AreEqual("0.79375cm", Prop(outline1, "paragraph-properties", s_fo, "margin-left"));

        // Level 2 does not declare bold, and its chain does: the weight is written back as the schema default. The size is its own.
        Assert.AreEqual("24pt", Prop(outline2, "text-properties", s_fo, "font-size"));
        Assert.AreEqual("normal", Prop(outline2, "text-properties", s_fo, "font-weight"));
        Assert.AreEqual("1.905cm", Prop(outline2, "paragraph-properties", s_fo, "margin-left"));

        // Level 3 declares nothing: the margin goes back to the schema default, the weight is already normal, and nothing is said about the size.
        Assert.AreEqual("0cm", Prop(outline3, "paragraph-properties", s_fo, "margin-left"));
        Assert.IsNull(outline3.Element(s_style + "text-properties"));
        Assert.IsNull(outline3.Element(s_style + "graphic-properties"));
    }

    [TestMethod]
    public void Write_AValueThatEqualsTheChainIsNotRepeated()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        foreach (int level in new[] { 0, 1 })
        {
            ParagraphProperties properties = styles.Body.GetOrCreateLevel(level);
            properties.DefaultRunProperties.Size = Pt(2000);
            properties.DefaultRunProperties.Latin = new TextFont("Arial");
        }

        _ = run.Writer.Add(Source("Default", styles));

        XElement outline2 = Style(run.Xml(), "Default-outline2");

        Assert.IsNull(outline2.Element(s_style + "text-properties"));
    }

    [TestMethod]
    public void Write_SubtitleTakesTheTitleLayoutsListStyleOrTheFirstBodyLevel()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Body.GetOrCreateLevel(0).DefaultRunProperties.Size = Pt(3200);
        var layoutSubtitle = new ListStyle();
        layoutSubtitle.GetOrCreateLevel(0).DefaultRunProperties.Size = Pt(2400);
        _ = run.Writer.Add(new MasterTextStyleSource("With", styles, SubtitleStyle: layoutSubtitle));
        _ = run.Writer.Add(new MasterTextStyleSource("Without", styles));

        XElement all = run.Xml();

        Assert.AreEqual("24pt", Prop(Style(all, "With-subtitle"), "text-properties", s_fo, "font-size"));
        Assert.AreEqual("32pt", Prop(Style(all, "Without-subtitle"), "text-properties", s_fo, "font-size"));
    }

    [TestMethod]
    public void Write_NotesStyleComesFromTheNotesTextStyle()
    {
        using var run = new Run();
        var notes = new ListStyle();
        notes.GetOrCreateLevel(0).DefaultRunProperties.Size = Pt(1200);
        _ = run.Writer.Add(new MasterTextStyleSource("Default", new MasterTextStyles(), NotesStyle: notes));

        XElement notesStyle = Style(run.Xml(), "Default-notes");

        Assert.AreEqual("12pt", Prop(notesStyle, "text-properties", s_fo, "font-size"));
        Assert.AreEqual("none", Prop(notesStyle, "graphic-properties", s_draw, "fill"));
    }

    [TestMethod]
    public void Write_BackgroundStylesCarryNoStrokeAndTheResolvedBackgroundFill()
    {
        using var run = new Run();
        _ = run.Writer.Add(Source("Default"));
        _ = run.Writer.Add(Source("Colored", background: ColorSpec.FromScheme(SchemeColor.Accent1)));

        XElement all = run.Xml();

        XElement plain = Style(all, "Default-background");
        Assert.AreEqual("none", Prop(plain, "graphic-properties", s_draw, "stroke"));
        Assert.AreEqual("none", Prop(plain, "graphic-properties", s_draw, "fill"));
        Assert.IsNull(Prop(plain, "graphic-properties", s_draw, "fill-color"));
        XElement colored = Style(all, "Colored-background");
        Assert.AreEqual("solid", Prop(colored, "graphic-properties", s_draw, "fill"));
        Assert.AreEqual("#4472c4", Prop(colored, "graphic-properties", s_draw, "fill-color"));
        XElement objects = Style(all, "Colored-backgroundobjects");
        Assert.AreEqual("none", Prop(objects, "graphic-properties", s_draw, "stroke"));
        Assert.AreEqual("none", Prop(objects, "graphic-properties", s_draw, "fill"));
        Assert.AreEqual(1, objects.Elements().Count());
    }

    [TestMethod]
    public void Write_IsDeterministic()
    {
        string First()
        {
            using var run = new Run();
            var styles = new MasterTextStyles();
            styles.Title.GetOrCreateLevel(0).DefaultRunProperties.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
            styles.Body.GetOrCreateLevel(0).Bullet = new Bullet.Character("\u2022");
            styles.Body.GetOrCreateLevel(1).Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcPeriod, 2);
            _ = run.Writer.Add(Source("Office Theme", styles, ColorSpec.FromScheme(SchemeColor.Accent2)));
            return run.Xml().ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
        }

        Assert.AreEqual(First(), First());
    }

    // ---- Paragraph and text properties ----

    [TestMethod]
    public void Write_ParagraphPropertiesAreWrittenInCentimetersAndPercent()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties level = styles.Title.GetOrCreateLevel(0);
        level.MarginLeft = new Length(685_800);
        level.MarginRight = new Length(36_000);
        level.Indent = new Length(-342_900);
        level.LineSpacing = TextSpacing.FromPercent(Ratio.FromPercent(90));
        level.SpaceBefore = TextSpacing.FromPoints(Pt(1200));
        level.SpaceAfter = TextSpacing.FromPoints(Pt(600));
        level.DefaultTabSize = new Length(914_400);
        level.RightToLeft = true;
        level.HangingPunctuation = true;
        level.EastAsianLineBreak = false;
        _ = run.Writer.Add(Source("Default", styles));

        XElement title = Style(run.Xml(), "Default-title");

        Assert.AreEqual("1.905cm", Prop(title, "paragraph-properties", s_fo, "margin-left"));
        Assert.AreEqual("0.1cm", Prop(title, "paragraph-properties", s_fo, "margin-right"));
        Assert.AreEqual("-0.9525cm", Prop(title, "paragraph-properties", s_fo, "text-indent"));
        Assert.AreEqual("90%", Prop(title, "paragraph-properties", s_fo, "line-height"));
        Assert.AreEqual("0.423333cm", Prop(title, "paragraph-properties", s_fo, "margin-top"));
        Assert.AreEqual("0.211667cm", Prop(title, "paragraph-properties", s_fo, "margin-bottom"));
        Assert.AreEqual("2.54cm", Prop(title, "paragraph-properties", s_style, "tab-stop-distance"));
        Assert.AreEqual("rl-tb", Prop(title, "paragraph-properties", s_style, "writing-mode"));
        Assert.AreEqual("hanging", Prop(title, "paragraph-properties", s_style, "punctuation-wrap"));
        Assert.AreEqual("normal", Prop(title, "paragraph-properties", s_style, "line-break"));
    }

    [TestMethod]
    public void Write_LineSpacingInPointsIsALength()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).LineSpacing = TextSpacing.FromPoints(Pt(1200));
        _ = run.Writer.Add(Source("Default", styles));

        Assert.AreEqual("0.423333cm", Prop(Style(run.Xml(), "Default-title"), "paragraph-properties", s_fo, "line-height"));
    }

    [TestMethod]
    public void Write_ParagraphSpacingInPercentIsTakenOfTheTextSize()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties level = styles.Body.GetOrCreateLevel(0);
        level.DefaultRunProperties.Size = Pt(2800);
        level.SpaceBefore = TextSpacing.FromPercent(Ratio.FromPercent(20));
        _ = run.Writer.Add(Source("Default", styles));

        // 20 % of 28 pt is 5.6 pt = 71,120 EMU = 0.197556 cm.
        Assert.AreEqual("0.197556cm", Prop(Style(run.Xml(), "Default-outline1"), "paragraph-properties", s_fo, "margin-top"));
        Assert.AreEqual(0, run.Count("PS2346"));
    }

    [TestMethod]
    public void Write_ParagraphSpacingInPercentWithoutATextSizeIsLeftOutAndReported()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Body.GetOrCreateLevel(0).SpaceBefore = TextSpacing.FromPercent(Ratio.FromPercent(20));
        _ = run.Writer.Add(Source("Default", styles));

        XElement outline1 = Style(run.Xml(), "Default-outline1");

        Assert.IsNull(outline1.Element(s_style + "paragraph-properties"));
        Assert.AreEqual(1, run.Count("PS2346"));
    }

    [TestMethod]
    [DataRow(TextAlignment.Left, "left", null)]
    [DataRow(TextAlignment.Center, "center", null)]
    [DataRow(TextAlignment.Right, "right", null)]
    [DataRow(TextAlignment.Justify, "justify", null)]
    [DataRow(TextAlignment.Distributed, "justify", "justify")]
    public void Write_AlignmentMapsToTextAlign(TextAlignment alignment, string expected, string? expectedLast)
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).Alignment = alignment;
        _ = run.Writer.Add(Source("Default", styles));

        XElement title = Style(run.Xml(), "Default-title");

        Assert.AreEqual(expected, Prop(title, "paragraph-properties", s_fo, "text-align"));
        Assert.AreEqual(expectedLast, Prop(title, "paragraph-properties", s_fo, "text-align-last"));
        Assert.AreEqual(0, run.Count("PS2346"));
    }

    [TestMethod]
    public void Write_AlignmentWithoutAnExactFormIsApproximatedAndReported()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).Alignment = TextAlignment.JustifyLow;
        _ = run.Writer.Add(Source("Default", styles));

        Assert.AreEqual("justify", Prop(Style(run.Xml(), "Default-title"), "paragraph-properties", s_fo, "text-align"));
        Assert.AreEqual(1, run.Count("PS2346"));
    }

    [TestMethod]
    public void Write_TextPropertiesOfTheDefaultRunProperties()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        RunProperties text = styles.Title.GetOrCreateLevel(0).DefaultRunProperties;
        text.Size = Pt(1825);
        text.Bold = true;
        text.Italic = false;
        text.Strike = TextStrike.Double;
        text.Caps = TextCaps.Small;
        text.Spacing = Pt(300);
        text.Baseline = Ratio.FromPercent(30);
        text.Language = "zh-Hans-CN";
        text.EastAsian = new TextFont("SimSun");
        text.ComplexScript = new TextFont("Arial");
        _ = run.Writer.Add(Source("Default", styles));

        XElement title = Style(run.Xml(), "Default-title");

        Assert.AreEqual("18.25pt", Prop(title, "text-properties", s_fo, "font-size"));
        Assert.AreEqual("bold", Prop(title, "text-properties", s_fo, "font-weight"));
        Assert.AreEqual("normal", Prop(title, "text-properties", s_fo, "font-style"));
        Assert.AreEqual("solid", Prop(title, "text-properties", s_style, "text-line-through-style"));
        Assert.AreEqual("double", Prop(title, "text-properties", s_style, "text-line-through-type"));
        Assert.AreEqual("small-caps", Prop(title, "text-properties", s_fo, "font-variant"));
        Assert.AreEqual("none", Prop(title, "text-properties", s_fo, "text-transform"));
        Assert.AreEqual("0.105833cm", Prop(title, "text-properties", s_fo, "letter-spacing"));
        Assert.AreEqual("30% 58%", Prop(title, "text-properties", s_style, "text-position"));
        Assert.AreEqual("zh", Prop(title, "text-properties", s_fo, "language"));
        Assert.AreEqual("Hans", Prop(title, "text-properties", s_fo, "script"));
        Assert.AreEqual("CN", Prop(title, "text-properties", s_fo, "country"));
        Assert.AreEqual("SimSun", Prop(title, "text-properties", s_style, "font-name-asian"));
        Assert.AreEqual("Arial", Prop(title, "text-properties", s_style, "font-name-complex"));
        Assert.IsNull(Prop(title, "text-properties", s_style, "font-name"));
    }

    [TestMethod]
    [DataRow(TextUnderline.Single, "solid", "single", "auto", null)]
    [DataRow(TextUnderline.Double, "solid", "double", "auto", null)]
    [DataRow(TextUnderline.Heavy, "solid", "single", "bold", null)]
    [DataRow(TextUnderline.Dotted, "dotted", "single", "auto", null)]
    [DataRow(TextUnderline.DottedHeavy, "dotted", "single", "bold", null)]
    [DataRow(TextUnderline.Dash, "dash", "single", "auto", null)]
    [DataRow(TextUnderline.DashLong, "long-dash", "single", "auto", null)]
    [DataRow(TextUnderline.DashLongHeavy, "long-dash", "single", "bold", null)]
    [DataRow(TextUnderline.DotDash, "dot-dash", "single", "auto", null)]
    [DataRow(TextUnderline.DotDotDashHeavy, "dot-dot-dash", "single", "bold", null)]
    [DataRow(TextUnderline.Wavy, "wave", "single", "auto", null)]
    [DataRow(TextUnderline.WavyHeavy, "wave", "single", "bold", null)]
    [DataRow(TextUnderline.WavyDouble, "wave", "double", "auto", null)]
    [DataRow(TextUnderline.Words, "solid", "single", "auto", "skip-white-space")]
    public void Write_UnderlineFollowsTable57InReverse(TextUnderline underline, string style, string type, string width, string? mode)
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).DefaultRunProperties.Underline = underline;
        _ = run.Writer.Add(Source("Default", styles));

        XElement title = Style(run.Xml(), "Default-title");

        Assert.AreEqual(style, Prop(title, "text-properties", s_style, "text-underline-style"));
        Assert.AreEqual(type, Prop(title, "text-properties", s_style, "text-underline-type"));
        Assert.AreEqual(width, Prop(title, "text-properties", s_style, "text-underline-width"));
        Assert.AreEqual(mode, Prop(title, "text-properties", s_style, "text-underline-mode"));
    }

    // ---- Theme resolution (FR-ODP-373) ----

    [TestMethod]
    public void Write_ThemeColorsAndFontsAreResolvedAndReportedOnce()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        RunProperties title = styles.Title.GetOrCreateLevel(0).DefaultRunProperties;
        title.Latin = TextFont.FromTheme(ThemeFontRef.MajorLatin);
        title.Highlight = ColorSpec.FromScheme(SchemeColor.Accent2);
        ParagraphProperties body = styles.Body.GetOrCreateLevel(0);
        body.DefaultRunProperties.Latin = TextFont.FromTheme(ThemeFontRef.MinorLatin);
        body.Bullet = new Bullet.Character("\u2022");
        body.BulletColor = new BulletColor.Explicit(ColorSpec.FromScheme(SchemeColor.Accent1));
        _ = run.Writer.Add(Source("Default", styles, ColorSpec.FromScheme(SchemeColor.Accent1)));

        XElement all = run.Xml();

        XElement titleStyle = Style(all, "Default-title");
        Assert.AreEqual("Calibri Light", Prop(titleStyle, "text-properties", s_style, "font-name"));
        Assert.AreEqual("#ed7d31", Prop(titleStyle, "text-properties", s_fo, "background-color"));
        XElement outline1 = Style(all, "Default-outline1");
        Assert.AreEqual("Calibri", Prop(outline1, "text-properties", s_style, "font-name"));
        XElement bullet = outline1.Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-bullet")!;
        Assert.AreEqual("#4472c4", (string?)bullet.Element(s_style + "text-properties")!.Attribute(s_fo + "color"));
        Assert.AreEqual("#4472c4", Prop(Style(all, "Default-background"), "graphic-properties", s_draw, "fill-color"));
        Assert.AreEqual(1, run.Count("PS2340"));

        // Six theme values were taken: the title font and highlight, the body font twice (the subtitle falls back to the first body level), the bullet color
        // and the background fill.
        Assert.AreEqual(6, run.Theme.ThemeValueCount);
        CollectionAssert.AreEqual(s_themeTypefaces, run.Writer.Typefaces.ToArray());
    }

    [TestMethod]
    public void Write_ValuesThatDoNotDependOnTheThemeReportNothing()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        RunProperties title = styles.Title.GetOrCreateLevel(0).DefaultRunProperties;
        title.Latin = new TextFont("Arial");
        title.Highlight = ColorSpec.FromHex("FFFF00");
        _ = run.Writer.Add(Source("Default", styles, ColorSpec.FromHex("102030")));

        XElement all = run.Xml();

        Assert.AreEqual("#ffff00", Prop(Style(all, "Default-title"), "text-properties", s_fo, "background-color"));
        Assert.AreEqual("#102030", Prop(Style(all, "Default-background"), "graphic-properties", s_draw, "fill-color"));
        Assert.AreEqual(0, run.Count("PS2340"));
        Assert.AreEqual(0, run.Theme.ThemeValueCount);
    }

    [TestMethod]
    public void Write_ATypefaceThatTheThemeDoesNotHoldIsLeftToInheritAndReportsNothing()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).DefaultRunProperties.EastAsian = TextFont.FromTheme(ThemeFontRef.MajorEastAsian);
        _ = run.Writer.Add(Source("Default", styles));

        XElement title = Style(run.Xml(), "Default-title");

        Assert.IsNull(title.Element(s_style + "text-properties"));
        Assert.AreEqual(0, run.Count("PS2340"));
        Assert.AreEqual(0, run.Writer.Typefaces.Count);
    }

    [TestMethod]
    public void Resolver_ResolvesSchemeSlotsInTheContextAndGivesBlackForAMissingSlot()
    {
        using var run = new Run();

        Rgb24 plain = run.Theme.ResolveColor(ColorSpec.FromScheme(SchemeColor.Accent1));
        Rgb24 missing = run.Theme.ResolveColor(ColorSpec.FromScheme(SchemeColor.Accent5));

        Assert.AreEqual(new Rgb24(0x44, 0x72, 0xC4), plain);
        Assert.AreEqual(new Rgb24(0, 0, 0), missing);
        Assert.AreEqual(1, run.Count("PS2340"));
    }

    // ---- List levels of the outline styles (FR-ODP-380, FR-ODP-199) ----

    [TestMethod]
    public void Write_ABulletBecomesAListStyleWithItsLevelInTheOutlineStyle()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties level = styles.Body.GetOrCreateLevel(0);
        level.MarginLeft = new Length(285_750);
        level.Indent = new Length(-285_750);
        level.Bullet = new Bullet.Character("\u2022");
        level.BulletSize = new BulletSize.Percent(Ratio.FromPercent(80));
        level.BulletColor = new BulletColor.Explicit(ColorSpec.FromHex("C00000"));
        level.BulletFont = new BulletTypeface.Explicit(new TextFont("Arial"));
        _ = run.Writer.Add(Source("Default", styles));

        XElement list = Style(run.Xml(), "Default-outline1").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!;

        Assert.AreEqual("Default-outline1", (string?)list.Attribute(s_style + "name"));
        XElement bullet = list.Elements().Single();
        Assert.AreEqual(s_text + "list-level-style-bullet", bullet.Name);
        Assert.AreEqual("1", (string?)bullet.Attribute(s_text + "level"));
        Assert.AreEqual("\u2022", (string?)bullet.Attribute(s_text + "bullet-char"));
        Assert.AreEqual("80%", (string?)bullet.Attribute(s_text + "bullet-relative-size"));
        XElement properties = bullet.Element(s_style + "list-level-properties")!;

        // LibreOffice Impress reads the place of a label in this mode only, and adds the margins of the paragraph to it.
        Assert.IsNull(properties.Attribute(s_text + "list-level-position-and-space-mode"));
        Assert.AreEqual("0cm", (string?)properties.Attribute(s_text + "space-before"));
        Assert.AreEqual("0.79375cm", (string?)properties.Attribute(s_text + "min-label-width"));
        XElement paragraph = Style(run.Xml(), "Default-outline1").Element(s_style + "paragraph-properties")!;
        Assert.AreEqual("0cm", (string?)paragraph.Attribute(s_fo + "margin-left"));
        Assert.AreEqual("0cm", (string?)paragraph.Attribute(s_fo + "text-indent"));
        XElement text = bullet.Element(s_style + "text-properties")!;
        Assert.AreEqual("#c00000", (string?)text.Attribute(s_fo + "color"));
        Assert.AreEqual("Arial", (string?)text.Attribute(s_style + "font-name"));
        Assert.AreEqual(0, run.Count("PS2340"));
    }

    [TestMethod]
    public void Write_AFirstLineToTheRight_KeepsTheLabelAlignment()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        ParagraphProperties level = styles.Body.GetOrCreateLevel(0);
        level.MarginLeft = new Length(285_750);
        level.Indent = new Length(285_750);
        level.Bullet = new Bullet.Character("\u2022");
        _ = run.Writer.Add(Source("Default", styles));

        XElement bullet = Style(run.Xml(), "Default-outline1").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Elements().Single();

        Assert.AreEqual("100%", (string?)bullet.Attribute(s_text + "bullet-relative-size"));
        XElement properties = bullet.Element(s_style + "list-level-properties")!;
        Assert.AreEqual("label-alignment", (string?)properties.Attribute(s_text + "list-level-position-and-space-mode"));
        XElement alignment = properties.Element(s_style + "list-level-label-alignment")!;
        Assert.AreEqual("listtab", (string?)alignment.Attribute(s_text + "label-followed-by"));
        Assert.AreEqual("0.79375cm", (string?)alignment.Attribute(s_text + "list-tab-stop-position"));
        Assert.AreEqual("0.79375cm", (string?)alignment.Attribute(s_fo + "margin-left"));
        Assert.AreEqual("0.79375cm", (string?)alignment.Attribute(s_fo + "text-indent"));
    }

    [TestMethod]
    public void Write_ANumberBecomesANumberLevelWithPrefixSuffixAndStart()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Body.GetOrCreateLevel(1).Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicParenBoth, 3);
        styles.Body.GetOrCreateLevel(2).Bullet = new Bullet.AutoNumber(AutoNumberScheme.AlphaLcPeriod);
        styles.Body.GetOrCreateLevel(3).Bullet = new Bullet.AutoNumber(AutoNumberScheme.RomanUcParenR);
        styles.Body.GetOrCreateLevel(4).Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPlain);
        _ = run.Writer.Add(Source("Default", styles));

        XElement all = run.Xml();

        XElement two = Style(all, "Default-outline2").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-number")!;
        Assert.AreEqual("2", (string?)two.Attribute(s_text + "level"));
        Assert.AreEqual("1", (string?)two.Attribute(s_style + "num-format"));
        Assert.AreEqual("(", (string?)two.Attribute(s_style + "num-prefix"));
        Assert.AreEqual(")", (string?)two.Attribute(s_style + "num-suffix"));
        Assert.AreEqual("3", (string?)two.Attribute(s_text + "start-value"));
        XElement three = Style(all, "Default-outline3").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-number")!;
        Assert.AreEqual("a", (string?)three.Attribute(s_style + "num-format"));
        Assert.AreEqual(".", (string?)three.Attribute(s_style + "num-suffix"));
        Assert.IsNull(three.Attribute(s_style + "num-prefix"));
        Assert.IsNull(three.Attribute(s_text + "start-value"));
        XElement four = Style(all, "Default-outline4").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-number")!;
        Assert.AreEqual("I", (string?)four.Attribute(s_style + "num-format"));
        Assert.AreEqual(")", (string?)four.Attribute(s_style + "num-suffix"));
        XElement five = Style(all, "Default-outline5").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-number")!;
        Assert.AreEqual("1", (string?)five.Attribute(s_style + "num-format"));
        Assert.IsNull(five.Attribute(s_style + "num-suffix"));
        Assert.AreEqual(0, run.Count("PS2326"));
    }

    [TestMethod]
    public void Write_ANumberingSchemeWithoutAnOdfFormIsApproximatedAndReported()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Body.GetOrCreateLevel(0).Bullet = new Bullet.AutoNumber(AutoNumberScheme.Ea1ChsPeriod);
        _ = run.Writer.Add(Source("Default", styles));

        XElement number = Style(run.Xml(), "Default-outline1").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-number")!;

        Assert.AreEqual("1", (string?)number.Attribute(s_style + "num-format"));
        Assert.AreEqual(".", (string?)number.Attribute(s_style + "num-suffix"));
        Assert.AreEqual(1, run.Count("PS2326"));
    }

    [TestMethod]
    public void Write_ANoneBulletAndALongBulletText()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Body.GetOrCreateLevel(0).Bullet = new Bullet.None();
        styles.Body.GetOrCreateLevel(1).Bullet = new Bullet.Character("\U0001F600!");
        _ = run.Writer.Add(Source("Default", styles));

        XElement all = run.Xml();

        XElement none = Style(all, "Default-outline1").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Elements().Single();
        Assert.AreEqual(s_text + "list-level-style-number", none.Name, "the schema has no element for a level without a label");
        Assert.AreEqual(string.Empty, (string?)none.Attribute(s_style + "num-format"));
        Assert.AreEqual("1", (string?)none.Attribute(s_text + "level"));
        XElement bullet = Style(all, "Default-outline2").Element(s_style + "graphic-properties")!.Element(s_text + "list-style")!.Element(s_text + "list-level-style-bullet")!;
        Assert.AreEqual("\U0001F600", (string?)bullet.Attribute(s_text + "bullet-char"));
        Assert.AreEqual(1, run.Count("PS2326"));
    }

    [TestMethod]
    public void Write_OnlyOutlineStylesCarryAListStyle()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Title.GetOrCreateLevel(0).Bullet = new Bullet.Character("\u2022");
        styles.Body.GetOrCreateLevel(0).Bullet = new Bullet.Character("\u2022");
        _ = run.Writer.Add(Source("Default", styles));

        XElement all = run.Xml();

        Assert.IsNull(Style(all, "Default-title").Element(s_style + "graphic-properties")?.Element(s_text + "list-style"));
        Assert.IsNull(Style(all, "Default-subtitle").Element(s_style + "graphic-properties")?.Element(s_text + "list-style"));
        Assert.IsNotNull(Style(all, "Default-outline1").Element(s_style + "graphic-properties")!.Element(s_text + "list-style"));
        Assert.IsNull(Style(all, "Default-outline2").Element(s_style + "graphic-properties")?.Element(s_text + "list-style"));
    }

    // ---- The part ----

    [TestMethod]
    public void Write_InAStylesPartDeclaresTheNamespacesThatTheStylesUse()
    {
        using var run = new Run();
        var styles = new MasterTextStyles();
        styles.Body.GetOrCreateLevel(0).Bullet = new Bullet.Character("\u2022");
        _ = run.Writer.Add(Source("Default", styles));
        using var output = new MemoryStream();

        OdfXmlPartWriter.Write(
            output,
            OdfRootKind.Styles,
            OdfVersion.Odf13,
            xml =>
            {
                xml.WriteStartElement("office", "styles", OfficeNs);
                run.Writer.Write(xml);
                xml.WriteEndElement();
            },
            run.Scope);

        var document = XDocument.Parse(Encoding.UTF8.GetString(output.ToArray()));
        XElement root = document.Root!;
        string[] declared = [.. root.Attributes().Where(static a => a.IsNamespaceDeclaration).Select(static a => a.Name.LocalName).Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(s_usedPrefixes, declared);
        Assert.AreEqual(14, root.Element(XName.Get("styles", OfficeNs))!.Elements(s_style + "style").Count());
    }
}
