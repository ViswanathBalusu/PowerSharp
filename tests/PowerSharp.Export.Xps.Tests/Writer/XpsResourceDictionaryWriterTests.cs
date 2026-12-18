// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Xps.Tests.Writer;

/// <summary>
/// Tests of the resource dictionaries (T28.04.05, FR-XPS-029, FR-XPS-047): the keys and references, the brushes that a page uses more than once as <c>FixedPage.Resources</c> with
/// <c>B&lt;n&gt;</c> keys in order of first use, and the sub-lists that the document draws more than once as <c>VisualBrush</c> entries of the shared remote dictionary, painted on rectangles.
/// </summary>
/// <remarks>
/// The expected markup is worked out by hand: a brush is written once when it is used twice or more and referenced as <c>{StaticResource B1}</c>; the rectangle of a shared sub-list is the bounds
/// of what it draws grown by <see cref="XpsSharedContent.Margin"/> (a 3 x 4 rectangle at the origin gives <c>-2,-2,7,8</c>). Visual identity of the output with and without reuse needs a conformance
/// consumer (spec 28 open question 6) and is not tested here; the tests compare the structure instead.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class XpsResourceDictionaryWriterTests
{
    private const string DictionaryPart = "/Documents/1/Resources/Dictionaries/Shared.dict";

    private static LinearGradientPaint Horizontal()
    {
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(100f, 0f), XpsTestMarkup.RedBlue());
    }

    private static LinearGradientPaint Vertical()
    {
        return new LinearGradientPaint(new PointF(0f, 0f), new PointF(0f, 100f), XpsTestMarkup.RedBlue());
    }

    private static string Square(int column)
    {
        int x = column * 20;
        return "F1 M " + x + ",0 L " + (x + 10) + ",0 L " + (x + 10) + ",10 L " + x + ",10 Z";
    }

    private static void FillSquare(DisplayListBuilder builder, int column, Paint paint)
    {
        XpsTestMarkup.Fill(builder, XpsTestMarkup.Rectangle(column * 20f, 0f, 10f, 10f), paint);
    }

    private static SubListId RedSquareTile(DisplayListBuilder builder)
    {
        DisplayListBuilder tile = builder.BeginSubList();
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Red));
        return tile.EndSubList();
    }

    private static string Keyed(string brush, string key)
    {
        int open = brush.IndexOf('[', StringComparison.Ordinal);

        return brush[..(open + 1)] + "Key=" + key + ";" + brush[(open + 1)..];
    }

    private static string DictionaryTree(XpsSharedContent shared)
    {
        using var stream = new MemoryStream();
        shared.WriteTo(stream);
        return XpsTestMarkup.Tree(XDocument.Parse(Encoding.UTF8.GetString(stream.ToArray())).Root!);
    }

    // ------------------------------------------------------------------ names

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void TheKeyNamespace_FollowsTheVariant()
    {
        Assert.AreEqual("http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key", XpsResourceDictionaryWriter.KeyNamespace(XpsVariant.MsXps));
        Assert.AreEqual("http://schemas.openxps.org/oxps/v1.0/resourcedictionary-key", XpsResourceDictionaryWriter.KeyNamespace(XpsVariant.OpenXps));
    }

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void AReference_IsAStaticResource_AndKeysCountFromOne()
    {
        Assert.AreEqual("{StaticResource B1}", XpsResourceDictionaryWriter.FormatReference("B1"));
        Assert.AreEqual("B3", XpsResourceDictionaryWriter.FormatKey(XpsResourceDictionaryWriter.PageKeyPrefix, 3));
        Assert.AreEqual("S12", XpsResourceDictionaryWriter.FormatKey(XpsResourceDictionaryWriter.SharedKeyPrefix, 12));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => XpsResourceDictionaryWriter.FormatKey("B", 0));
    }

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void ABrushReference_HasNoElement()
    {
        var reference = new XpsBrushReference("B7");

        Assert.AreEqual("{StaticResource B7}", reference.ReferenceValue);
        Assert.AreEqual("B7", reference.Key);
        Assert.ThrowsExactly<InvalidOperationException>(() => reference.Write(null!, string.Empty));
        Assert.ThrowsExactly<ArgumentException>(() => new XpsBrushReference("a b"));
    }

    // ------------------------------------------------------------------ the scan of a page

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void TheBrushesUsedMoreThanOnce_GetKeysInTheOrderOfTheirFirstUse()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        SubListId tile = RedSquareTile(builder);
        var pattern = PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 4f, 4f));
        FillSquare(builder, 0, Vertical());
        FillSquare(builder, 1, Horizontal());
        FillSquare(builder, 2, pattern);
        FillSquare(builder, 3, Horizontal());
        FillSquare(builder, 4, pattern);
        FillSquare(builder, 5, new SolidPaint(XpsTestMarkup.Red));
        FillSquare(builder, 6, new RectGradientPaint(new RectangleF(1f, 1f, 2f, 2f), new RectangleF(0f, 0f, 4f, 4f), XpsTestMarkup.RedBlue()));

        var resources = XpsPageBrushResources.Scan(builder.Build(), XpsVariant.MsXps);

        // The vertical gradient is used once; the horizontal one is shared from its second fill and comes first, then the pattern. Solid colors and rectangle gradients are no resources.
        Assert.AreEqual(2, resources.Count);
        Assert.AreEqual(Horizontal(), resources.Brushes[0]);
        Assert.AreEqual(pattern, resources.Brushes[1]);
        Assert.IsTrue(resources.TryGetKey(Horizontal(), out string key));
        Assert.AreEqual("B1", key);
        Assert.IsTrue(resources.TryGetKey(pattern, out key));
        Assert.AreEqual("B2", key);
        Assert.IsFalse(resources.TryGetKey(Vertical(), out _));
        Assert.IsFalse(resources.TryGetKey(new SolidPaint(XpsTestMarkup.Red), out _));
    }

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void EachUseOfASubList_CountsItsBrushes()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder inner = builder.BeginSubList();
        XpsTestMarkup.Fill(inner, XpsTestMarkup.Rectangle(0f, 0f, 5f, 5f), Horizontal());
        SubListId id = inner.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id, Matrix3x2.CreateTranslation(20f, 0f));

        var resources = XpsPageBrushResources.Scan(builder.Build(), XpsVariant.MsXps);

        Assert.AreEqual(1, resources.Count);
        Assert.IsTrue(resources.TryGetKey(Horizontal(), out _));
    }

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void APageWithoutRepeatedBrushes_HasNoResources()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        FillSquare(builder, 0, Horizontal());
        FillSquare(builder, 1, Vertical());

        XDocument page = XpsTestMarkup.Emit(builder.Build(), resources: XpsPageBrushResources.Scan(builder.Build(), XpsVariant.MsXps));

        Assert.AreEqual(string.Empty, XpsTestMarkup.Resources(page));
        Assert.AreEqual(1, page.Root!.Elements().Count());
    }

    // ------------------------------------------------------------------ FixedPage.Resources

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void ASharedBrush_IsWrittenOnceBeforeTheRootCanvas_AndReferencedByEveryUse()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        SubListId tile = RedSquareTile(builder);
        var pattern = PatternPaint.FromSubList(tile, new RectangleF(0f, 0f, 4f, 4f));
        FillSquare(builder, 0, Vertical());
        FillSquare(builder, 1, Horizontal());
        FillSquare(builder, 2, pattern);
        FillSquare(builder, 3, Horizontal());
        FillSquare(builder, 4, pattern);
        DisplayList display = builder.Build();

        XDocument page = XpsTestMarkup.Emit(display, resources: XpsPageBrushResources.Scan(display, XpsVariant.MsXps));

        // The property element is the first child of the page, as the schema has it.
        Assert.AreEqual("FixedPage.Resources", page.Root!.Elements().First().Name.LocalName);
        Assert.AreEqual(
            "FixedPage.Resources(ResourceDictionary("
            + Keyed(XpsTestMarkup.RedBlueBrush("0,0", "100,0"), "B1")
            + "VisualBrush[Key=B2;Viewbox=0,0,4,4;Viewport=0,0,4,4;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=Tile]"
            + "(VisualBrush.Visual(Canvas(Path[Data=F1 M 0,0 L 2,0 L 2,2 L 0,2 Z;Fill=#FF0000])))))",
            XpsTestMarkup.Resources(page));
        Assert.AreEqual(
            "Path[Data=" + Square(0) + "](Path.Fill(" + XpsTestMarkup.RedBlueBrush("0,0", "0,100") + "))"
            + "Path[Data=" + Square(1) + ";Fill={StaticResource B1}]"
            + "Path[Data=" + Square(2) + ";Fill={StaticResource B2}]"
            + "Path[Data=" + Square(3) + ";Fill={StaticResource B1}]"
            + "Path[Data=" + Square(4) + ";Fill={StaticResource B2}]",
            XpsTestMarkup.Content(page));
    }

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void TheDictionaryDeclaresTheKeyNamespaceOfTheVariant()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        FillSquare(builder, 0, Horizontal());
        FillSquare(builder, 1, Horizontal());
        DisplayList display = builder.Build();

        foreach ((XpsVariant variant, string key) in new[]
        {
            (XpsVariant.MsXps, "http://schemas.microsoft.com/xps/2005/06/resourcedictionary-key"),
            (XpsVariant.OpenXps, "http://schemas.openxps.org/oxps/v1.0/resourcedictionary-key"),
        })
        {
            XDocument page = XpsTestMarkup.Emit(display, resources: XpsPageBrushResources.Scan(display, variant), variant: variant);
            XElement dictionary = page.Root!.Descendants().Single(static e => e.Name.LocalName == "ResourceDictionary");

            Assert.AreEqual(key, dictionary.Attribute(XNamespace.Xmlns + "x")!.Value);
            Assert.AreEqual(key, dictionary.Elements().Single().Attributes().First(static a => a.Name.LocalName == "Key").Name.NamespaceName);
        }
    }

    [TestMethod]
    [Requirement("FR-XPS-047")]
    public void AStrokeWithASharedBrush_ReferencesItAsItsStrokeAttribute()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        FillSquare(builder, 0, Horizontal());
        builder.StrokePath(builder.AddPath(XpsTestMarkup.Rectangle(0f, 0f, 10f, 10f)), builder.AddStroke(new StrokeStyle(2f)), builder.AddPaint(Horizontal()));
        DisplayList display = builder.Build();

        XDocument page = XpsTestMarkup.Emit(display, resources: XpsPageBrushResources.Scan(display, XpsVariant.MsXps));

        XElement stroke = page.Root!.Elements().Last().Elements().Last();
        Assert.AreEqual("{StaticResource B1}", (string?)stroke.Attribute("Stroke"));
        Assert.AreEqual("2", (string?)stroke.Attribute("StrokeThickness"));
        Assert.IsFalse(stroke.HasElements);
    }

    // ------------------------------------------------------------------ the shared remote dictionary

    private static (DisplayListBuilder Builder, SubListId Id) TwoUses()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 3f, 4f), new SolidPaint(XpsTestMarkup.Red));
        SubListId id = tile.EndSubList();
        builder.DrawList(id, Matrix3x2.CreateTranslation(5f, 6f));
        builder.DrawList(id, Matrix3x2.CreateTranslation(50f, 60f));
        return (builder, id);
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListUsedTwice_IsARectangleFilledWithTheVisualBrushOfTheSharedDictionary()
    {
        (DisplayListBuilder builder, _) = TwoUses();
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(display);

        XDocument page = XpsTestMarkup.Emit(display, shared: shared);

        Assert.AreEqual("FixedPage.Resources(ResourceDictionary[Source=" + DictionaryPart + "])", XpsTestMarkup.Resources(page));
        Assert.AreEqual(
            "Canvas[RenderTransform=1,0,0,1,5,6](Path[Data=F1 M -2,-2 L 5,-2 L 5,6 L -2,6 Z;Fill={StaticResource S1}])"
            + "Canvas[RenderTransform=1,0,0,1,50,60](Path[Data=F1 M -2,-2 L 5,-2 L 5,6 L -2,6 Z;Fill={StaticResource S1}])",
            XpsTestMarkup.Content(page));
        Assert.AreEqual(1, shared.EntryCount);
        Assert.AreEqual(
            "ResourceDictionary(VisualBrush[Key=S1;Viewbox=-2,-2,7,8;Viewport=-2,-2,7,8;ViewboxUnits=Absolute;ViewportUnits=Absolute;TileMode=None]"
            + "(VisualBrush.Visual(Canvas(Path[Data=F1 M 0,0 L 3,0 L 3,4 L 0,4 Z;Fill=#FF0000]))))",
            DictionaryTree(shared));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void TheDictionaryPart_IsAResourceDictionaryInTheNamespaceOfTheVariant()
    {
        (DisplayListBuilder builder, _) = TwoUses();
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.OpenXps, DictionaryPart);
        shared.CountUses(display);
        _ = XpsTestMarkup.Emit(display, shared: shared, variant: XpsVariant.OpenXps);

        using var stream = new MemoryStream();
        shared.WriteTo(stream);
        string text = Encoding.UTF8.GetString(stream.ToArray());

        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<ResourceDictionary xmlns=\"http://schemas.openxps.org/oxps/v1.0\" xmlns:x=\"http://schemas.openxps.org/oxps/v1.0/resourcedictionary-key\">", text);
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListUsedOnce_IsInlined_AndTheDictionaryIsNotNamed()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 3f, 4f), new SolidPaint(XpsTestMarkup.Red));
        builder.DrawList(tile.EndSubList(), Matrix3x2.CreateTranslation(5f, 6f));
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(display);

        XDocument page = XpsTestMarkup.Emit(display, shared: shared);

        Assert.IsFalse(shared.UsesSharedContent(display));
        Assert.AreEqual(string.Empty, XpsTestMarkup.Resources(page));
        Assert.AreEqual("Canvas[RenderTransform=1,0,0,1,5,6](Path[Data=F1 M 0,0 L 3,0 L 3,4 L 0,4 Z;Fill=#FF0000])", XpsTestMarkup.Content(page));
        Assert.AreEqual(0, shared.EntryCount);
        Assert.IsFalse(shared.HasPart);
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void TheEntriesAreKeyedInTheOrderOfFirstUse_AndAnEntryIsMadeOnce()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder first = builder.BeginSubList();
        XpsTestMarkup.Fill(first, XpsTestMarkup.Rectangle(0f, 0f, 1f, 1f), new SolidPaint(XpsTestMarkup.Red));
        SubListId a = first.EndSubList();
        DisplayListBuilder second = builder.BeginSubList();
        XpsTestMarkup.Fill(second, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Blue));
        SubListId b = second.EndSubList();
        builder.DrawList(b);
        builder.DrawList(a);
        builder.DrawList(a);
        builder.DrawList(b);
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(display);

        XDocument page = XpsTestMarkup.Emit(display, shared: shared);

        // b is drawn first, so it is S1; a is S2. Four uses make two entries.
        Assert.AreEqual(
            "Path[Data=F1 M -2,-2 L 4,-2 L 4,4 L -2,4 Z;Fill={StaticResource S1}]"
            + "Path[Data=F1 M -2,-2 L 3,-2 L 3,3 L -2,3 Z;Fill={StaticResource S2}]"
            + "Path[Data=F1 M -2,-2 L 3,-2 L 3,3 L -2,3 Z;Fill={StaticResource S2}]"
            + "Path[Data=F1 M -2,-2 L 4,-2 L 4,4 L -2,4 Z;Fill={StaticResource S1}]",
            XpsTestMarkup.Content(page));
        Assert.AreEqual(2, shared.EntryCount);
        Assert.StartsWith("ResourceDictionary(VisualBrush[Key=S1;Viewbox=-2,-2,6,6;", DictionaryTree(shared));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void AnIdentityAcrossPages_MakesASubListOfTwoPagesOneEntry()
    {
        DisplayList OnePage(out SubListId id)
        {
            DisplayListBuilder builder = XpsTestMarkup.Builder();
            DisplayListBuilder tile = builder.BeginSubList();
            XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 3f, 4f), new SolidPaint(XpsTestMarkup.Red));
            id = tile.EndSubList();
            builder.DrawList(id);
            return builder.Build();
        }

        DisplayList page1 = OnePage(out _);
        DisplayList page2 = OnePage(out _);
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart, static (_, _) => "master");
        shared.CountUses(page1);
        shared.CountUses(page2);

        string first = XpsTestMarkup.Content(XpsTestMarkup.Emit(page1, shared: shared));
        string second = XpsTestMarkup.Content(XpsTestMarkup.Emit(page2, shared: shared));

        Assert.AreEqual("Path[Data=F1 M -2,-2 L 5,-2 L 5,6 L -2,6 Z;Fill={StaticResource S1}]", first);
        Assert.AreEqual(first, second);
        Assert.AreEqual(1, shared.EntryCount);
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void WithoutAnIdentity_ASubListIsCountedPerDisplayList()
    {
        DisplayList OnePage()
        {
            DisplayListBuilder builder = XpsTestMarkup.Builder();
            DisplayListBuilder tile = builder.BeginSubList();
            XpsTestMarkup.Fill(tile, XpsTestMarkup.Rectangle(0f, 0f, 3f, 4f), new SolidPaint(XpsTestMarkup.Red));
            builder.DrawList(tile.EndSubList());
            return builder.Build();
        }

        DisplayList page1 = OnePage();
        DisplayList page2 = OnePage();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(page1);
        shared.CountUses(page2);

        Assert.IsFalse(shared.UsesSharedContent(page1));
        Assert.IsFalse(shared.UsesSharedContent(page2));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASharedSubListThatDrawsNothing_DrawsNothing_AndHasNoPart()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushTransform(Matrix3x2.CreateScale(2f));
        tile.PopTransform();
        SubListId id = tile.EndSubList();
        builder.DrawList(id);
        builder.DrawList(id);
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(display);

        XDocument page = XpsTestMarkup.Emit(display, shared: shared);

        Assert.AreEqual(string.Empty, XpsTestMarkup.Content(page));
        Assert.IsFalse(shared.HasPart);
        Assert.ThrowsExactly<InvalidOperationException>(() => shared.WriteTo(new MemoryStream()));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void TheCountsAreFinalOnceAnEntryExists()
    {
        (DisplayListBuilder builder, _) = TwoUses();
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(display);
        _ = XpsTestMarkup.Emit(display, shared: shared);

        Assert.ThrowsExactly<InvalidOperationException>(() => shared.CountUses(display));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    [Requirement("FR-XPS-016")]
    public void ThePageRelatesToTheRemoteDictionary()
    {
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);

        Assert.AreEqual(1, XpsRelationships.ForPage(XpsVariant.MsXps, 1, [shared.PartName]).Count);
        Assert.AreEqual(DictionaryPart, shared.PartName);
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ThePartNameIsADictionaryPart()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new XpsSharedContent(XpsVariant.MsXps, "/Documents/1/Resources/Images/a.png"));
        Assert.ThrowsExactly<ArgumentException>(() => new XpsSharedContent(XpsVariant.MsXps, "/Documents/1/Resources/Dictionaries/a.xml"));
        Assert.ThrowsExactly<ArgumentNullException>(() => new XpsSharedContent(XpsVariant.MsXps, null!));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    [Requirement("FR-XPS-047")]
    public void AGradientBrushAndASharedSubList_ShareTheFixedPageResources()
    {
        (DisplayListBuilder builder, _) = TwoUses();
        FillSquare(builder, 0, Horizontal());
        FillSquare(builder, 1, Horizontal());
        DisplayList display = builder.Build();
        using var shared = new XpsSharedContent(XpsVariant.MsXps, DictionaryPart);
        shared.CountUses(display);

        XDocument page = XpsTestMarkup.Emit(display, resources: XpsPageBrushResources.Scan(display, XpsVariant.MsXps), shared: shared);

        // One dictionary element: the Source of the remote dictionary and the local entry.
        Assert.AreEqual(
            "FixedPage.Resources(ResourceDictionary[Source=" + DictionaryPart + "](" + Keyed(XpsTestMarkup.RedBlueBrush("0,0", "100,0"), "B1") + "))",
            XpsTestMarkup.Resources(page));
    }

    // ------------------------------------------------------------------ the bounds of a sub-list

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void TheBounds_AreTheUnionOfWhatTheSubListDraws_UnderItsTransforms()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        ImageId image = builder.AddImage(ImageResource.CreateRaster(BlobId.Compute("b"u8), ImageFormat.Png, new Size2I(2, 2)));

        DisplayListBuilder inner = builder.BeginSubList();
        XpsTestMarkup.Fill(inner, XpsTestMarkup.Rectangle(0f, 0f, 2f, 2f), new SolidPaint(XpsTestMarkup.Red));
        SubListId innerId = inner.EndSubList();

        DisplayListBuilder outer = builder.BeginSubList();
        outer.PushTransform(Matrix3x2.CreateTranslation(1f, 1f));
        outer.DrawList(innerId, Matrix3x2.CreateScale(3f));
        outer.PopTransform();
        outer.DrawImage(image, Matrix3x2.CreateScale(10f, 20f) * Matrix3x2.CreateTranslation(-5f, -5f), new RectangleF(0f, 0f, 1f, 1f));
        SubListId outerId = outer.EndSubList();

        // The nested rectangle becomes (1, 1) to (7, 7); the image is the unit square scaled to 10 x 20 and moved by (-5, -5): (-5, -5) to (5, 15).
        RectangleF? bounds = XpsSubListBounds.Compute(builder.Build(), outerId);

        Assert.AreEqual(new RectangleF(-5f, -5f, 12f, 20f), bounds);
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void AHairline_ReachesOnePointPastItsPath()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.StrokePath(
            tile.AddPath(new PathBuilder().MoveTo(new Vector2(0f, 0f)).LineTo(new Vector2(10f, 0f)).ToPath()),
            tile.AddStroke(StrokeStyle.Hairline),
            tile.AddPaint(new SolidPaint(XpsTestMarkup.Red)));
        SubListId id = tile.EndSubList();

        Assert.AreEqual(new RectangleF(-1f, -1f, 12f, 2f), XpsSubListBounds.Compute(builder.Build(), id));
    }

    [TestMethod]
    [Requirement("FR-XPS-029")]
    public void ASubListThatDrawsNothing_HasNoBounds()
    {
        DisplayListBuilder builder = XpsTestMarkup.Builder();
        DisplayListBuilder tile = builder.BeginSubList();
        tile.PushTransform(Matrix3x2.CreateScale(2f));
        tile.PopTransform();
        SubListId id = tile.EndSubList();

        Assert.IsNull(XpsSubListBounds.Compute(builder.Build(), id));
    }
}
