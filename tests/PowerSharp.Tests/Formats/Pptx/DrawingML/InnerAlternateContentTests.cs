// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Testing;
using static PowerSharp.Tests.Formats.Pptx.Preservation.PropertyAlternateContentTests;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of <c>mc:AlternateContent</c> blocks among the children of a fill, a line, effects and 3D settings that the model reads (T10.26.04; spec 21 section 6.3): an unedited element is written back as it was, and
/// one that was edited has the content of the model at the place of the block, with PS2112. The children are those of ECMA-376 Part 1 sections 20.1.8 (fills, lines and effects) and 20.1.5 (3D).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-106")]
[Requirement("SR-PPTX-041")]
[Requirement("SR-FMT-038")]
public sealed class InnerAlternateContentTests
{
    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Green = "<a:srgbClr val=\"008000\"/>";
    private const string RedFill = "<a:solidFill>" + Red + "</a:solidFill>";
    private const string GreenFill = "<a:solidFill>" + Green + "</a:solidFill>";
    private const string Camera = "<a:camera prst=\"orthographicFront\"/>";
    private const string Light = "<a:lightRig rig=\"threePt\" dir=\"t\"/>";

    // The element around the block (with {0} at its place), the content of the block, and the content after an edit.
    private static readonly (string Element, string Before, string After)[] s_fills =
    [
        ("<a:solidFill>{0}</a:solidFill>", Red, Green),
        ("<a:solidFill><a:srgbClr val=\"FF0000\">{0}</a:srgbClr></a:solidFill>", "<a:alpha val=\"50000\"/>", "<a:alpha val=\"40000\"/>"),
        ("<a:gradFill><a:gsLst>{0}<a:gs pos=\"100000\">" + Red + "</a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"0\"/></a:gradFill>", "<a:gs pos=\"0\">" + Red + "</a:gs>", "<a:gs pos=\"0\">" + Green + "</a:gs>"),
        ("<a:gradFill><a:gsLst><a:gs pos=\"0\">" + Green + "</a:gs><a:gs pos=\"100000\">" + Red + "</a:gs></a:gsLst>{0}</a:gradFill>", "<a:lin ang=\"5400000\" scaled=\"0\"/>", "<a:lin ang=\"2700000\" scaled=\"0\"/>"),
        ("<a:pattFill prst=\"pct50\">{0}<a:bgClr>" + Green + "</a:bgClr></a:pattFill>", "<a:fgClr>" + Red + "</a:fgClr>", "<a:fgClr>" + Green + "</a:fgClr>"),
        ("<a:blipFill><a:blip r:embed=\"rId1\"/>{0}</a:blipFill>", "<a:stretch><a:fillRect/></a:stretch>", "<a:stretch><a:fillRect l=\"10000\"/></a:stretch>"),
    ];

    private static readonly (string Element, string Before, string After)[] s_lines =
    [
        ("<a:ln w=\"12700\">{0}</a:ln>", RedFill, GreenFill),
        ("<a:ln w=\"12700\"><a:solidFill>{0}</a:solidFill></a:ln>", Red, Green),
        ("<a:ln w=\"12700\">" + RedFill + "{0}<a:round/></a:ln>", "<a:prstDash val=\"dash\"/>", "<a:prstDash val=\"dot\"/>"),
        ("<a:ln w=\"12700\">" + RedFill + "{0}</a:ln>", "<a:tailEnd type=\"triangle\"/>", "<a:tailEnd type=\"oval\"/>"),
    ];

    private static readonly (string Element, string Before, string After)[] s_effects =
    [
        ("<a:effectLst>{0}<a:softEdge rad=\"100\"/></a:effectLst>", "<a:glow rad=\"200\">" + Red + "</a:glow>", "<a:glow rad=\"300\">" + Red + "</a:glow>"),
        ("<a:effectLst><a:glow rad=\"200\">{0}</a:glow></a:effectLst>", Red, Green),
    ];

    private static readonly (string Element, string Before, string After)[] s_scenes =
    [
        ("<a:scene3d>{0}" + Light + "</a:scene3d>", Camera, "<a:camera prst=\"orthographicBottom\"/>"),
        ("<a:scene3d>" + Camera + "{0}</a:scene3d>", Light, "<a:lightRig rig=\"balanced\" dir=\"t\"/>"),
        ("<a:scene3d><a:camera prst=\"orthographicFront\">{0}</a:camera>" + Light + "</a:scene3d>", "<a:rot lat=\"1\" lon=\"2\" rev=\"3\"/>", "<a:rot lat=\"1\" lon=\"2\" rev=\"4\"/>"),
    ];

    private static readonly (string Element, string Before, string After)[] s_shapes3D =
    [
        ("<a:sp3d extrusionH=\"76200\">{0}</a:sp3d>", "<a:bevelT w=\"63500\" h=\"25400\"/>", "<a:bevelT w=\"63500\" h=\"12700\"/>"),
        ("<a:sp3d extrusionH=\"76200\"><a:extrusionClr>{0}</a:extrusionClr></a:sp3d>", Red, Green),
    ];

    private static readonly string[] s_kinds = ["choice", "fallback"];

    [TestMethod]
    public void Fill_OfAShape()
    {
        CheckShape(s_fills, static (deck, other) => deck.Format.Fill = other.Format.Fill);
    }

    [TestMethod]
    public void Line_OfAShape()
    {
        CheckShape(s_lines, static (deck, other) => deck.Format.Line = other.Format.Line);
    }

    [TestMethod]
    public void Effects_OfAShape()
    {
        CheckShape(s_effects, static (deck, other) => deck.Format.Effects = other.Format.Effects);
    }

    [TestMethod]
    public void Scene3D_OfAShape()
    {
        CheckShape(s_scenes, static (deck, other) => deck.Format.Scene3D = other.Format.Scene3D);
    }

    [TestMethod]
    public void Shape3D_OfAShape()
    {
        CheckShape(s_shapes3D, static (deck, other) => deck.Format.Shape3D = other.Format.Shape3D);
    }

    [TestMethod]
    public void Formatting_OfAPicture()
    {
        static string Part(string properties)
        {
            return Pic(Png + "<p:spPr>" + Xfrm + Rect + properties + "</p:spPr>");
        }

        Check(s_lines, Part, static (deck, other) => deck.Format.Line = other.Format.Line);
        Check(
            [("<p:blipFill><a:blip r:embed=\"rId1\"/>{0}</p:blipFill>", "<a:stretch><a:fillRect/></a:stretch>", "<a:stretch><a:fillRect l=\"10000\"/></a:stretch>")],
            static fill => Pic(fill + "<p:spPr>" + Xfrm + Rect + "</p:spPr>"),
            static (deck, other) => deck.Picture.Fill = other.Picture.Fill);
    }

    [TestMethod]
    public void Formatting_OfAGroup()
    {
        static string Part(string properties)
        {
            return GrpSpPr(GroupXfrm + properties);
        }

        Check(s_fills, Part, static (deck, other) => deck.GroupFormat.Fill = other.GroupFormat.Fill);
        Check(s_effects, Part, static (deck, other) => deck.GroupFormat.Effects = other.GroupFormat.Effects);
        Check(s_scenes, Part, static (deck, other) => deck.GroupFormat.Scene3D = other.GroupFormat.Scene3D);
    }

    [TestMethod]
    public void Background_OfAPage()
    {
        Check(
            s_fills,
            static fill => Page("<p:bg><p:bgPr>" + fill + "<a:effectLst/></p:bgPr></p:bg>" + EmptyTree),
            static (deck, other) => deck.Content.Background.Properties = other.Content.Background.Properties);
    }

    [TestMethod]
    public void AnEditOfAnotherElement_LeavesTheBlockAlone()
    {
        foreach (string kind in s_kinds)
        {
            string line = "<a:ln w=\"12700\">" + Block(kind, RedFill) + "</a:ln>";
            AssertEdited(
                SpPr(Xfrm + Rect + RedFill + line),
                static deck => deck.Format.Fill = null,
                SpPr(Xfrm + Rect + line),
                kind,
                blockIsKept: true);
        }
    }

    [TestMethod]
    public void EffectGraph()
    {
        // The model keeps the markup of the whole graph, with its blocks; a graph that takes its place brings its own, so the branches of the old one are lost and reported.
        foreach (string kind in s_kinds)
        {
            string part = SpPr(Xfrm + Rect + "<a:effectDag>" + Block(kind, "<a:softEdge rad=\"9\"/>") + "</a:effectDag>");
            string after = SpPr(Xfrm + Rect + "<a:effectDag><a:softEdge rad=\"10\"/></a:effectDag>");
            AssertKept(part, kind);
            using Deck other = Read(after);
            AssertEdited(part, deck => deck.Format.Effects = other.Format.Effects, after, kind);
            AssertEdited(part, static deck => deck.Format.Effects = null, SpPr(Xfrm + Rect), kind);
            AssertEdited(part, static deck => deck.Format.Effects = EffectList.Empty, SpPr(Xfrm + Rect + "<a:effectLst/>"), kind);
            AssertEdited(part, static deck => deck.Format.Fill = null, part, kind, blockIsKept: true);
        }
    }

    [TestMethod]
    public void EffectGraph_OfABackground()
    {
        static string Background(string effects)
        {
            return Page("<p:bg><p:bgPr>" + RedFill + effects + "</p:bgPr></p:bg>" + EmptyTree);
        }

        foreach (string kind in s_kinds)
        {
            string part = Background("<a:effectDag>" + Block(kind, "<a:softEdge rad=\"9\"/>") + "</a:effectDag>");
            AssertKept(part, kind);
            AssertEdited(
                part,
                static deck => deck.Content.Background.Properties = deck.Content.Background.Properties! with { Effects = EffectList.Empty },
                Background("<a:effectLst/>"),
                kind);
            AssertEdited(
                part,
                static deck => deck.Content.Background.StyleReference = new BackgroundStyleReference(1001),
                Page("<p:bg><p:bgRef idx=\"1001\"/></p:bg>" + EmptyTree),
                kind);
        }
    }

    private static void CheckShape((string Element, string Before, string After)[] cases, Action<Deck, Deck> copy)
    {
        Check(cases, static properties => SpPr(Xfrm + Rect + properties), copy);
    }

    // The edit takes the value that the same element has with the content after the edit and no block.
    private static void Check((string Element, string Before, string After)[] cases, Func<string, string> part, Action<Deck, Deck> copy)
    {
        foreach ((string element, string before, string after) in cases)
        {
            string At(string content)
            {
                return part(element.Replace("{0}", content, StringComparison.Ordinal));
            }

            foreach (string kind in s_kinds)
            {
                string message = element + ", " + kind;
                AssertKept(At(Block(kind, before)), message);
                using Deck other = Read(At(after));
                AssertEdited(At(Block(kind, before)), deck => copy(deck, other), At(Edited(kind, after)), message);
            }
        }
    }
}
