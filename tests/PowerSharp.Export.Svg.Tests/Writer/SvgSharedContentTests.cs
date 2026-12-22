// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Xml.Linq;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Tags;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Tests.Writer;

/// <summary>
/// Tests of the shared sub-lists (T29.04.04, FR-SVG-033, SR-SVG-005): the counting of uses and the decision that defines a sub-list drawn more than once in <c>&lt;defs&gt;</c> and draws it with
/// <c>&lt;use&gt;</c>, and the page emitter that writes both forms. The counts are worked out by hand from the commands of each scene, and the expected markup is written out from the spec and
/// from the XML serialization of an empty element (<c>&lt;name /&gt;</c>).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SvgSharedContentTests
{
    private const string Red = "<rect x=\"10\" y=\"10\" width=\"30\" height=\"20\" fill=\"#ff0000\" />";

    private static readonly SizeF s_page = new(200f, 100f);

    private static readonly ColorF s_redColor = new(1f, 0f, 0f, 1f);

    private static readonly string[] s_definitionOrder = ["cp1", "lg1", "sy1"];

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    // A sub-list that fills the rectangle (10, 10, 30, 20) with red.
    private static SubListId RedLogo(DisplayListBuilder page, Action<DisplayListBuilder>? extra = null)
    {
        DisplayListBuilder logo = page.BeginSubList();
        extra?.Invoke(logo);
        logo.FillPath(page.AddPath(Rect(10f, 10f, 30f, 20f)), page.AddPaint(new SolidPaint(s_redColor)));
        return logo.EndSubList();
    }

    private static DisplayList DrawTimes(Func<DisplayListBuilder, SubListId> make, int times, out SubListId id)
    {
        var page = new DisplayListBuilder(s_page);
        id = make(page);
        for (int i = 0; i < times; i++)
        {
            page.DrawList(id, Matrix3x2.CreateTranslation(i * 10f, 0f));
        }

        return page.Build();
    }

    private static SvgSharedContent Counted(SvgDefinitions definitions, params DisplayList[] pages)
    {
        var shared = new SvgSharedContent(definitions);
        foreach (DisplayList page in pages)
        {
            shared.CountPage(page);
        }

        return shared;
    }

    // The whole document: the definitions and then the body, in a root that declares the XLink namespace as the root writer does for Svg11.
    private static string Emit(DisplayList page, SvgProfile profile = SvgProfile.Svg11, SvgDefinitions? definitions = null, SvgSharedContent? shared = null, bool share = true)
    {
        definitions ??= new SvgDefinitions();
        if (share)
        {
            shared ??= Counted(definitions, page);
        }

        var body = new SvgPageBuffer();
        new SvgPageEmitter(body, definitions, accessibility: false, profile: profile, sharedContent: share ? shared : null).EmitPage(page);
        using var text = new StringWriter();
        using (var writer = new SvgXmlWriter(text, writeDeclaration: false))
        {
            _ = writer.StartElement("svg", "http://www.w3.org/2000/svg").Attribute("xmlns:xlink", "http://www.w3.org/1999/xlink");
            definitions.WriteTo(writer);
            body.ReplayTo(writer);
            _ = writer.EndElement();
            writer.Finish();
        }

        return text.ToString();
    }

    private static string Inner(string svg)
    {
        const string Open = "<svg xmlns=\"http://www.w3.org/2000/svg\" xmlns:xlink=\"http://www.w3.org/1999/xlink\">";
        if (svg == Open[..^1] + " />")
        {
            return string.Empty;
        }

        Assert.StartsWith(Open, svg);
        Assert.EndsWith("</svg>", svg);
        return svg[Open.Length..^"</svg>".Length];
    }

    // ------------------------------------------------------------------ counting (FR-SVG-033)

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_CountsEveryDrawListCommandOfAPage()
    {
        var builder = new DisplayListBuilder(s_page);
        SubListId often = RedLogo(builder);
        SubListId once = RedLogo(builder);
        builder.DrawList(often);
        builder.DrawList(often, Matrix3x2.CreateTranslation(50f, 0f));
        builder.DrawList(once);
        builder.DrawList(often, Matrix3x2.CreateTranslation(100f, 0f));
        DisplayList page = builder.Build();

        SvgSharedContent shared = Counted(new SvgDefinitions(), page);

        // Equal content, but the builder interns resources, not sub-lists: two sub-lists.
        Assert.AreEqual(new SvgSubListUse(3, HasIdentity: false, IsShared: true), shared.GetUse(page, often));
        Assert.AreEqual(new SvgSubListUse(1, HasIdentity: false, IsShared: false), shared.GetUse(page, once));
        Assert.AreEqual(2, shared.SubListCount);
        Assert.AreEqual(1, shared.PageCount);
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_APageCountedTwice_DrawsItsSubListsTwice()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 1, out SubListId logo);

        SvgSharedContent shared = Counted(new SvgDefinitions(), page, page);

        Assert.AreEqual(new SvgSubListUse(2, false, true), shared.GetUse(page, logo));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_ASubListThatWasNotCounted_IsNotShared()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 3, out SubListId logo);

        Assert.AreEqual(default, new SvgSharedContent(new SvgDefinitions()).GetUse(page, logo));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_ElementMarkersTagsAndTheirParents_AreNeverShared()
    {
        var builder = new DisplayListBuilder(s_page);
        SubListId marked = RedLogo(builder, static logo =>
        {
            logo.BeginElement("slide:1/shape:2");
            logo.EndElement();
        });
        DisplayListBuilder taggedBuilder = builder.BeginSubList();
        taggedBuilder.BeginTag(builder.AddTag(new StructureTag(StructureRole.Sect)));
        taggedBuilder.FillPath(builder.AddPath(Rect(10f, 10f, 30f, 20f)), builder.AddPaint(new SolidPaint(s_redColor)));
        taggedBuilder.EndTag();
        SubListId tagged = taggedBuilder.EndSubList();
        builder.DrawList(marked);
        builder.DrawList(marked);
        builder.DrawList(tagged);
        builder.DrawList(tagged);
        DisplayList page = builder.Build();

        SvgSharedContent shared = Counted(new SvgDefinitions(), page);

        Assert.AreEqual(new SvgSubListUse(2, HasIdentity: true, IsShared: false), shared.GetUse(page, marked));
        Assert.AreEqual(new SvgSubListUse(2, HasIdentity: true, IsShared: false), shared.GetUse(page, tagged));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_ASharedParentCountsItsChildOnce_AnInlinedParentOncePerUse()
    {
        // inner is drawn twice by outer; outer is drawn three times by the page: outer is written once, so inner is used twice in all.
        var builder = new DisplayListBuilder(s_page);
        SubListId inner = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(inner);
        outerBuilder.DrawList(inner, Matrix3x2.CreateTranslation(5f, 0f));
        SubListId outer = outerBuilder.EndSubList();
        for (int i = 0; i < 3; i++)
        {
            builder.DrawList(outer, Matrix3x2.CreateTranslation(i * 10f, 0f));
        }

        DisplayList page = builder.Build();
        SvgSharedContent shared = Counted(new SvgDefinitions(), page);

        Assert.AreEqual(new SvgSubListUse(3, false, true), shared.GetUse(page, outer));
        Assert.AreEqual(new SvgSubListUse(2, false, true), shared.GetUse(page, inner));

        // outer drawn once is inlined, so inner is written once for each of its two commands: still two uses, and shared.
        var single = new DisplayListBuilder(s_page);
        SubListId inner2 = RedLogo(single);
        DisplayListBuilder outer2Builder = single.BeginSubList();
        outer2Builder.DrawList(inner2);
        outer2Builder.DrawList(inner2, Matrix3x2.CreateTranslation(5f, 0f));
        SubListId outer2 = outer2Builder.EndSubList();
        single.DrawList(outer2);
        DisplayList onePage = single.Build();
        SvgSharedContent oneShared = Counted(new SvgDefinitions(), onePage);

        Assert.AreEqual(new SvgSubListUse(1, false, false), oneShared.GetUse(onePage, outer2));
        Assert.AreEqual(new SvgSubListUse(2, false, true), oneShared.GetUse(onePage, inner2));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_AChildDrawnOnceBySharedParent_IsInlinedIntoIt_ButSharedWhenAnInlinedParentIsDrawnTwice()
    {
        var builder = new DisplayListBuilder(s_page);
        SubListId inner = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(inner);
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        builder.DrawList(outer, Matrix3x2.CreateTranslation(10f, 0f));
        DisplayList page = builder.Build();

        SvgSharedContent shared = Counted(new SvgDefinitions(), page);

        Assert.IsTrue(shared.GetUse(page, outer).IsShared);
        Assert.AreEqual(new SvgSubListUse(1, false, false), shared.GetUse(page, inner));

        // With a tag in outer, outer is inlined twice and so inner is written twice.
        var tagged = new DisplayListBuilder(s_page);
        SubListId inner2 = RedLogo(tagged);
        DisplayListBuilder outer2Builder = tagged.BeginSubList();
        outer2Builder.BeginTag(tagged.AddTag(new StructureTag(StructureRole.Sect)));
        outer2Builder.DrawList(inner2);
        outer2Builder.EndTag();
        SubListId outer2 = outer2Builder.EndSubList();
        tagged.DrawList(outer2);
        tagged.DrawList(outer2, Matrix3x2.CreateTranslation(10f, 0f));
        DisplayList taggedPage = tagged.Build();
        SvgSharedContent taggedShared = Counted(new SvgDefinitions(), taggedPage);

        Assert.AreEqual(new SvgSubListUse(2, true, false), taggedShared.GetUse(taggedPage, outer2));
        Assert.AreEqual(new SvgSubListUse(2, false, true), taggedShared.GetUse(taggedPage, inner2));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void Counter_IdentifiesSubListsByTheKeyFunction_AcrossPages()
    {
        DisplayList first = DrawTimes(static b => RedLogo(b), 1, out SubListId firstId);
        DisplayList second = DrawTimes(static b => RedLogo(b), 1, out SubListId secondId);
        var byInstance = new SvgSharedContent(new SvgDefinitions());
        byInstance.CountPage(first);
        byInstance.CountPage(second);
        var byContent = new SvgSharedContent(new SvgDefinitions(), static (page, id) => page.Resources.SubLists[id].CommandCount);
        byContent.CountPage(first);
        byContent.CountPage(second);

        Assert.IsFalse(byInstance.GetUse(first, firstId).IsShared);
        Assert.AreEqual(new SvgSubListUse(2, false, true), byContent.GetUse(first, firstId));
        Assert.AreEqual(new SvgSubListUse(2, false, true), byContent.GetUse(second, secondId));
        Assert.AreEqual(1, byContent.SubListCount);
    }

    [TestMethod]
    public void Counter_Validates_AndHonorsCancellation()
    {
        var shared = new SvgSharedContent(new SvgDefinitions());
        DisplayList page = DrawTimes(static b => RedLogo(b), 1, out _);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SvgSharedContent(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => shared.CountPage(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => shared.GetUse(null!, new SubListId(0)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => shared.TryUse(page, new SubListId(0), null!, out _));
        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        _ = Assert.ThrowsExactly<OperationCanceledException>(() => shared.CountPage(page, canceled.Token));
    }

    // ------------------------------------------------------------------ the shared form (FR-SVG-033, SR-SVG-005)

    [TestMethod]
    [Requirement("FR-SVG-033")]
    [Requirement("SR-SVG-005")]
    public void ASubListDrawnTwice_IsDefinedOnce_AndDrawnWithUse()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 2, out _);

        string svg = Emit(page);

        Assert.AreEqual(
            "<defs><g id=\"sy1\">" + Red + "</g></defs><use xlink:href=\"#sy1\" /><g transform=\"matrix(1 0 0 1 10 0)\"><use xlink:href=\"#sy1\" /></g>",
            Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void UnderSvg2_UseHasHref_WithoutXlink()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 2, out _);

        string svg = Emit(page, SvgProfile.Svg2);

        Assert.AreEqual(
            "<defs><g id=\"sy1\">" + Red + "</g></defs><use href=\"#sy1\" /><g transform=\"matrix(1 0 0 1 10 0)\"><use href=\"#sy1\" /></g>",
            Inner(svg));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void TheIdPrefix_IsPartOfTheDefinitionIdAndTheReference()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 2, out _);

        string svg = Emit(page, definitions: new SvgDefinitions("deck-"));

        Assert.Contains("<g id=\"deck-sy1\">", svg);
        Assert.Contains("<use xlink:href=\"#deck-sy1\" />", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void ASubListDrawnOnce_IsInlined_InTheGroupOfItsMatrix()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 1, out _);
        var offset = new DisplayListBuilder(s_page);
        SubListId id = RedLogo(offset);
        offset.DrawList(id, Matrix3x2.CreateTranslation(7f, 8f));

        // Drawn once with the identity matrix (the first command of DrawTimes is translated by 0): no group at all.
        Assert.AreEqual(Red, Inner(Emit(page)));
        Assert.AreEqual("<g transform=\"matrix(1 0 0 1 7 8)\">" + Red + "</g>", Inner(Emit(offset.Build())));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void WithoutSharedContent_EverySubListIsInlined()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 2, out _);

        Assert.AreEqual(Red + "<g transform=\"matrix(1 0 0 1 10 0)\">" + Red + "</g>", Inner(Emit(page, share: false)));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    [Requirement("FR-SVG-015")]
    [Requirement("FR-SVG-016")]
    public void ASubListWithAShapeMarker_IsInlinedEachTime_WithItsOwnIdThatIsSuffixed()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b, static logo =>
        {
            logo.BeginElement("slide:1/shape:2");
            logo.EndElement();
        }), 2, out _);

        string svg = Emit(page);

        Assert.AreEqual(
            "<g id=\"s1-2\" data-ref=\"slide:1/shape:2\" />" + Red + "<g transform=\"matrix(1 0 0 1 10 0)\"><g id=\"s1-2-2\" data-ref=\"slide:1/shape:2\" />" + Red + "</g>",
            Inner(svg));
        Assert.DoesNotContain("<use", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void TheMatrixIsFoldedWithTheTransformsAroundTheDrawList()
    {
        var builder = new DisplayListBuilder(s_page);
        SubListId id = RedLogo(builder);
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.DrawList(id, Matrix3x2.CreateTranslation(5f, 5f));
        builder.DrawList(id, Matrix3x2.CreateTranslation(0f, 20f));
        builder.PopTransform();

        // A point goes through the matrix of the command first and then through the scale: (x, y) -> (2x + 10, 2y + 10) and (2x, 2y + 40).
        Assert.AreEqual(
            "<defs><g id=\"sy1\">" + Red + "</g></defs>"
            + "<g transform=\"matrix(2 0 0 2 10 10)\"><use xlink:href=\"#sy1\" /></g>"
            + "<g transform=\"matrix(2 0 0 2 0 40)\"><use xlink:href=\"#sy1\" /></g>",
            Inner(Emit(builder.Build())));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void ASharedSubListThatDrawsNothing_WritesNoDefinitionAndNoUse()
    {
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder empty = builder.BeginSubList();
        empty.FillPath(builder.AddPath(Rect(0f, 0f, 5f, 5f)), builder.AddPaint(new SolidPaint(new ColorF(1f, 0f, 0f, 0f))));
        SubListId id = empty.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id, Matrix3x2.CreateTranslation(10f, 0f));

        Assert.AreEqual(string.Empty, Inner(Emit(builder.Build())));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void ANestedSharedSubList_IsDefinedBeforeTheOneThatUsesIt()
    {
        var builder = new DisplayListBuilder(s_page);
        SubListId inner = RedLogo(builder);
        DisplayListBuilder outerBuilder = builder.BeginSubList();
        outerBuilder.DrawList(inner);
        outerBuilder.DrawList(inner, Matrix3x2.CreateTranslation(50f, 0f));
        SubListId outer = outerBuilder.EndSubList();
        builder.DrawList(outer);
        builder.DrawList(outer, Matrix3x2.CreateTranslation(0f, 40f));

        Assert.AreEqual(
            "<defs><g id=\"sy1\">" + Red + "</g>"
            + "<g id=\"sy2\"><use xlink:href=\"#sy1\" /><g transform=\"matrix(1 0 0 1 50 0)\"><use xlink:href=\"#sy1\" /></g></g></defs>"
            + "<use xlink:href=\"#sy2\" /><g transform=\"matrix(1 0 0 1 0 40)\"><use xlink:href=\"#sy2\" /></g>",
            Inner(Emit(builder.Build())));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    [Requirement("FR-SVG-032")]
    public void TheDefinitionsOfTheContent_AreSharedWithTheDocument()
    {
        var builder = new DisplayListBuilder(s_page);
        var gradient = new LinearGradientPaint(new PointF(0f, 0f), new PointF(40f, 0f), GradientStops.Create([new GradientStop(0f, s_redColor), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]));
        DisplayListBuilder logo = builder.BeginSubList();
        logo.PushClip(builder.AddPath(Rect(0f, 0f, 40f, 30f)));
        logo.FillPath(builder.AddPath(Rect(10f, 10f, 30f, 20f)), builder.AddPaint(gradient));
        logo.PopClip();
        SubListId id = logo.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id, Matrix3x2.CreateTranslation(60f, 0f));
        builder.FillPath(builder.AddPath(Rect(0f, 60f, 40f, 30f)), builder.AddPaint(gradient));

        var document = XDocument.Parse(Emit(builder.Build()));
        XElement defs = document.Root!.Elements().First();

        // The gradient of the content and of the page is one definition and so is the clip path, both written (in order of first use) before the sub-list that uses them.
        Assert.AreEqual(1, defs.Descendants().Count(static e => e.Name.LocalName == "linearGradient"));
        Assert.AreEqual(1, defs.Descendants().Count(static e => e.Name.LocalName == "clipPath"));
        string[] order = [.. defs.Elements().Select(static e => (string?)e.Attribute("id")).OfType<string>()];
        CollectionAssert.AreEqual(s_definitionOrder, order);
        Assert.AreEqual(2, document.Root.Elements().Count(static e => e.Name.LocalName == "use" || e.Elements().Any(static c => c.Name.LocalName == "use")));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    [Requirement("FR-SVG-004")]
    public void TwoEmissions_AreByteIdentical()
    {
        DisplayList page = DrawTimes(static b => RedLogo(b), 3, out _);

        Assert.AreEqual(Emit(page), Emit(page));
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void ASubListSharedByTwoPages_IsDefinedOnce_AndUsedByBoth()
    {
        DisplayList first = DrawTimes(static b => RedLogo(b), 1, out _);
        DisplayList second = DrawTimes(static b => RedLogo(b), 1, out _);
        var definitions = new SvgDefinitions();
        var shared = new SvgSharedContent(definitions, static (page, id) => page.Resources.SubLists[id].CommandCount);
        shared.CountPage(first);
        shared.CountPage(second);

        string one = Emit(first, definitions: definitions, shared: shared);
        string two = Emit(second, definitions: definitions, shared: shared);

        Assert.AreEqual("<defs><g id=\"sy1\">" + Red + "</g></defs><use xlink:href=\"#sy1\" />", Inner(one));
        Assert.AreEqual("<defs><g id=\"sy1\">" + Red + "</g></defs><use xlink:href=\"#sy1\" />", Inner(two));
        Assert.AreEqual(1, definitions.Count);
    }

    [TestMethod]
    [Requirement("FR-SVG-033")]
    public void AnEmitterWithoutAStyleThatTheContentNeeds_StillNamesTheStory()
    {
        // Content of a later story fails inside the definition with the same message as on the page.
        var builder = new DisplayListBuilder(s_page);
        DisplayListBuilder logo = builder.BeginSubList();
        logo.PushLayer(new PowerSharp.Graphics.Layers.LayerParams(0.5f, composite: PowerSharp.Graphics.Layers.CompositeOperator.Xor));
        logo.FillPath(builder.AddPath(Rect(10f, 10f, 30f, 20f)), builder.AddPaint(new SolidPaint(s_redColor)));
        logo.PopLayer();
        SubListId id = logo.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id);

        NotSupportedException exception = Assert.ThrowsExactly<NotSupportedException>(() => Emit(builder.Build()));

        Assert.Contains("T25.06.03", exception.Message);
    }
}
