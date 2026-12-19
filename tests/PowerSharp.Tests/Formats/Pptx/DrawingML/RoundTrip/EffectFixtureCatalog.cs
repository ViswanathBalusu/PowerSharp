// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;

/// <summary>The kind of element a round-trip fixture of <see cref="EffectFixtureCatalog"/> is, which says which reader and writer of the library maps it.</summary>
internal enum EffectFixtureKind
{
    /// <summary><c>a:effectLst</c>, the list form of <c>EG_EffectProperties</c> (SR-FMT-060 to SR-FMT-069).</summary>
    EffectList,

    /// <summary><c>a:effectDag</c>, the graph form (FR-FMT-129, SR-FMT-070).</summary>
    EffectDag,

    /// <summary><c>a:blipFill</c> with image effects and, in its blip extensions, the Office image layer (SR-FMT-080 to SR-FMT-089, FR-FMT-054).</summary>
    BlipFill,
}

/// <summary>One round-trip fixture: generated XML text, never a PPTX file (FR-TST-040).</summary>
/// <param name="Id">A unique, stable identifier, <c>group/subject/variant</c>.</param>
/// <param name="Kind">The kind of the element in <paramref name="Xml"/>.</param>
/// <param name="Xml">One element of the kind, with the prefixes <c>a</c>, <c>r</c>, <c>a14</c>, <c>mc</c> and <c>x</c> of <see cref="EffectFixtureCatalog.NamespaceDeclarations"/>.</param>
internal sealed record EffectFixture(string Id, EffectFixtureKind Kind, string Xml);

/// <summary>
/// The fixtures of the effects round trip (T10.03.08, TR-FMT-001): every effect of <c>a:effectLst</c> with every attribute absent, at its schema default, away from it and at the
/// boundary of its type; every colour kind and every colour transform inside the colour-bearing effects; every one of the 30 elements of <c>EG_Effect</c> in <c>a:effectDag</c>, nested
/// and shared containers and references; the 17 image effects of <c>a:blip</c>; and the Office image layer (<c>a14:imgProps</c>) with each of its 27 effects. The text is generated
/// here, from the attribute definitions of ECMA-376 Part 1 section 20.1.8 and [MS-ODRAWXML] 2.3.3 (units of spec 10 section 3.2), never taken from the code under test, and
/// uses no type of the library, so that the Conformance project, which sees no internals (FR-TST-010), compiles this file in with the tests of the library project.
/// </summary>
internal static class EffectFixtureCatalog
{
    /// <summary>The DrawingML namespace.</summary>
    public const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";

    /// <summary>The PresentationML namespace.</summary>
    public const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";

    /// <summary>The relationships namespace.</summary>
    public const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    /// <summary>The namespace of the Office 2010 DrawingML extensions (<c>a14:imgProps</c>).</summary>
    public const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";

    /// <summary>The Markup Compatibility namespace.</summary>
    public const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    /// <summary>A namespace of no meaning to the library, used by <c>x:</c> content.</summary>
    public const string X = "urn:test:x";

    /// <summary>The relationship that leads to a PNG image part (<c>/ppt/media/image1.png</c>).</summary>
    public const string PngId = "rId11";

    /// <summary>The relationship that leads to an HD Photo part (<c>/ppt/media/hdphoto1.wdp</c>), the original image of the layers.</summary>
    public const string HdPhotoId = "rId13";

    /// <summary>The external relationship of a linked picture.</summary>
    public const string LinkId = "rId17";

    /// <summary>The target of <see cref="LinkId"/>.</summary>
    public const string LinkTarget = "https://example.com/linked.png";

    /// <summary>The part that <see cref="PngId"/> leads to.</summary>
    public const string PngPart = "/ppt/media/image1.png";

    /// <summary>The part that <see cref="HdPhotoId"/> leads to.</summary>
    public const string HdPhotoPart = "/ppt/media/hdphoto1.wdp";

    /// <summary>The extension URI of <c>a14:imgProps</c> ([MS-ODRAWXML] 2.3.1.9).</summary>
    public const string ImagePropertiesUri = "{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}";

    /// <summary>The namespace declarations of the root that every fixture is read under.</summary>
    public const string NamespaceDeclarations =
        "xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:a14=\"" + A14 + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\"";

    /// <summary>The six colour kinds of <c>EG_ColorChoice</c>, as one colour each.</summary>
    public static readonly (string Id, string Xml)[] ColorKinds =
    [
        ("srgb", "<a:srgbClr val=\"336699\"/>"),
        ("scrgb", "<a:scrgbClr r=\"20000\" g=\"40000\" b=\"60000\"/>"),
        ("hsl", "<a:hslClr hue=\"7200000\" sat=\"50000\" lum=\"25000\"/>"),
        ("sys", "<a:sysClr val=\"windowText\" lastClr=\"000000\"/>"),
        ("scheme", "<a:schemeClr val=\"accent2\"/>"),
        ("prst", "<a:prstClr val=\"cornflowerBlue\"/>"),
    ];

    /// <summary>The values of <c>ST_SchemeColorVal</c>.</summary>
    public static readonly string[] SchemeColors =
        ["bg1", "tx1", "bg2", "tx2", "accent1", "accent2", "accent3", "accent4", "accent5", "accent6", "hlink", "folHlink", "phClr", "dk1", "lt1", "dk2", "lt2"];

    /// <summary>The 28 colour transforms of <c>EG_ColorTransform</c> ([ECMA-376] 20.1.2.3), with a value away from the default of each.</summary>
    public static readonly (string Name, string Xml)[] ColorTransforms =
    [
        ("tint", "<a:tint val=\"40000\"/>"),
        ("shade", "<a:shade val=\"60000\"/>"),
        ("comp", "<a:comp/>"),
        ("inv", "<a:inv/>"),
        ("gray", "<a:gray/>"),
        ("alpha", "<a:alpha val=\"50000\"/>"),
        ("alphaOff", "<a:alphaOff val=\"-20000\"/>"),
        ("alphaMod", "<a:alphaMod val=\"120000\"/>"),
        ("hue", "<a:hue val=\"5400000\"/>"),
        ("hueOff", "<a:hueOff val=\"-1800000\"/>"),
        ("hueMod", "<a:hueMod val=\"150000\"/>"),
        ("sat", "<a:sat val=\"80000\"/>"),
        ("satOff", "<a:satOff val=\"-10000\"/>"),
        ("satMod", "<a:satMod val=\"200000\"/>"),
        ("lum", "<a:lum val=\"30000\"/>"),
        ("lumOff", "<a:lumOff val=\"15000\"/>"),
        ("lumMod", "<a:lumMod val=\"75000\"/>"),
        ("red", "<a:red val=\"10000\"/>"),
        ("redOff", "<a:redOff val=\"-5000\"/>"),
        ("redMod", "<a:redMod val=\"110000\"/>"),
        ("green", "<a:green val=\"20000\"/>"),
        ("greenOff", "<a:greenOff val=\"5000\"/>"),
        ("greenMod", "<a:greenMod val=\"90000\"/>"),
        ("blue", "<a:blue val=\"30000\"/>"),
        ("blueOff", "<a:blueOff val=\"1000\"/>"),
        ("blueMod", "<a:blueMod val=\"70000\"/>"),
        ("gamma", "<a:gamma/>"),
        ("invGamma", "<a:invGamma/>"),
    ];

    /// <summary>The nine values of <c>ST_RectAlignment</c>.</summary>
    public static readonly string[] Alignments = ["tl", "t", "tr", "l", "ctr", "r", "bl", "b", "br"];

    /// <summary>The five values of <c>ST_BlendMode</c>.</summary>
    public static readonly string[] BlendModes = ["over", "mult", "screen", "darken", "lighten"];

    /// <summary>The 20 values of <c>ST_PresetShadowVal</c>.</summary>
    public static readonly string[] PresetShadows =
    [
        "shdw1", "shdw2", "shdw3", "shdw4", "shdw5", "shdw6", "shdw7", "shdw8", "shdw9", "shdw10",
        "shdw11", "shdw12", "shdw13", "shdw14", "shdw15", "shdw16", "shdw17", "shdw18", "shdw19", "shdw20",
    ];

    /// <summary>The fills of <c>EG_FillProperties</c>, as one fill each, for the overlay and the fill effect.</summary>
    public static readonly (string Id, string Xml)[] Fills =
    [
        ("none", "<a:noFill/>"),
        ("solid", "<a:solidFill><a:srgbClr val=\"FF8800\"/></a:solidFill>"),
        ("gradient-linear", "<a:gradFill rotWithShape=\"1\"><a:gsLst><a:gs pos=\"0\"><a:srgbClr val=\"FF0000\"/></a:gs><a:gs pos=\"100000\"><a:srgbClr val=\"0000FF\"/></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>"),
        ("gradient-path", "<a:gradFill><a:gsLst><a:gs pos=\"0\"><a:schemeClr val=\"accent1\"/></a:gs><a:gs pos=\"50000\"><a:schemeClr val=\"accent2\"/></a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"accent3\"/></a:gs></a:gsLst><a:path path=\"circle\"><a:fillToRect l=\"50000\" t=\"50000\" r=\"50000\" b=\"50000\"/></a:path></a:gradFill>"),
        ("pattern", "<a:pattFill prst=\"dkUpDiag\"><a:fgClr><a:srgbClr val=\"000000\"/></a:fgClr><a:bgClr><a:srgbClr val=\"FFFFFF\"/></a:bgClr></a:pattFill>"),
        ("picture", "<a:blipFill><a:blip r:embed=\"" + PngId + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>"),
        ("group", "<a:grpFill/>"),
    ];

    private static readonly Lazy<IReadOnlyList<EffectFixture>> s_all = new(Build);

    /// <summary>Gets every fixture, in a fixed order.</summary>
    public static IReadOnlyList<EffectFixture> All => s_all.Value;

    /// <summary>Gets the fixtures of one kind.</summary>
    /// <param name="kind">The kind.</param>
    /// <returns>The fixtures, in a fixed order.</returns>
    public static IEnumerable<EffectFixture> OfKind(EffectFixtureKind kind)
    {
        return All.Where(f => f.Kind == kind);
    }

    /// <summary>Gets the effects of <c>a:effectLst</c> and <c>EG_Effect</c> that carry a colour child.</summary>
    public static readonly string[] ColoredEffects = ["glow", "innerShdw", "outerShdw", "prstShdw"];

    /// <summary>Gets the 30 local names of the elements of <c>EG_Effect</c>, in alphabetical order.</summary>
    public static readonly string[] DagElementNames =
    [
        "alphaBiLevel", "alphaCeiling", "alphaFloor", "alphaInv", "alphaMod", "alphaModFix", "alphaOutset", "alphaRepl", "biLevel", "blend", "blur", "clrChange", "clrRepl",
        "cont", "duotone", "effect", "fill", "fillOverlay", "glow", "grayscl", "hsl", "innerShdw", "lum", "outerShdw", "prstShdw", "reflection", "relOff", "softEdge", "tint", "xfrm",
    ];

    /// <summary>Gets the local names of the 17 image effects of <c>a:blip</c>, in schema order.</summary>
    public static readonly string[] BlipEffectNames =
    [
        "alphaBiLevel", "alphaCeiling", "alphaFloor", "alphaInv", "alphaMod", "alphaModFix", "alphaRepl", "biLevel", "blur", "clrChange", "clrRepl", "duotone", "fillOverlay",
        "grayscl", "hsl", "lum", "tint",
    ];

    /// <summary>
    /// The 27 effects of an <c>a14:imgEffect</c> as Office writes them ([MS-ODRAWXML] 2.3.3): the local name, then the XML with every attribute away from its default, then the XML
    /// without any optional attribute.
    /// </summary>
    public static readonly (string Name, string Full, string Bare)[] ImageLayerEffects =
    [
        ("artisticBlur", "<a14:artisticBlur radius=\"37\"/>", "<a14:artisticBlur/>"),
        ("artisticCement", "<a14:artisticCement trans=\"12000\" crackSpacing=\"55\"/>", "<a14:artisticCement/>"),
        ("artisticChalkSketch", "<a14:artisticChalkSketch trans=\"22000\" pressure=\"2\"/>", "<a14:artisticChalkSketch/>"),
        ("artisticCrisscrossEtching", "<a14:artisticCrisscrossEtching trans=\"32000\" pressure=\"41\"/>", "<a14:artisticCrisscrossEtching/>"),
        ("artisticCutout", "<a14:artisticCutout trans=\"42000\" numberOfShades=\"5\"/>", "<a14:artisticCutout/>"),
        ("artisticFilmGrain", "<a14:artisticFilmGrain trans=\"52000\" grainSize=\"61\"/>", "<a14:artisticFilmGrain/>"),
        ("artisticGlass", "<a14:artisticGlass trans=\"62000\" scaling=\"71\"/>", "<a14:artisticGlass/>"),
        ("artisticGlowDiffused", "<a14:artisticGlowDiffused trans=\"72000\" intensity=\"6\"/>", "<a14:artisticGlowDiffused/>"),
        ("artisticGlowEdges", "<a14:artisticGlowEdges trans=\"82000\" smoothness=\"8\"/>", "<a14:artisticGlowEdges/>"),
        ("artisticLightScreen", "<a14:artisticLightScreen trans=\"92000\" gridSize=\"3\"/>", "<a14:artisticLightScreen/>"),
        ("artisticLineDrawing", "<a14:artisticLineDrawing trans=\"2000\" pencilSize=\"29\"/>", "<a14:artisticLineDrawing/>"),
        ("artisticMarker", "<a14:artisticMarker trans=\"3000\" size=\"15\"/>", "<a14:artisticMarker/>"),
        ("artisticMosiaicBubbles", "<a14:artisticMosiaicBubbles trans=\"4000\" pressure=\"77\"/>", "<a14:artisticMosiaicBubbles/>"),
        ("artisticPaintStrokes", "<a14:artisticPaintStrokes trans=\"5000\" intensity=\"2\"/>", "<a14:artisticPaintStrokes/>"),
        ("artisticPaintBrush", "<a14:artisticPaintBrush trans=\"6000\" brushSize=\"7\"/>", "<a14:artisticPaintBrush/>"),
        ("artisticPastelsSmooth", "<a14:artisticPastelsSmooth trans=\"7000\" scaling=\"18\"/>", "<a14:artisticPastelsSmooth/>"),
        ("artisticPencilGrayscale", "<a14:artisticPencilGrayscale trans=\"8000\" pencilSize=\"51\"/>", "<a14:artisticPencilGrayscale/>"),
        ("artisticPencilSketch", "<a14:artisticPencilSketch trans=\"9000\" pressure=\"11\"/>", "<a14:artisticPencilSketch/>"),
        ("artisticPhotocopy", "<a14:artisticPhotocopy trans=\"10000\" detail=\"9\"/>", "<a14:artisticPhotocopy/>"),
        ("artisticPlasticWrap", "<a14:artisticPlasticWrap trans=\"11000\" smoothness=\"4\"/>", "<a14:artisticPlasticWrap/>"),
        ("artisticTexturizer", "<a14:artisticTexturizer trans=\"13000\" scaling=\"21\"/>", "<a14:artisticTexturizer/>"),
        ("artisticWatercolorSponge", "<a14:artisticWatercolorSponge trans=\"14000\" brushSize=\"6\"/>", "<a14:artisticWatercolorSponge/>"),
        ("brightnessContrast", "<a14:brightnessContrast bright=\"-35000\" contrast=\"45000\"/>", "<a14:brightnessContrast/>"),
        ("saturation", "<a14:saturation sat=\"175000\"/>", "<a14:saturation/>"),
        ("colorTemperature", "<a14:colorTemperature colorTemp=\"6500\"/>", "<a14:colorTemperature/>"),
        ("sharpenSoften", "<a14:sharpenSoften amount=\"60000\"/>", "<a14:sharpenSoften/>"),
        (
            "backgroundRemoval",
            "<a14:backgroundRemoval t=\"1000\" b=\"99000\" l=\"2000\" r=\"98000\"><a14:foregroundMark x1=\"100\" y1=\"200\" x2=\"300\" y2=\"400\"/>"
            + "<a14:foregroundMark x1=\"500\" y1=\"600\" x2=\"700\" y2=\"800\"/><a14:backgroundMark x1=\"9000\" y1=\"8000\" x2=\"7000\" y2=\"6000\"/></a14:backgroundRemoval>",
            "<a14:backgroundRemoval t=\"0\" b=\"100000\" l=\"0\" r=\"100000\"/>"),
    ];

    private static List<EffectFixture> Build()
    {
        var all = new List<EffectFixture>();
        AddEffectLists(all);
        AddEffectDags(all);
        AddBlipFills(all);
        AddImageLayers(all);
        return all;
    }

    // ---- helpers ------------------------------------------------------------------------------------------------------------------------

    private static string Num(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // An element with attributes (as written text, without the leading space) and children.
    private static string El(string name, string attributes = "", string children = "")
    {
        string open = attributes.Length == 0 ? name : name + " " + attributes;
        return children.Length == 0 ? "<" + open + "/>" : "<" + open + ">" + children + "</" + name + ">";
    }

    private static string Lst(string children)
    {
        return El("a:effectLst", string.Empty, children);
    }

    private static string Dag(string children, string attributes = "")
    {
        return El("a:effectDag", attributes, children);
    }

    private static string Cont(string children, string attributes = "")
    {
        return El("a:cont", attributes, children);
    }

    private static string Srgb => ColorKinds[0].Xml;

    private static string WithTransform(string colorElement, string transforms)
    {
        // <a:srgbClr val=".."/> becomes <a:srgbClr val="..">TRANSFORMS</a:srgbClr>.
        int end = colorElement.LastIndexOf("/>", StringComparison.Ordinal);
        int nameEnd = colorElement.IndexOf(' ', StringComparison.Ordinal);
        string name = colorElement.Substring(1, nameEnd - 1);
        return colorElement.Substring(0, end) + ">" + transforms + "</" + name + ">";
    }

    private static void Add(List<EffectFixture> all, string id, EffectFixtureKind kind, string xml)
    {
        all.Add(new EffectFixture(id, kind, xml));
    }

    // ---- effect lists -------------------------------------------------------------------------------------------------------------------

    private static void AddEffectLists(List<EffectFixture> all)
    {
        void L(string id, string children)
        {
            Add(all, "list/" + id, EffectFixtureKind.EffectList, Lst(children));
        }

        Add(all, "list/empty", EffectFixtureKind.EffectList, "<a:effectLst/>");
        Add(all, "list/empty-open-close", EffectFixtureKind.EffectList, "<a:effectLst></a:effectLst>");

        // a:blur: rad (0), grow (true).
        L("blur/bare", El("a:blur"));
        L("blur/declared-defaults", El("a:blur", "rad=\"0\" grow=\"1\""));
        L("blur/rad-only", El("a:blur", "rad=\"25400\""));
        L("blur/grow-false", El("a:blur", "grow=\"0\""));
        L("blur/non-default", El("a:blur", "rad=\"25400\" grow=\"0\""));
        L("blur/grow-literal-true", El("a:blur", "rad=\"3\" grow=\"true\""));
        L("blur/grow-literal-false", El("a:blur", "rad=\"3\" grow=\"false\""));
        L("blur/max", El("a:blur", "rad=\"27273042316900\""));
        L("blur/one", El("a:blur", "rad=\"1\""));

        // a:glow: rad (0) and a colour.
        L("glow/declared-default-radius", El("a:glow", "rad=\"0\"", Srgb));
        L("glow/bare", El("a:glow", string.Empty, Srgb));
        L("glow/non-default", El("a:glow", "rad=\"63500\"", Srgb));
        L("glow/max", El("a:glow", "rad=\"27273042316900\"", Srgb));
        L("glow/no-color", El("a:glow", "rad=\"12700\""));
        L("glow/no-color-no-attributes", El("a:glow"));

        // a:innerShdw: blurRad (0), dist (0), dir (0).
        L("innerShdw/bare", El("a:innerShdw", string.Empty, Srgb));
        L("innerShdw/declared-defaults", El("a:innerShdw", "blurRad=\"0\" dist=\"0\" dir=\"0\"", Srgb));
        L("innerShdw/non-default", El("a:innerShdw", "blurRad=\"12700\" dist=\"25400\" dir=\"5400000\"", Srgb));
        L("innerShdw/blurRad-only", El("a:innerShdw", "blurRad=\"50800\"", Srgb));
        L("innerShdw/dist-only", El("a:innerShdw", "dist=\"50800\"", Srgb));
        L("innerShdw/dir-only", El("a:innerShdw", "dir=\"2700000\"", Srgb));
        L("innerShdw/max", El("a:innerShdw", "blurRad=\"27273042316900\" dist=\"27273042316900\" dir=\"21599999\"", Srgb));
        L("innerShdw/no-color", El("a:innerShdw", "blurRad=\"1\" dist=\"2\" dir=\"3\""));

        // a:outerShdw: blurRad (0), dist (0), dir (0), sx (100000), sy (100000), kx (0), ky (0), algn (b), rotWithShape (true).
        L("outerShdw/bare", El("a:outerShdw", string.Empty, Srgb));
        L("outerShdw/declared-defaults", El("a:outerShdw", "blurRad=\"0\" dist=\"0\" dir=\"0\" sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\" algn=\"b\" rotWithShape=\"1\"", Srgb));
        L("outerShdw/non-default", El("a:outerShdw", "blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" sx=\"90000\" sy=\"-23000\" kx=\"-1200000\" ky=\"600000\" algn=\"tl\" rotWithShape=\"0\"", Srgb));
        L("outerShdw/rotWithShape-false", El("a:outerShdw", "rotWithShape=\"0\"", Srgb));
        L("outerShdw/rotWithShape-literal-false", El("a:outerShdw", "rotWithShape=\"false\"", Srgb));
        L("outerShdw/sx-sy-negative", El("a:outerShdw", "sx=\"-100000\" sy=\"-100000\"", Srgb));
        L("outerShdw/sx-sy-large", El("a:outerShdw", "sx=\"5000000\" sy=\"5000000\"", Srgb));
        L("outerShdw/sx-sy-zero", El("a:outerShdw", "sx=\"0\" sy=\"0\"", Srgb));
        L("outerShdw/kx-ky-min", El("a:outerShdw", "kx=\"-5399999\" ky=\"-5399999\"", Srgb));
        L("outerShdw/kx-ky-max", El("a:outerShdw", "kx=\"5399999\" ky=\"5399999\"", Srgb));
        L("outerShdw/max", El("a:outerShdw", "blurRad=\"27273042316900\" dist=\"27273042316900\" dir=\"21599999\"", Srgb));
        L("outerShdw/no-color", El("a:outerShdw", "blurRad=\"6350\" dist=\"12700\" dir=\"5400000\""));
        foreach (string alignment in Alignments)
        {
            L("outerShdw/algn-" + alignment, El("a:outerShdw", "dist=\"12700\" algn=\"" + alignment + "\"", Srgb));
        }

        // a:prstShdw: prst (required), dist (0), dir (0), and a colour.
        foreach (string preset in PresetShadows)
        {
            L("prstShdw/" + preset, El("a:prstShdw", "prst=\"" + preset + "\"", Srgb));
        }

        L("prstShdw/declared-defaults", El("a:prstShdw", "prst=\"shdw5\" dist=\"0\" dir=\"0\"", Srgb));
        L("prstShdw/non-default", El("a:prstShdw", "prst=\"shdw17\" dist=\"76200\" dir=\"13500000\"", Srgb));
        L("prstShdw/max", El("a:prstShdw", "prst=\"shdw20\" dist=\"27273042316900\" dir=\"21599999\"", Srgb));
        L("prstShdw/no-color", El("a:prstShdw", "prst=\"shdw2\" dist=\"5\" dir=\"6\""));

        // a:reflection: blurRad (0), stA (100000), stPos (0), endA (0), endPos (100000), dist (0), dir (0), fadeDir (5400000), sx (100000), sy (100000), kx (0), ky (0), algn (b), rotWithShape (true).
        L("reflection/bare", El("a:reflection"));
        L(
            "reflection/declared-defaults",
            El(
                "a:reflection",
                "blurRad=\"0\" stA=\"100000\" stPos=\"0\" endA=\"0\" endPos=\"100000\" dist=\"0\" dir=\"0\" fadeDir=\"5400000\" sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\" algn=\"b\" rotWithShape=\"1\""));
        L(
            "reflection/non-default",
            El(
                "a:reflection",
                "blurRad=\"6350\" stA=\"52000\" stPos=\"1000\" endA=\"300\" endPos=\"35000\" dist=\"5000\" dir=\"5400000\" fadeDir=\"5500000\" sx=\"80000\" sy=\"-100000\" kx=\"100\" ky=\"-200\" algn=\"bl\" rotWithShape=\"0\""));
        L("reflection/opacity-min", El("a:reflection", "stA=\"0\" endA=\"0\" stPos=\"0\" endPos=\"0\""));
        L("reflection/opacity-max", El("a:reflection", "stA=\"100000\" endA=\"100000\" stPos=\"100000\" endPos=\"100000\""));
        L("reflection/fadeDir-min", El("a:reflection", "fadeDir=\"0\""));
        L("reflection/fadeDir-max", El("a:reflection", "fadeDir=\"21599999\""));
        L("reflection/dist-dir-max", El("a:reflection", "blurRad=\"27273042316900\" dist=\"27273042316900\" dir=\"21599999\""));
        L("reflection/scale-negative", El("a:reflection", "sx=\"-100000\" sy=\"-100000\""));
        L("reflection/skew-extremes", El("a:reflection", "kx=\"-5399999\" ky=\"5399999\""));
        L("reflection/rotWithShape-false", El("a:reflection", "rotWithShape=\"0\""));
        foreach (string alignment in Alignments)
        {
            L("reflection/algn-" + alignment, El("a:reflection", "algn=\"" + alignment + "\""));
        }

        // a:softEdge: rad (required).
        L("softEdge/zero", El("a:softEdge", "rad=\"0\""));
        L("softEdge/non-default", El("a:softEdge", "rad=\"127000\""));
        L("softEdge/max", El("a:softEdge", "rad=\"27273042316900\""));

        // a:fillOverlay: blend (required) and one fill.
        foreach (string blend in BlendModes)
        {
            L("fillOverlay/blend-" + blend, El("a:fillOverlay", "blend=\"" + blend + "\"", Fills[1].Xml));
        }

        foreach ((string id, string fill) in Fills)
        {
            L("fillOverlay/fill-" + id, El("a:fillOverlay", "blend=\"mult\"", fill));
        }

        // Every colour kind inside each colour-bearing effect.
        foreach (string effect in ColoredEffects)
        {
            foreach ((string kind, string color) in ColorKinds)
            {
                L("color/" + effect + "/" + kind, ColoredEffect(effect, color));
            }
        }

        foreach (string scheme in SchemeColors)
        {
            L("color/scheme-" + scheme, El("a:glow", "rad=\"5\"", "<a:schemeClr val=\"" + scheme + "\"/>"));
        }

        // Every transform inside an effect, on the sRGB colour of a glow; and a transform on every colour kind.
        foreach ((string name, string transform) in ColorTransforms)
        {
            L("transform/" + name, El("a:glow", "rad=\"7\"", WithTransform(Srgb, transform)));
        }

        foreach ((string kind, string color) in ColorKinds)
        {
            L("transform/kind-" + kind, El("a:outerShdw", "dist=\"1\"", WithTransform(color, ColorTransforms[0].Xml + ColorTransforms[5].Xml + ColorTransforms[16].Xml)));
        }

        string allTransforms = string.Concat(ColorTransforms.Select(static t => t.Xml));
        L("transform/all-in-sequence", El("a:innerShdw", "dist=\"2\"", WithTransform("<a:schemeClr val=\"accent1\"/>", allTransforms)));
        L("transform/all-reversed", El("a:prstShdw", "prst=\"shdw3\"", WithTransform("<a:schemeClr val=\"accent1\"/>", string.Concat(ColorTransforms.Reverse().Select(static t => t.Xml)))));
        L("transform/repeated", El("a:glow", "rad=\"9\"", WithTransform(Srgb, "<a:lumMod val=\"50000\"/><a:lumOff val=\"10000\"/><a:lumMod val=\"50000\"/><a:lumOff val=\"10000\"/>")));
        L("transform/alpha-boundaries", El("a:glow", "rad=\"9\"", WithTransform(Srgb, "<a:alpha val=\"0\"/>")));
        L("transform/alpha-full", El("a:glow", "rad=\"9\"", WithTransform(Srgb, "<a:alpha val=\"100000\"/>")));

        // The whole list: every effect, in schema order, at defaults declared, bare, and away from the defaults.
        L(
            "all/non-default",
            El("a:blur", "rad=\"25400\" grow=\"0\"")
            + El("a:fillOverlay", "blend=\"mult\"", Fills[1].Xml)
            + El("a:glow", "rad=\"63500\"", ColorKinds[1].Xml)
            + El("a:innerShdw", "blurRad=\"12700\" dist=\"25400\" dir=\"5400000\"", ColorKinds[2].Xml)
            + El("a:outerShdw", "blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" sx=\"90000\" sy=\"-23000\" kx=\"-1200000\" ky=\"600000\" algn=\"tl\" rotWithShape=\"0\"", ColorKinds[3].Xml)
            + El("a:prstShdw", "prst=\"shdw17\" dist=\"76200\" dir=\"13500000\"", ColorKinds[4].Xml)
            + El("a:reflection", "blurRad=\"6350\" stA=\"52000\" stPos=\"1000\" endA=\"300\" endPos=\"35000\" dist=\"5000\" dir=\"5400000\" fadeDir=\"5500000\" sx=\"80000\" sy=\"-100000\" kx=\"100\" ky=\"-200\" algn=\"bl\" rotWithShape=\"0\"")
            + El("a:softEdge", "rad=\"127000\""));
        L(
            "all/bare",
            El("a:blur")
            + El("a:fillOverlay", "blend=\"over\"", Fills[0].Xml)
            + El("a:glow", string.Empty, Srgb)
            + El("a:innerShdw", string.Empty, Srgb)
            + El("a:outerShdw", string.Empty, Srgb)
            + El("a:prstShdw", "prst=\"shdw1\"", Srgb)
            + El("a:reflection")
            + El("a:softEdge", "rad=\"0\""));
        L(
            "all/declared-defaults",
            El("a:blur", "rad=\"0\" grow=\"1\"")
            + El("a:glow", "rad=\"0\"", Srgb)
            + El("a:innerShdw", "blurRad=\"0\" dist=\"0\" dir=\"0\"", Srgb)
            + El("a:outerShdw", "blurRad=\"0\" dist=\"0\" dir=\"0\" sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\" algn=\"b\" rotWithShape=\"1\"", Srgb)
            + El("a:prstShdw", "prst=\"shdw1\" dist=\"0\" dir=\"0\"", Srgb)
            + El("a:reflection", "blurRad=\"0\" stA=\"100000\" stPos=\"0\" endA=\"0\" endPos=\"100000\" dist=\"0\" dir=\"0\" fadeDir=\"5400000\" sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\" algn=\"b\" rotWithShape=\"1\"")
            + El("a:softEdge", "rad=\"0\""));
        L("subset/blur-softEdge", El("a:blur", "rad=\"1\"") + El("a:softEdge", "rad=\"2\""));
        L("subset/glow-outerShdw-reflection", El("a:glow", "rad=\"3\"", Srgb) + El("a:outerShdw", "dist=\"4\"", Srgb) + El("a:reflection", "dist=\"5\""));
        L("subset/innerShdw-prstShdw", El("a:innerShdw", "dist=\"6\"", Srgb) + El("a:prstShdw", "prst=\"shdw9\" dist=\"7\"", Srgb));
        L("subset/blur-fillOverlay", El("a:blur", "rad=\"8\"") + El("a:fillOverlay", "blend=\"screen\"", Fills[2].Xml));
    }

    private static string ColoredEffect(string effect, string color)
    {
        return effect switch
        {
            "glow" => El("a:glow", "rad=\"20000\"", color),
            "innerShdw" => El("a:innerShdw", "blurRad=\"2000\" dist=\"3000\" dir=\"4000\"", color),
            "outerShdw" => El("a:outerShdw", "blurRad=\"2000\" dist=\"3000\" dir=\"4000\" algn=\"ctr\" rotWithShape=\"0\"", color),
            _ => El("a:prstShdw", "prst=\"shdw12\" dist=\"3000\" dir=\"4000\"", color),
        };
    }

    // ---- effect graphs ------------------------------------------------------------------------------------------------------------------

    // The elements of EG_Effect: the local name and the variants that are inside one container.
    private static (string Name, string[] Variants)[] DagElements()
    {
        string layerPicture = BlipFillContent(string.Empty, true);
        return
        [
            ("cont", [El("a:cont"), El("a:cont", "type=\"tree\" name=\"inner\"", El("a:grayscl")), El("a:cont", "type=\"sib\"", El("a:blur", "rad=\"1\"") + El("a:softEdge", "rad=\"2\""))]),
            ("effect", [El("a:effect", "ref=\"fillLine\""), El("a:effect", "ref=\"shared\"")]),
            ("alphaBiLevel", [El("a:alphaBiLevel", "thresh=\"0\""), El("a:alphaBiLevel", "thresh=\"40000\""), El("a:alphaBiLevel", "thresh=\"100000\"")]),
            ("alphaCeiling", [El("a:alphaCeiling")]),
            ("alphaFloor", [El("a:alphaFloor")]),
            ("alphaInv", [El("a:alphaInv"), El("a:alphaInv", string.Empty, Srgb), El("a:alphaInv", string.Empty, ColorKinds[4].Xml)]),
            ("alphaMod", [El("a:alphaMod", string.Empty, Cont(string.Empty)), El("a:alphaMod", string.Empty, Cont(El("a:relOff", "tx=\"1000\"") + El("a:blur", "rad=\"9\""), "type=\"tree\" name=\"m\""))]),
            ("alphaModFix", [El("a:alphaModFix"), El("a:alphaModFix", "amt=\"100000\""), El("a:alphaModFix", "amt=\"35000\""), El("a:alphaModFix", "amt=\"0\"")]),
            ("alphaOutset", [El("a:alphaOutset"), El("a:alphaOutset", "rad=\"0\""), El("a:alphaOutset", "rad=\"-12700\""), El("a:alphaOutset", "rad=\"12700\"")]),
            ("alphaRepl", [El("a:alphaRepl", "a=\"0\""), El("a:alphaRepl", "a=\"25000\""), El("a:alphaRepl", "a=\"100000\"")]),
            ("biLevel", [El("a:biLevel", "thresh=\"0\""), El("a:biLevel", "thresh=\"50000\""), El("a:biLevel", "thresh=\"100000\"")]),
            ("blend", BlendModes.Select(static b => El("a:blend", "blend=\"" + b + "\"", Cont(El("a:grayscl"), "name=\"b\""))).ToArray()),
            ("blur", [El("a:blur"), El("a:blur", "rad=\"63500\" grow=\"0\""), El("a:blur", "rad=\"0\" grow=\"1\"")]),
            (
                "clrChange",
                [
                    El("a:clrChange", string.Empty, El("a:clrFrom", string.Empty, Srgb) + El("a:clrTo", string.Empty, ColorKinds[4].Xml)),
                    El("a:clrChange", "useA=\"0\"", El("a:clrFrom", string.Empty, ColorKinds[1].Xml) + El("a:clrTo", string.Empty, WithTransform(Srgb, "<a:alpha val=\"0\"/>"))),
                    El("a:clrChange", "useA=\"1\"", El("a:clrFrom", string.Empty, ColorKinds[2].Xml) + El("a:clrTo", string.Empty, ColorKinds[3].Xml)),
                ]),
            ("clrRepl", ColorKinds.Select(static c => El("a:clrRepl", string.Empty, c.Xml)).ToArray()),
            ("duotone", [El("a:duotone", string.Empty, Srgb + ColorKinds[4].Xml), El("a:duotone", string.Empty, ColorKinds[1].Xml + ColorKinds[5].Xml)]),
            ("fill", Fills.Select(static f => El("a:fill", string.Empty, f.Xml)).Append(El("a:fill", string.Empty, layerPicture)).ToArray()),
            ("fillOverlay", BlendModes.Select(static b => El("a:fillOverlay", "blend=\"" + b + "\"", Fills[1].Xml)).ToArray()),
            ("glow", [El("a:glow", string.Empty, Srgb), El("a:glow", "rad=\"1000\"", ColorKinds[4].Xml)]),
            ("grayscl", [El("a:grayscl")]),
            ("hsl", [El("a:hsl"), El("a:hsl", "hue=\"5400000\" sat=\"-20000\" lum=\"30000\""), El("a:hsl", "hue=\"21599999\" sat=\"-100000\" lum=\"-100000\"")]),
            ("innerShdw", [El("a:innerShdw", string.Empty, Srgb), El("a:innerShdw", "blurRad=\"1\" dist=\"2\" dir=\"3\"", ColorKinds[3].Xml)]),
            ("lum", [El("a:lum"), El("a:lum", "bright=\"70000\" contrast=\"-70000\""), El("a:lum", "bright=\"-100000\" contrast=\"100000\"")]),
            ("outerShdw", [El("a:outerShdw", string.Empty, Srgb), El("a:outerShdw", "dist=\"38100\" dir=\"2700000\" sx=\"50000\" algn=\"ctr\" rotWithShape=\"0\"", ColorKinds[5].Xml)]),
            ("prstShdw", [El("a:prstShdw", "prst=\"shdw1\"", Srgb), El("a:prstShdw", "prst=\"shdw20\" dist=\"5\" dir=\"6\"", ColorKinds[2].Xml)]),
            ("reflection", [El("a:reflection"), El("a:reflection", "dist=\"7\" algn=\"tr\" rotWithShape=\"0\"")]),
            ("relOff", [El("a:relOff"), El("a:relOff", "tx=\"-25000\" ty=\"150000\""), El("a:relOff", "tx=\"0\" ty=\"0\"")]),
            ("softEdge", [El("a:softEdge", "rad=\"0\""), El("a:softEdge", "rad=\"5\"")]),
            ("tint", [El("a:tint"), El("a:tint", "hue=\"10800000\" amt=\"-50000\""), El("a:tint", "hue=\"0\" amt=\"0\"")]),
            ("xfrm", [El("a:xfrm"), El("a:xfrm", "sx=\"50000\" sy=\"-100000\" kx=\"60000\" ky=\"-120000\" tx=\"12700\" ty=\"-25400\""), El("a:xfrm", "sx=\"100000\" sy=\"100000\" kx=\"0\" ky=\"0\" tx=\"0\" ty=\"0\"")]),
        ];
    }

    private static void AddEffectDags(List<EffectFixture> all)
    {
        void D(string id, string xml)
        {
            Add(all, "dag/" + id, EffectFixtureKind.EffectDag, xml);
        }

        D("empty", "<a:effectDag/>");
        D("empty-open-close", "<a:effectDag></a:effectDag>");
        D("empty-tree", Dag(string.Empty, "type=\"tree\""));
        D("empty-sib-named", Dag(string.Empty, "type=\"sib\" name=\"root\""));

        (string Name, string[] Variants)[] elements = DagElements();
        foreach ((string name, string[] variants) in elements)
        {
            for (int i = 0; i < variants.Length; i++)
            {
                D("element/" + name + "/" + Num(i), Dag(variants[i]));
            }
        }

        string[] every = [.. elements.SelectMany(static e => e.Variants)];
        D("all/sibling", Dag(string.Concat(every)));
        D("all/tree", Dag(string.Concat(every), "type=\"tree\" name=\"everything\""));
        D("all/reversed", Dag(string.Concat(every.Reverse())));
        D("all/one-of-each", Dag(string.Concat(elements.Select(static e => e.Variants[0])), "type=\"tree\""));

        // Nested containers, to the limit of 32 levels (the root is the first).
        foreach (int depth in new[] { 2, 3, 8, 31, 32 })
        {
            string inner = El("a:blur", "rad=\"1\"");
            for (int level = 1; level < depth; level++)
            {
                inner = Cont(inner, (level % 2 == 0 ? "type=\"tree\"" : "type=\"sib\"") + " name=\"c" + Num(level) + "\"");
            }

            D("nested/depth-" + Num(depth), Dag(inner));
        }

        D("nested/siblings", Dag(Cont(El("a:blur", "rad=\"1\"") + Cont(El("a:softEdge", "rad=\"2\""), "name=\"deep\""), "type=\"tree\" name=\"a\"") + Cont(El("a:grayscl"), "name=\"b\"")));
        D("nested/blend-in-blend", Dag(El("a:blend", "blend=\"mult\"", Cont(El("a:blend", "blend=\"screen\"", Cont(El("a:glow", "rad=\"1\"", Srgb))), "type=\"tree\""))));
        D("nested/alphaMod-in-blip-in-fill", Dag(El("a:fill", string.Empty, BlipFillContent(El("a:alphaMod", string.Empty, Cont(El("a:relOff", "tx=\"1\"") + El("a:grayscl"), "type=\"tree\"")), false))));

        // Shared containers: a named container that others refer to, forward and backward references, and references to names that nothing defines.
        D(
            "shared/backward-references",
            Dag(Cont(El("a:blur", "rad=\"2000\""), "name=\"shared\"") + Cont(El("a:effect", "ref=\"shared\"") + El("a:effect", "ref=\"shared\""), "type=\"tree\" name=\"user\"") + El("a:effect", "ref=\"shared\""), "type=\"tree\""));
        D("shared/forward-reference", Dag(El("a:effect", "ref=\"later\"") + Cont(El("a:softEdge", "rad=\"9\""), "name=\"later\"")));
        D("shared/unknown-and-builtin-references", Dag(El("a:effect", "ref=\"nothing\"") + El("a:effect", "ref=\"fillLine\"") + El("a:effect", "ref=\"\"")));
        D("shared/self-reference", Dag(Cont(El("a:effect", "ref=\"me\""), "name=\"me\"")));
        D("shared/name-reused", Dag(Cont(El("a:blur"), "name=\"dup\"") + Cont(El("a:grayscl"), "name=\"dup\"") + El("a:effect", "ref=\"dup\"")));

        // Colours and transforms inside the effects of a graph.
        foreach (string effect in ColoredEffects)
        {
            foreach ((string kind, string color) in ColorKinds)
            {
                D("color/" + effect + "/" + kind, Dag(ColoredEffect(effect, color)));
            }
        }

        foreach ((string kind, string color) in ColorKinds)
        {
            D("color/duotone-" + kind, Dag(El("a:duotone", string.Empty, color + color)));
            D("color/clrChange-" + kind, Dag(El("a:clrChange", string.Empty, El("a:clrFrom", string.Empty, color) + El("a:clrTo", string.Empty, color))));
        }

        foreach ((string name, string transform) in ColorTransforms)
        {
            D("transform/" + name, Dag(El("a:glow", "rad=\"7\"", WithTransform(Srgb, transform))));
        }

        D("transform/all-in-sequence", Dag(El("a:alphaInv", string.Empty, WithTransform("<a:schemeClr val=\"accent1\"/>", string.Concat(ColorTransforms.Select(static t => t.Xml))))));

        // Pictures in a graph: embedded, linked, and with image effects and the Office image layer.
        D("picture/embed", Dag(El("a:fill", string.Empty, BlipFillContent(string.Empty, false))));
        D("picture/link", Dag(El("a:fill", string.Empty, "<a:blipFill><a:blip r:link=\"" + LinkId + "\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>")));
        D("picture/two-embeds-of-one-image", Dag(El("a:fill", string.Empty, BlipFillContent(string.Empty, false)) + El("a:fill", string.Empty, BlipFillContent(El("a:grayscl"), false))));
        D("picture/image-effects", Dag(El("a:fill", string.Empty, BlipFillContent(El("a:biLevel", "thresh=\"30000\"") + El("a:lum", "bright=\"10000\""), false))));
        D("picture/image-layer", Dag(El("a:fill", string.Empty, BlipFillContent(string.Empty, true))));
        D(
            "picture/image-layer-and-effects",
            Dag(El("a:fill", string.Empty, BlipFillContent(El("a:grayscl"), true)) + El("a:fillOverlay", "blend=\"over\"", Fills[5].Xml)));
        D("picture/tiled", Dag(El("a:fill", string.Empty, "<a:blipFill><a:blip r:embed=\"" + PngId + "\"/><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"none\" algn=\"tl\"/></a:blipFill>")));
        D("picture/in-fillOverlay", Dag(El("a:fillOverlay", "blend=\"darken\"", Fills[5].Xml)));
    }

    // ---- image effects of a blip --------------------------------------------------------------------------------------------------------

    private static string BlipFillContent(string blipChildren, bool withLayer)
    {
        string layer = withLayer ? LayerExtension(El("a14:imgEffect", string.Empty, ImageLayerEffects[0].Full), HdPhotoId) : string.Empty;
        return BlipFill(blipChildren + layer);
    }

    private static string BlipFill(string blipChildren, string blipAttributes = "r:embed=\"" + PngId + "\"")
    {
        return "<a:blipFill>" + El("a:blip", blipAttributes, blipChildren) + "<a:stretch><a:fillRect/></a:stretch></a:blipFill>";
    }

    private static string LayerExtension(string layerChildren, string? embed = HdPhotoId)
    {
        string attributes = embed is null ? string.Empty : "r:embed=\"" + embed + "\"";
        string layer = El("a14:imgLayer", attributes, layerChildren);
        return "<a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\">" + El("a14:imgProps", string.Empty, layer) + "</a:ext></a:extLst>";
    }

    private static void AddBlipFills(List<EffectFixture> all)
    {
        void B(string id, string effects, string attributes = "r:embed=\"" + PngId + "\"")
        {
            Add(all, "blip/" + id, EffectFixtureKind.BlipFill, BlipFill(effects, attributes));
        }

        B("none", string.Empty);
        B("link-only", string.Empty, "r:link=\"" + LinkId + "\"");

        // The 17 image effects, each with every attribute absent, at its default, away from it and at its boundaries.
        B("alphaBiLevel/zero", El("a:alphaBiLevel", "thresh=\"0\""));
        B("alphaBiLevel/mid", El("a:alphaBiLevel", "thresh=\"40000\""));
        B("alphaBiLevel/full", El("a:alphaBiLevel", "thresh=\"100000\""));
        B("alphaCeiling", El("a:alphaCeiling"));
        B("alphaFloor", El("a:alphaFloor"));
        B("alphaInv/no-color", El("a:alphaInv"));
        foreach ((string kind, string color) in ColorKinds)
        {
            B("alphaInv/color-" + kind, El("a:alphaInv", string.Empty, color));
        }

        B("alphaMod/empty-container", El("a:alphaMod", string.Empty, Cont(string.Empty)));
        B("alphaMod/sibling-container", El("a:alphaMod", string.Empty, Cont(El("a:relOff", "tx=\"1000\" ty=\"-2000\"") + El("a:blur", "rad=\"3\""), "type=\"sib\" name=\"s\"")));
        B("alphaMod/tree-container", El("a:alphaMod", string.Empty, Cont(El("a:grayscl") + El("a:alphaOutset", "rad=\"4\""), "type=\"tree\"")));
        B("alphaMod/nested-container", El("a:alphaMod", string.Empty, Cont(Cont(Cont(El("a:softEdge", "rad=\"1\""), "name=\"c\""), "type=\"tree\""), "name=\"a\"")));
        B("alphaMod/with-reference", El("a:alphaMod", string.Empty, Cont(Cont(El("a:blur"), "name=\"shared\"") + El("a:effect", "ref=\"shared\""))));
        B("alphaModFix/bare", El("a:alphaModFix"));
        B("alphaModFix/default", El("a:alphaModFix", "amt=\"100000\""));
        B("alphaModFix/zero", El("a:alphaModFix", "amt=\"0\""));
        B("alphaModFix/mid", El("a:alphaModFix", "amt=\"35000\""));
        B("alphaModFix/over", El("a:alphaModFix", "amt=\"400000\""));
        B("alphaRepl/zero", El("a:alphaRepl", "a=\"0\""));
        B("alphaRepl/mid", El("a:alphaRepl", "a=\"25000\""));
        B("alphaRepl/full", El("a:alphaRepl", "a=\"100000\""));
        B("biLevel/zero", El("a:biLevel", "thresh=\"0\""));
        B("biLevel/mid", El("a:biLevel", "thresh=\"50000\""));
        B("biLevel/full", El("a:biLevel", "thresh=\"100000\""));
        B("blur/bare", El("a:blur"));
        B("blur/declared-defaults", El("a:blur", "rad=\"0\" grow=\"1\""));
        B("blur/non-default", El("a:blur", "rad=\"63500\" grow=\"0\""));
        B("blur/max", El("a:blur", "rad=\"27273042316900\""));
        B("blur/grow-literal-false", El("a:blur", "rad=\"1\" grow=\"false\""));
        foreach ((string kind, string color) in ColorKinds)
        {
            B("clrChange/color-" + kind, El("a:clrChange", string.Empty, El("a:clrFrom", string.Empty, color) + El("a:clrTo", string.Empty, Srgb)));
            B("clrRepl/color-" + kind, El("a:clrRepl", string.Empty, color));
            B("duotone/color-" + kind, El("a:duotone", string.Empty, color + ColorKinds[4].Xml));
        }

        B("clrChange/useA-false", El("a:clrChange", "useA=\"0\"", El("a:clrFrom", string.Empty, Srgb) + El("a:clrTo", string.Empty, WithTransform(Srgb, "<a:alpha val=\"0\"/>"))));
        B("clrChange/useA-true", El("a:clrChange", "useA=\"1\"", El("a:clrFrom", string.Empty, Srgb) + El("a:clrTo", string.Empty, Srgb)));
        B("clrChange/useA-literal-false", El("a:clrChange", "useA=\"false\"", El("a:clrFrom", string.Empty, Srgb) + El("a:clrTo", string.Empty, Srgb)));
        B("clrChange/tolerance-colors", El("a:clrChange", string.Empty, El("a:clrFrom", string.Empty, WithTransform(Srgb, "<a:alpha val=\"50000\"/>")) + El("a:clrTo", string.Empty, WithTransform(ColorKinds[4].Xml, "<a:lumMod val=\"50000\"/>"))));
        foreach ((string name, string transform) in ColorTransforms)
        {
            B("clrRepl/transform-" + name, El("a:clrRepl", string.Empty, WithTransform(Srgb, transform)));
        }

        foreach (string blend in BlendModes)
        {
            B("fillOverlay/blend-" + blend, El("a:fillOverlay", "blend=\"" + blend + "\"", Fills[1].Xml));
        }

        foreach ((string id, string fill) in Fills)
        {
            B("fillOverlay/fill-" + id, El("a:fillOverlay", "blend=\"over\"", fill));
        }

        B("grayscl", El("a:grayscl"));
        B("hsl/bare", El("a:hsl"));
        B("hsl/default", El("a:hsl", "hue=\"0\" sat=\"0\" lum=\"0\""));
        B("hsl/non-default", El("a:hsl", "hue=\"5400000\" sat=\"-20000\" lum=\"30000\""));
        B("hsl/min", El("a:hsl", "hue=\"0\" sat=\"-100000\" lum=\"-100000\""));
        B("hsl/max", El("a:hsl", "hue=\"21599999\" sat=\"100000\" lum=\"100000\""));
        B("lum/bare", El("a:lum"));
        B("lum/default", El("a:lum", "bright=\"0\" contrast=\"0\""));
        B("lum/non-default", El("a:lum", "bright=\"70000\" contrast=\"-70000\""));
        B("lum/min", El("a:lum", "bright=\"-100000\" contrast=\"-100000\""));
        B("lum/max", El("a:lum", "bright=\"100000\" contrast=\"100000\""));
        B("tint/bare", El("a:tint"));
        B("tint/default", El("a:tint", "hue=\"0\" amt=\"0\""));
        B("tint/non-default", El("a:tint", "hue=\"10800000\" amt=\"-50000\""));
        B("tint/min", El("a:tint", "hue=\"0\" amt=\"-100000\""));
        B("tint/max", El("a:tint", "hue=\"21599999\" amt=\"100000\""));

        // The whole chain, in schema order, in the reverse order, and with an effect twice.
        string chain = string.Concat(
            El("a:alphaBiLevel", "thresh=\"1\"") + El("a:alphaCeiling") + El("a:alphaFloor") + El("a:alphaInv", string.Empty, Srgb) + El("a:alphaMod", string.Empty, Cont(El("a:grayscl")))
            + El("a:alphaModFix", "amt=\"2\"") + El("a:alphaRepl", "a=\"3\"") + El("a:biLevel", "thresh=\"4\"") + El("a:blur", "rad=\"5\" grow=\"0\"")
            + El("a:clrChange", string.Empty, El("a:clrFrom", string.Empty, Srgb) + El("a:clrTo", string.Empty, ColorKinds[4].Xml)) + El("a:clrRepl", string.Empty, Srgb)
            + El("a:duotone", string.Empty, Srgb + ColorKinds[4].Xml) + El("a:fillOverlay", "blend=\"mult\"", Fills[1].Xml) + El("a:grayscl")
            + El("a:hsl", "hue=\"6\" sat=\"7\" lum=\"8\"") + El("a:lum", "bright=\"9\" contrast=\"10\"") + El("a:tint", "hue=\"11\" amt=\"12\""));
        B("chain/schema-order", chain);
        B("chain/with-layer", chain + LayerExtension(El("a14:imgEffect", string.Empty, ImageLayerEffects[24].Full)));
        B("chain/same-effect-twice", El("a:grayscl") + El("a:biLevel", "thresh=\"1\"") + El("a:grayscl") + El("a:biLevel", "thresh=\"1\""));
        B("chain/gray-then-blur", El("a:grayscl") + El("a:blur", "rad=\"2\""));
        B("chain/blur-then-gray", El("a:blur", "rad=\"2\"") + El("a:grayscl"));
        B("chain/lum-hsl-tint", El("a:lum", "bright=\"5\"") + El("a:hsl", "hue=\"5\"") + El("a:tint", "amt=\"5\""));
        B("chain/tint-hsl-lum", El("a:tint", "amt=\"5\"") + El("a:hsl", "hue=\"5\"") + El("a:lum", "bright=\"5\""));
    }

    // ---- the Office image layer ---------------------------------------------------------------------------------------------------------

    private static void AddImageLayers(List<EffectFixture> all)
    {
        void Layer(string id, string layerChildren, string? embed = HdPhotoId, string blipChildren = "")
        {
            Add(all, "layer/" + id, EffectFixtureKind.BlipFill, BlipFill(blipChildren + LayerExtension(layerChildren, embed)));
        }

        string Effect(string content, string attributes = "")
        {
            return El("a14:imgEffect", attributes, content);
        }

        foreach ((string name, string full, string bare) in ImageLayerEffects)
        {
            Layer("effect/" + name + "/full", Effect(full));
            Layer("effect/" + name + "/bare", Effect(bare));
            Layer("effect/" + name + "/hidden", Effect(full, "visible=\"0\""));
        }

        Layer("effect/all-27", string.Concat(ImageLayerEffects.Select(e => Effect(e.Full))));
        Layer("effect/all-27-bare", string.Concat(ImageLayerEffects.Select(e => Effect(e.Bare))));
        Layer("effect/all-27-reversed", string.Concat(ImageLayerEffects.Reverse().Select(e => Effect(e.Full))));
        Layer("effect/visible-true", Effect(ImageLayerEffects[0].Full, "visible=\"1\""));
        Layer("effect/visible-literal-false", Effect(ImageLayerEffects[23].Full, "visible=\"false\""));
        Layer("effect/transparency-zero", Effect("<a14:artisticCement trans=\"0\" crackSpacing=\"1\"/>"));
        Layer("effect/transparency-full", Effect("<a14:artisticCement trans=\"100000\" crackSpacing=\"100\"/>"));
        Layer("effect/saturation-max", Effect("<a14:saturation sat=\"400000\"/>"));
        Layer("effect/saturation-zero", Effect("<a14:saturation sat=\"0\"/>"));
        Layer("effect/temperature-min", Effect("<a14:colorTemperature colorTemp=\"1500\"/>"));
        Layer("effect/temperature-max", Effect("<a14:colorTemperature colorTemp=\"11500\"/>"));
        Layer("effect/brightness-contrast-extremes", Effect("<a14:brightnessContrast bright=\"-100000\" contrast=\"100000\"/>"));
        Layer("effect/sharpen-extremes", Effect("<a14:sharpenSoften amount=\"-100000\"/>") + Effect("<a14:sharpenSoften amount=\"100000\"/>"));
        Layer("effect/background-removal-no-marks", Effect(ImageLayerEffects[26].Bare));
        Layer("effect/same-effect-twice", Effect(ImageLayerEffects[0].Full) + Effect(ImageLayerEffects[0].Full));

        // The layer around the effects.
        Layer("shape/no-effects", string.Empty);
        Layer("shape/no-original", Effect(ImageLayerEffects[1].Full), null);
        Layer("shape/original-is-the-picture", Effect(ImageLayerEffects[1].Full), PngId);
        Layer("shape/empty-effect-element", El("a14:imgEffect"));
        Layer("shape/unknown-effect-child", Effect("<a14:artisticFutureEffect level=\"1\"/>"));
        Layer("shape/unknown-effect-after-known", Effect(ImageLayerEffects[2].Full) + Effect("<a14:artisticFutureEffect level=\"1\"/>") + Effect(ImageLayerEffects[3].Full));
        Layer("shape/with-image-effects", Effect(ImageLayerEffects[6].Full), HdPhotoId, El("a:grayscl") + El("a:lum", "bright=\"5000\""));

        // Extensions of the blip next to the layer.
        Add(
            all,
            "layer/ext/other-extension-first",
            EffectFixtureKind.BlipFill,
            BlipFill("<a:extLst><a:ext uri=\"{28A0092B-C50C-407E-A947-70E740481C1C}\"><a14:useLocalDpi val=\"0\"/></a:ext><a:ext uri=\"" + ImagePropertiesUri + "\">"
                + El("a14:imgProps", string.Empty, El("a14:imgLayer", "r:embed=\"" + HdPhotoId + "\"", Effect(ImageLayerEffects[7].Full))) + "</a:ext></a:extLst>"));
        Add(
            all,
            "layer/ext/other-extension-last",
            EffectFixtureKind.BlipFill,
            BlipFill("<a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\">"
                + El("a14:imgProps", string.Empty, El("a14:imgLayer", "r:embed=\"" + HdPhotoId + "\"", Effect(ImageLayerEffects[8].Full))) + "</a:ext><a:ext uri=\"{28A0092B-C50C-407E-A947-70E740481C1C}\"><a14:useLocalDpi val=\"1\"/></a:ext></a:extLst>"));
        Add(
            all,
            "layer/ext/empty-properties",
            EffectFixtureKind.BlipFill,
            BlipFill("<a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps/></a:ext></a:extLst>"));
        Add(
            all,
            "layer/ext/properties-without-layer",
            EffectFixtureKind.BlipFill,
            BlipFill("<a:extLst><a:ext uri=\"" + ImagePropertiesUri + "\"><a14:imgProps><a14:unknownThing/></a14:imgProps></a:ext></a:extLst>"));
    }
}
