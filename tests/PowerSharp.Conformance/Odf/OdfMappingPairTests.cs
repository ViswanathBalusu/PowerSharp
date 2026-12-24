// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.Odf;

/// <summary>
/// The mapping tables against documents that LibreOffice wrote (T23.25.04, spec 23 TR-ODP-006), one test per row: LibreOffice writes the identifier of the row, and PowerSharp
/// reads it as the row says. The documents are in tests/PowerSharp.Conformance/Odf/Pairs; <c>eng/interop/make-odf-pairs.py</c> makes them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ODP-006")]
[Requirement("SR-ODP-040")]
public sealed class OdfMappingPairTests
{
    private static readonly XNamespace s_draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private static readonly XNamespace s_presentation = "urn:oasis:names:tc:opendocument:xmlns:presentation:1.0";
    private static readonly XNamespace s_smil = "urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0";
    private static readonly XNamespace s_text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private static readonly XNamespace s_anim = "urn:oasis:names:tc:opendocument:xmlns:animation:1.0";
    private static readonly XNamespace s_style = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";

    private static readonly Lazy<Pair> s_presets = new(static () => new Pair("presets"));
    private static readonly Lazy<Pair> s_transitions = new(static () => new Pair("transitions"));
    private static readonly Lazy<Pair> s_legacy = new(static () => new Pair("legacy-transitions"));
    private static readonly Lazy<Pair> s_animations = new(static () => new Pair("animation-presets"));
    private static readonly Lazy<Pair> s_attributes = new(static () => new Pair("animated-attributes"));
    private static readonly Lazy<Pair> s_filters = new(static () => new Pair("transition-filters"));
    private static readonly Lazy<Pair> s_actions = new(static () => new Pair("actions"));
    private static readonly Lazy<Pair> s_underlines = new(static () => new Pair("underlines"));
    private static readonly Lazy<Pair> s_hatches = new(static () => new Pair("hatches"));
    private static readonly Lazy<Pair> s_numbers = new(static () => new Pair("number-formats"));
    private static readonly Lazy<Pair> s_markers = new(static () => new Pair("markers"));
    private static readonly Lazy<Pair> s_glue = new(static () => new Pair("glue-points"));
    private static readonly Lazy<Pair> s_layouts = new(static () => new Pair("auto-layouts"));

    // LibreOffice 26.8 has no such numbering and writes the format 1 in place of it.
    private static readonly AutoNumberScheme[] s_numbersWithoutAWitness =
    [
        AutoNumberScheme.CircleNumWdBlackPlain, AutoNumberScheme.CircleNumWdWhitePlain, AutoNumberScheme.ArabicDbPlain, AutoNumberScheme.ArabicDbPeriod,
        AutoNumberScheme.ThaiNumPeriod, AutoNumberScheme.ThaiNumParenR, AutoNumberScheme.ThaiNumParenBoth, AutoNumberScheme.HindiAlpha1Period,
    ];

    /// <summary>A document of LibreOffice, as XML and as PowerSharp loads it. It lives as long as the test process.</summary>
    private sealed class Pair
    {
        public Pair(string name)
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                directory = directory.Parent;
            }

            Assert.IsNotNull(directory, "The repository root was not found.");
            byte[] file = File.ReadAllBytes(Path.Combine(directory.FullName, "tests", "PowerSharp.Conformance", "Odf", "Pairs", name + ".fodp"));
            Xml = XElement.Load(new MemoryStream(file));
            Model = Presentation.Load(file, new LoadOptions { Format = DocumentFormat.Fodp });
            Slides = Model.Slides.ToDictionary(static slide => slide.Name ?? string.Empty, StringComparer.Ordinal);
        }

        public XElement Xml { get; }

        public Presentation Model { get; }

        public Dictionary<string, Slide> Slides { get; }

        public XElement Page(string name)
        {
            return Xml.Descendants(s_draw + "page").Single(page => (string?)page.Attribute(s_draw + "name") == name);
        }

        /// <summary>The properties of the page that hold its transition.</summary>
        public XElement TransitionOf(string page)
        {
            string style = (string)Page(page).Attribute(s_draw + "style-name")!;
            return Xml.Descendants(s_style + "style").Single(item => (string?)item.Attribute(s_style + "name") == style).Element(s_style + "drawing-page-properties")!;
        }
    }

    public static IEnumerable<string> Presets => OdfPresetTable.Rows.Select(static row => row.Name);

    public static IEnumerable<int> Transitions => Enumerable.Range(0, SlideTransitionTable.Rows.Count);

    public static IEnumerable<string> LegacyTransitions => SlideTransitionTable.LegacyRows.Select(static row => row.Style);

    public static IEnumerable<string> AnimationPresets => AnimationPresetTable.Rows.Select(static row => row.Name);

    public static IEnumerable<string> AnimatedAttributes => AnimatedAttributeTable.Rows.Select(static row => row.Name).Distinct();

    public static IEnumerable<int> TransitionFilters => Enumerable.Range(0, TransitionFilterTable.Rows.Count);

    public static IEnumerable<string> Actions => OdfActionMap.Names;

    public static IEnumerable<TextUnderline> Underlines => UnderlineMap.Values;

    public static IEnumerable<string> Hatches =>
        from hatch in (string[])["single-0", "single-450", "single-900", "single-1350", "double-0", "double-450", "triple-0"]
        from distance in (string[])["0.01", "0.05", "0.1"]
        select hatch + "-" + distance;

    public static IEnumerable<AutoNumberScheme> NumberFormats => NumberFormatMap.Schemes;

    // The rows of the AutoLayout table from the title slide to the empty one; the others are combinations that LibreOffice has no layout for.
    public static IEnumerable<int> AutoLayouts => Enumerable.Range(OdfAutoLayoutTable.Title, OdfAutoLayoutTable.Blank + 1);

    [TestMethod]
    [DynamicData(nameof(Presets))]
    public void Preset_IsReadAsTheTableSays(string name)
    {
        Assert.IsTrue(OdfPresetTable.TryGet(name, out OdfPresetRow row));
        XElement element = s_presets.Value.Xml.Descendants(s_draw + "custom-shape").Single(shape => (string?)shape.Attribute(s_draw + "name") == name);
        Assert.AreEqual(name, (string?)element.Element(s_draw + "enhanced-geometry")!.Attribute(s_draw + "type"), "LibreOffice does not write the name.");

        AutoShape shape = s_presets.Value.Model.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<AutoShape>().Single(item => item.Name == name);

        if (row.Warp is { } warp)
        {
            Assert.AreEqual(warp, shape.TextBody!.Properties.Warp?.Preset);
        }
        else if (row.IsExact)
        {
            Assert.AreEqual(row.Preset, Assert.IsInstanceOfType<PresetGeometry>(shape.Geometry).Preset);
        }
        else
        {
            // The preset draws another path than LibreOffice, so the path of the file is kept (FR-ODP-141).
            _ = Assert.IsInstanceOfType<CustomGeometry>(shape.Geometry);
        }
    }

    [TestMethod]
    [DynamicData(nameof(Transitions))]
    public void Transition_IsReadAsTheTableSays(int index)
    {
        SlideTransitionRow row = SlideTransitionTable.Rows[index];
        string page = "row " + index.ToString(CultureInfo.InvariantCulture);
        XElement element = s_transitions.Value.TransitionOf(page);
        Assert.AreEqual(
            (row.Type, row.Subtype, row.IsReverse == true),
            ((string?)element.Attribute(s_smil + "type"), (string?)element.Attribute(s_smil + "subtype"), (string?)element.Attribute(s_smil + "direction") == "reverse"),
            "LibreOffice does not write the transition of the row.");
        if (row.FadeColor is not null)
        {
            Assert.AreEqual(row.FadeColor, (string?)element.Attribute(s_smil + "fadeColor"));
        }

        SlideTransition transition = s_transitions.Value.Slides[page].Transition!;

        Assert.AreEqual((row.Kind, row.Options), (transition.Kind, transition.Options));
    }

    // LibreOffice turns the older names into SMIL transitions itself, so its choice is a witness for the row. It has none for the names without a counterpart.
    [TestMethod]
    [DynamicData(nameof(LegacyTransitions))]
    public void LegacyTransition_IsWhatLibreOfficeMakesOfIt(string style)
    {
        LegacyTransitionRow row = SlideTransitionTable.FindLegacy(style)!;
        XElement element = s_legacy.Value.TransitionOf(style);
        SlideTransition? transition = s_legacy.Value.Slides[style].Transition;

        if (element.Attribute(s_smil + "type") is null)
        {
            Assert.IsNull(transition);
            Assert.IsTrue(row.IsApproximated || row.Kind == TransitionKind.WheelReverse, "LibreOffice knows no transition for the name, and the table calls its own exact.");
            return;
        }

        Assert.AreEqual((row.Kind, row.Options), (transition!.Kind, transition.Options));
    }

    [TestMethod]
    [DynamicData(nameof(AnimationPresets))]
    public void AnimationPreset_IsReadAsTheTableSays(string name)
    {
        Assert.IsTrue(AnimationPresetTable.TryFind(name, out AnimationPresetRow row));
        string?[] written = [.. s_animations.Value.Page(name).Descendants().Select(static node => (string?)node.Attribute(s_presentation + "preset-id")).Where(static id => id is not null)];
        Assert.AreSequenceEqual([name], written, "LibreOffice does not write the identifier.");

        AnimationEffect effect = s_animations.Value.Slides[name].Timing!.MainSequence.Effects.Single();

        Assert.AreEqual((row.Class, row.PresetId), (effect.Preset.Class, effect.Preset.PresetId));
    }

    [TestMethod]
    [DynamicData(nameof(AnimatedAttributes))]
    public void AnimatedAttribute_IsReadAsTheTableSays(string name)
    {
        AnimatedAttributeRow row = AnimatedAttributeTable.Find(name)!;
        Assert.AreEqual(name, (string?)s_attributes.Value.Page(name).Descendants(s_anim + "set").Single().Attribute(s_smil + "attributeName"), "LibreOffice does not write the name.");

        BehaviorNode behavior = s_attributes.Value.Slides[name].Timing!.MainSequence.Effects.Single().Node.Children.OfType<BehaviorNode>().Single();

        Assert.AreSequenceEqual([row.Attribute], behavior.AttributeNames);
    }

    [TestMethod]
    [DynamicData(nameof(TransitionFilters))]
    public void TransitionFilter_IsReadAsTheTableSays(int index)
    {
        TransitionFilterRow row = TransitionFilterTable.Rows[index];
        string page = "row " + index.ToString(CultureInfo.InvariantCulture);
        XElement element = s_filters.Value.Page(page).Descendants(s_anim + "transitionFilter").Single();
        Assert.AreEqual(
            (row.Type, row.Subtype, row.IsReverse),
            ((string?)element.Attribute(s_smil + "type"), (string?)element.Attribute(s_smil + "subtype"), (string?)element.Attribute(s_smil + "direction") == "reverse"),
            "LibreOffice does not write the filter of the row.");

        FilterSpec? filter = s_filters.Value.Slides[page].Timing!.MainSequence.Effects.Single().Node.Children.OfType<AnimateEffectBehavior>().Single().Filter;

        Assert.AreEqual((row.Kind, row.Parameter, row.Spokes), (filter!.Kind, filter.Parameter, filter.Spokes));
    }

    // LibreOffice has no action for the last slide that was shown, and writes nothing for "none".
    [TestMethod]
    [DynamicData(nameof(Actions))]
    public void Action_IsReadAsTheTableSays(string name)
    {
        Assert.IsTrue(OdfActionMap.TryGet(name, out OdfActionKind kind, out Hyperlink? action));
        XElement? listener = s_actions.Value.Page(name).Descendants(s_presentation + "event-listener").SingleOrDefault();
        Shape shape = s_actions.Value.Slides[name].Shapes.Shapes.Single();
        if (name is "last-visited-page" or "none")
        {
            Assert.IsNull(listener, "LibreOffice writes the action now: the row has a witness.");
            Assert.IsNull(shape.ClickAction);
            return;
        }

        Assert.AreEqual(name, (string?)listener!.Attribute(s_presentation + "action"));
        switch (kind)
        {
            case OdfActionKind.Fixed:
                Assert.AreEqual(action!.ActionType, shape.ClickAction!.ActionType);
                break;
            case OdfActionKind.Show:
                Assert.AreEqual(HyperlinkActionType.Slide, shape.ClickAction!.ActionType);
                break;
            case OdfActionKind.Execute:
                Assert.AreEqual(HyperlinkActionType.Program, shape.ClickAction!.ActionType);
                break;
            case OdfActionKind.Verb:
                Assert.AreEqual(HyperlinkActionType.OleVerb, shape.ClickAction!.ActionType);
                break;
            default:
                // The sound of the row is not in the fixture, and the effects that hide an object stay as they are in the file.
                Assert.AreEqual(HyperlinkActionType.NoAction, shape.ClickAction?.ActionType ?? HyperlinkActionType.NoAction);
                break;
        }
    }

    [TestMethod]
    [DynamicData(nameof(Underlines))]
    public void Underline_IsReadAsTheTableSays(TextUnderline underline)
    {
        string page = underline.ToString();
        XElement span = s_underlines.Value.Page(page).Descendants(s_text + "span").Single();
        XElement properties = s_underlines.Value.Xml.Descendants(s_style + "style")
            .Single(item => (string?)item.Attribute(s_style + "name") == (string?)span.Attribute(s_text + "style-name")).Element(s_style + "text-properties")!;
        OdfUnderline odf = UnderlineMap.FromModel(underline);
        Assert.AreEqual(
            (UnderlineMap.StyleToken(odf.Style), odf.Type == OdfUnderlineType.Double, odf.Width == OdfUnderlineWidth.Bold, odf.WordsOnly),
            ((string?)properties.Attribute(s_style + "text-underline-style"), (string?)properties.Attribute(s_style + "text-underline-type") == "double",
                (string?)properties.Attribute(s_style + "text-underline-width") == "bold", (string?)properties.Attribute(s_style + "text-underline-mode") == "skip-white-space"),
            "LibreOffice does not write the underline of the row.");

        Run run = ((AutoShape)s_underlines.Value.Slides[page].Shapes.Shapes.Single()).TextBody!.Paragraphs[0].Items.OfType<Run>().Single();

        Assert.AreEqual(underline, run.GetEffective().Underline);
    }

    [TestMethod]
    [DynamicData(nameof(Hatches))]
    public void Hatch_IsReadAsTheTableSays(string name)
    {
        string[] parts = name.Split('-');
        XElement hatch = s_hatches.Value.Xml.Descendants(s_draw + "hatch").Single(item => (string?)item.Attribute(s_draw + "name") == name);
        Assert.AreEqual(
            (parts[0], parts[1], parts[2] + "cm"),
            ((string?)hatch.Attribute(s_draw + "style"), (string?)hatch.Attribute(s_draw + "rotation"), (string?)hatch.Attribute(s_draw + "distance")),
            "LibreOffice does not write the hatch of the row.");
        OdfHatchDensity density = parts[2] switch { "0.01" => OdfHatchDensity.Dense, "0.05" => OdfHatchDensity.Regular, _ => OdfHatchDensity.Sparse };
        var angle = Angle.FromDegrees(double.Parse(parts[1], CultureInfo.InvariantCulture) / 10);

        Fill fill = s_hatches.Value.Slides[name].Shapes.Shapes.Single().GetEffectiveFormat().Fill.Value;

        Assert.AreEqual(HatchPatternTable.Find(Enum.Parse<OdfHatchStyle>(parts[0], ignoreCase: true), angle, density), Assert.IsInstanceOfType<PatternFill>(fill).Pattern);
    }

    [TestMethod]
    [DynamicData(nameof(NumberFormats))]
    public void NumberFormat_IsReadAsTheTableSays(AutoNumberScheme scheme)
    {
        string page = scheme.ToString();
        string style = (string)s_numbers.Value.Page(page).Descendants(s_text + "list").Single().Attribute(s_text + "style-name")!;
        XElement level = s_numbers.Value.Xml.Descendants(s_text + "list-style").Single(item => (string?)item.Attribute(s_style + "name") == style)
            .Elements(s_text + "list-level-style-number").Single(static item => (string?)item.Attribute(s_text + "level") == "1");
        string? format = (string?)level.Attribute(s_style + "num-format");
        Assert.IsTrue(NumberFormatMap.TryToOdf(scheme, out OdfNumberFormat row, out bool exact));
        bool hasWitness = !s_numbersWithoutAWitness.Contains(scheme);
        Assert.AreEqual(
            (hasWitness ? row.Format : "1", row.Prefix, row.Suffix),
            (format, (string?)level.Attribute(s_style + "num-prefix") ?? string.Empty, (string?)level.Attribute(s_style + "num-suffix") ?? string.Empty),
            "LibreOffice does not write the number format of the row.");

        EffectiveBullet bullet = ((AutoShape)s_numbers.Value.Slides[page].Shapes.Shapes.Single()).TextBody!.Paragraphs[0].GetEffective().Bullet;

        AutoNumberScheme expected = exact && hasWitness ? scheme : NumberFormatMap.FromOdf(format, row.Prefix, row.Suffix).Scheme;
        Assert.AreEqual(expected, bullet.Scheme);
    }

    [TestMethod]
    [DataRow("triangle", LineEndType.Triangle)]
    [DataRow("concave", LineEndType.Stealth)]
    [DataRow("diamond", LineEndType.Diamond)]
    [DataRow("circle", LineEndType.Oval)]
    [DataRow("open", LineEndType.Arrow)]
    [DataRow("square", LineEndType.Diamond)]
    public void Marker_IsReadAsTheTableSays(string name, LineEndType type)
    {
        Assert.HasCount(1, s_markers.Value.Xml.Descendants(s_draw + "marker").Where(item => (string?)item.Attribute(s_draw + "name") == "m-" + name), "LibreOffice does not write the marker of the row.");

        EffectiveLine line = s_markers.Value.Slides[name].Shapes.Shapes.Single().GetEffectiveFormat().Line;

        Assert.AreEqual((type, type), (line.Head.Value.Type, line.Tail.Value.Type));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(1, 3)]
    [DataRow(2, 2)]
    [DataRow(3, 1)]
    public void GluePoint_IsReadAsTheTableSays(int gluePoint, int site)
    {
        string page = "point " + gluePoint.ToString(CultureInfo.InvariantCulture);
        XElement element = s_glue.Value.Page(page).Elements(s_draw + "connector").Single();
        Assert.AreEqual(gluePoint, (int)element.Attribute(s_draw + "start-glue-point")!, "LibreOffice does not write the glue point of the row.");

        Slide slide = s_glue.Value.Slides[page];
        Connector connector = slide.Shapes.Shapes.OfType<Connector>().Single();

        Assert.AreEqual(site, connector.Start!.Value.SiteIndex);
        Assert.AreEqual("a", slide.Shapes.Shapes.Single(shape => shape.Id == connector.Start.Value.ShapeId).Name);
        Assert.AreEqual((site + 2) % 4, connector.End!.Value.SiteIndex);
    }

    // LibreOffice does not know the object of an organization chart: it writes its layout of notes (21) for the slide, which is no witness for the row. It has one layout for two
    // objects with text beside or below them.
    [TestMethod]
    [DynamicData(nameof(AutoLayouts))]
    public void AutoLayout_IsReadAsTheTableSays(int layout)
    {
        string page = "layout " + layout.ToString(CultureInfo.InvariantCulture);
        string? name = (string?)s_layouts.Value.Page(page).Attribute(s_presentation + "presentation-page-layout-name");
        string? written = name?[(name.IndexOf('T', StringComparison.Ordinal) + 1)..];
        int? expected = layout switch
        {
            OdfAutoLayoutTable.TitleOrgChart => 21,
            OdfAutoLayoutTable.TwoObjectsAndText => OdfAutoLayoutTable.TwoObjectsOverText,
            OdfAutoLayoutTable.Blank => null,
            _ => layout,
        };
        Assert.AreEqual(expected?.ToString(CultureInfo.InvariantCulture), written, "LibreOffice does not write the layout of the row.");
        if (layout != OdfAutoLayoutTable.TitleOrgChart)
        {
            Assert.AreEqual(OdfAutoLayoutTable.Get(layout).Token, s_layouts.Value.Slides[page].Layout!.LayoutTypeToken);
        }
    }
}
