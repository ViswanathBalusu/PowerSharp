// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Shapes;
using PowerSharp.Themes;
using static PowerSharp.Tests.Shapes.ShapeDeck;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Tests of the effective values of a picture (T14.08.01, spec 14 section 6.3): a picture placeholder on three levels, with the circle of the layout and a
/// missing transform, the outline and the effects through the placeholders and the style reference (T14.08.04), the groups that never inherit, the fallback of the frame with PS1415, and the cache.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-150")]
[Requirement("FR-IMG-151")]
[Requirement("FR-IMG-152")]
[Requirement("FR-IMG-153")]
public sealed class EffectivePictureTests
{
    private static readonly PresetGeometry s_rect = PresetGeometry.Create(PresetShape.Rectangle);
    private static readonly PresetGeometry s_circle = PresetGeometry.Create(PresetShape.Ellipse);
    private static readonly Uri s_link = new("https://example.com/a.png");

    private static ImageReference Image(ShapeDeck deck, byte content)
    {
        return new ImageReference(deck.Presentation.Blobs.Add(new byte[] { content }), "image/png", "/ppt/media/image1.png");
    }

    private static RelativeRect Crop(int left, int top, int right, int bottom)
    {
        return new RelativeRect(new Ratio(left), new Ratio(top), new Ratio(right), new Ratio(bottom));
    }

    private static EffectivePicture Resolve(PictureFrame picture, Shape? layout, Shape? master)
    {
        LevelProvider<Shape, Shape>[] chain = Chain(picture, layout, master);
        return new EffectivePictureResolver(new EffectiveFrameResolver(chain), new EffectiveGeometryResolver(chain)).Get(picture);
    }

    private static void AssertValue<T>(T expected, SourceLevel source, ModelNode? node, EffectiveValue<T> actual)
    {
        Assert.AreEqual(expected, actual.Value);
        Assert.AreEqual(source, actual.Source);
        Assert.AreSame(node, actual.SourceNode);
    }

    [TestMethod]
    public void PicturePlaceholder_TakesTheCircleFromTheLayout_AndTheFrameFromTheMaster()
    {
        var deck = new ShapeDeck();
        AutoShape master = Add(deck.Master, new AutoShape(), PlaceholderType.Picture, Full(10, 20, 300, 400), s_rect);
        AutoShape layout = Add(deck.Layout, new AutoShape(), PlaceholderType.Picture, null, s_circle);
        PictureFrame picture = Add(deck.Slide, new PictureFrame(), PlaceholderType.Picture);
        picture.Fill = new PictureFill(new Blip(Image(deck, 1)), Crop(1_000, 2_000, 3_000, 4_000), TileMode.Default);

        EffectivePicture effective = Resolve(picture, layout, master);

        AssertValue(s_circle, SourceLevel.Layout, layout, effective.Geometry);
        AssertValue(Frame(10, 20, 300, 400), SourceLevel.Master, master, effective.Transform);
        AssertValue(Image(deck, 1), SourceLevel.Declared, picture, effective.Image);
        AssertValue(null, SourceLevel.BuiltInDefault, null, effective.Link);
        AssertValue(Crop(1_000, 2_000, 3_000, 4_000), SourceLevel.Declared, picture, effective.Crop);
        AssertValue(TileMode.Default, SourceLevel.Declared, picture, effective.FillMode);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void OwnValues_WinOverThePlaceholders()
    {
        var deck = new ShapeDeck();
        AutoShape master = Add(deck.Master, new AutoShape(), PlaceholderType.Picture, Full(10, 20, 300, 400), s_circle);
        AutoShape layout = Add(deck.Layout, new AutoShape(), PlaceholderType.Picture, Full(11, 21, 301, 401), s_circle);
        PictureFrame picture = Add(deck.Slide, new PictureFrame(), PlaceholderType.Picture, Full(1, 2, 3, 4, 30), PresetGeometry.Create(PresetShape.Heart));

        EffectivePicture effective = Resolve(picture, layout, master);

        AssertValue(PresetGeometry.Create(PresetShape.Heart), SourceLevel.Declared, picture, effective.Geometry);
        AssertValue(Frame(1, 2, 3, 4, 30), SourceLevel.Declared, picture, effective.Transform);
    }

    [TestMethod]
    public void ImageCropAndFillMode_DoNotInherit()
    {
        // The placeholders are pictures with everything set; the picture on the slide has a frame and declares nothing else.
        var deck = new ShapeDeck();
        var fill = new PictureFill(new Blip(Image(deck, 1), s_link), Crop(1, 2, 3, 4), TileMode.Default);
        PictureFrame master = Add(deck.Master, new PictureFrame { Fill = fill }, PlaceholderType.Picture, Full(10, 20, 300, 400));
        PictureFrame layout = Add(deck.Layout, new PictureFrame { Fill = fill }, PlaceholderType.Picture, Full(10, 20, 300, 400));
        PictureFrame picture = Add(deck.Slide, new PictureFrame(), PlaceholderType.Picture);

        EffectivePicture effective = Resolve(picture, layout, master);

        AssertValue(null, SourceLevel.BuiltInDefault, null, effective.Image);
        AssertValue(null, SourceLevel.BuiltInDefault, null, effective.Link);
        AssertValue(RelativeRect.None, SourceLevel.BuiltInDefault, null, effective.Crop);
        AssertValue(new StretchMode(RelativeRect.None), SourceLevel.BuiltInDefault, null, effective.FillMode);
        AssertValue(Frame(10, 20, 300, 400), SourceLevel.Layout, layout, effective.Transform);

        // The same through the model: a picture on the layout under one on the master.
        layout.Fill = new PictureFill(new Blip(link: s_link));
        AssertValue(null, SourceLevel.BuiltInDefault, null, layout.GetEffective().Image);
        AssertValue(s_link, SourceLevel.Declared, layout, layout.GetEffective().Link);
    }

    [TestMethod]
    public void OutlineAndEffects_ResolveThroughThreeLevels_AndTheStyleReference()
    {
        using var deck = Presentation.Create();
        SlideMaster master = deck.Masters[0];
        SlideLayout layout = master.Layouts.Single(static layout => layout.Name == "Blank");
        Slide slide = deck.Slides.Add(layout);
        var glow = new EffectList(Glow: new Glow(ColorSpec.FromSrgb(0, 0xFF, 0), Length.FromPoints(4)));
        // On a master, a picture placeholder inherits from the body placeholder (spec 07).
        AutoShape onMaster = master.Shapes.Shapes.OfType<AutoShape>().Single(static shape => shape.Placeholder?.Type == PlaceholderType.Body);
        onMaster.DeclaredTransform = Full(10, 20, 300, 400);
        onMaster.Format.Line = new LineProperties(width: Length.FromPoints(2), dash: LineDash.Preset(PresetLineDash.Dot));
        onMaster.Format.Effects = glow;
        AutoShape onLayout = Add(layout, new AutoShape(), PlaceholderType.Picture);
        onLayout.Format.Line = new LineProperties(width: Length.FromPoints(3));
        PictureFrame picture = Add(slide, new PictureFrame(), PlaceholderType.Picture);
        var accent = ColorSpec.FromSrgb(0x20, 0x40, 0x60);
        picture.Style = new ShapeStyleReference { Line = new StyleMatrixReference(2, accent), Effect = new StyleMatrixReference(1, accent) };

        EffectivePicture effective = picture.GetEffective();

        // The layout is nearer than the master; what neither declares comes from the style matrix of the theme, in the color of the reference.
        Assert.AreEqual((Length.FromPoints(3), SourceLevel.Layout), (effective.Outline.Width.Value, effective.Outline.Width.Source));
        Assert.AreEqual(SourceLevel.Master, effective.Outline.Dash.Source);
        Assert.AreEqual(SourceLevel.ShapeStyle, effective.Outline.Fill.Source);
        Assert.AreEqual(accent, ((SolidFill)effective.Outline.Fill.Value!).Color);
        AssertValue(glow, SourceLevel.Master, onMaster.Format, effective.Effects);
        AssertValue(Frame(10, 20, 300, 400), SourceLevel.Master, onMaster, effective.Transform);
        Assert.IsNull(picture.FormatOrNull, "Resolving creates no formatting object.");

        // An explicit absence is a declared value.
        picture.Format.Effects = EffectList.Empty;
        AssertValue(EffectList.Empty, SourceLevel.Declared, picture.Format, picture.GetEffective().Effects);
    }

    [TestMethod]
    public void AStyleReferenceAlone_GivesTheOutlineOfTheTheme()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts.Single(static layout => layout.Name == "Blank"));
        PictureFrame picture = Add(slide, new PictureFrame(), transform: Full(1, 2, 3, 4));
        var accent = ColorSpec.FromSrgb(0x20, 0x40, 0x60);
        Assert.IsFalse(picture.GetEffective().Outline.IsVisible);

        picture.Style = new ShapeStyleReference { Line = new StyleMatrixReference(3, accent) };

        LineProperties themed = slide.GetEffectiveTheme().GetLineStyle(3, accent)!;
        EffectiveLine outline = picture.GetEffective().Outline;
        Assert.IsTrue(outline.IsVisible);
        Assert.AreEqual((themed.Width!.Value, SourceLevel.ShapeStyle), (outline.Width.Value, outline.Width.Source));
    }

    [TestMethod]
    public void NoTransformAnywhere_IsAFrameWithoutSize_ReportedOnce()
    {
        var deck = new ShapeDeck();
        AutoShape layout = Add(deck.Layout, new AutoShape(), PlaceholderType.Picture);
        PictureFrame picture = Add(deck.Slide, new PictureFrame(), PlaceholderType.Picture);

        EffectivePicture effective = Resolve(picture, layout, null);
        AssertValue(default, SourceLevel.BuiltInDefault, null, effective.Transform);
        AssertValue(s_rect, SourceLevel.BuiltInDefault, null, effective.Geometry);
        Assert.AreEqual("PS1415", deck.Sink.Diagnostics.Single().Code.Value);

        // Computed again for another version of the presentation, it is still one diagnostic of the picture.
        picture.Name = "Photo";
        _ = picture.GetEffective();
        Assert.HasCount(1, deck.Sink.Diagnostics);

        // An extent of zero that is declared is no fallback.
        PictureFrame flat = Add(deck.Slide, new PictureFrame(), transform: Full(1, 2, 0, 0));
        _ = flat.GetEffective();
        Assert.HasCount(1, deck.Sink.Diagnostics);

        // A picture with a position but no size falls back for the size.
        PictureFrame unsized = Add(deck.Slide, new PictureFrame(), transform: new DeclaredTransform(At(1, 2), null, null, null, null));
        AssertValue(Frame(1, 2, 0, 0), SourceLevel.Declared, unsized, unsized.GetEffective().Transform);
        Assert.HasCount(2, deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void DetachedPicture_ResolvesWithoutReporting()
    {
        EffectivePicture effective = new PictureFrame().GetEffective();

        AssertValue(default, SourceLevel.BuiltInDefault, null, effective.Transform);
    }

    [TestMethod]
    public void Snapshot_IsCachedUntilTheModelChanges()
    {
        var deck = new ShapeDeck();
        PictureFrame picture = Add(deck.Slide, new PictureFrame(), transform: Full(1, 2, 3, 4));
        EffectivePicture first = picture.GetEffective();
        Assert.AreSame(first, picture.GetEffective());

        picture.Geometry = s_circle;

        AssertValue(s_circle, SourceLevel.Declared, picture, picture.GetEffective().Geometry);
        AssertValue(s_rect, SourceLevel.BuiltInDefault, null, first.Geometry);
    }

    [TestMethod]
    public void FrameExtent_IsThatOfTheEffectiveFrame()
    {
        var deck = new ShapeDeck();
        _ = Add(deck.Master, new AutoShape(), PlaceholderType.Body, Full(10, 20, 300, 400));
        PictureFrame inheriting = Add(deck.Layout, new PictureFrame(), PlaceholderType.Picture);
        Assert.AreEqual(Sized(300, 400), inheriting.FrameExtent);

        // The extent kept from a p:spPr without a reader counts only while the model has none.
        PictureFrame picture = Add(deck.Slide, new PictureFrame());
        Assert.IsNull(picture.FrameExtent);
        picture.FrameExtent = Sized(5, 6);
        Assert.AreEqual(Sized(5, 6), picture.FrameExtent);
        picture.Transform = Full(0, 0, 7, 8);
        Assert.AreEqual(Sized(7, 8), picture.FrameExtent);
    }
}
