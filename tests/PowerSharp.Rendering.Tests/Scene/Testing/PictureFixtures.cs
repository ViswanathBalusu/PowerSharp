// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>
/// The fixtures of the group "pictures" (T24.25.06, TR-SCN-010). Pictures are 100 pixels wide and high, 75 points at 96 DPI, and only the header of a PNG file:
/// scenes do not decode them.
/// </summary>
internal static class PictureFixtures
{
    private const string Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"80\" height=\"40\"><rect width=\"40\" height=\"40\" fill=\"#00FF00\"/><rect x=\"40\" width=\"40\" height=\"40\" fill=\"#0000FF\"/></svg>";

    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("pictures", "Crops", Crops),
        new("pictures", "Crops_Negative", NegativeCrops),
        new("pictures", "FillRectangles", FillRectangles),
        new("pictures", "Tiles", Tiles),
        new("pictures", "Flips", Flips),
        new("pictures", "Geometry", Geometry),
        new("pictures", "Svg", VectorPicture),
        new("pictures", "Svg_NotPreferred", VectorPicture) { Options = new RenderOptions { PreferSvg = false } },
        new("pictures", "Missing", Missing, "PS1406", "PS1405"),
    ];

    /// <summary>The frames are 200 by 100. The last picture has nothing left of it.</summary>
    private static Slide Crops(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Blip blip = NewBlip(scene);
        AddPicture(slide, "whole", 50, 50, Stretch(blip));
        AddPicture(slide, "cropped", 300, 50, Stretch(blip) with { SourceRect = PictureScene.Percent(10, 20, 30, 40) });
        AddPicture(slide, "nothing", 550, 50, Stretch(blip) with { SourceRect = PictureScene.Percent(60, 0, 50, 0) });
        return slide;
    }

    private static Slide NegativeCrops(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Blip blip = NewBlip(scene);
        AddPicture(slide, "padded", 50, 50, Stretch(blip) with { SourceRect = PictureScene.Percent(-25, -25, 0, -75) });
        AddPicture(slide, "both", 300, 50, Stretch(blip) with { SourceRect = PictureScene.Percent(-50, 0, 50, 0) });
        return slide;
    }

    private static Slide FillRectangles(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Blip blip = NewBlip(scene);
        AddPicture(slide, "inside", 50, 50, Stretch(blip, PictureScene.Percent(25, 0, 0, 50)));
        AddPicture(slide, "outside", 300, 50, Stretch(blip, PictureScene.Percent(-10, -20, 0, 0)));
        AddPicture(slide, "withCrop", 550, 50, Stretch(blip, PictureScene.Percent(50, 0, 0, 0)) with { SourceRect = PictureScene.Percent(50, 0, 0, 0) });
        return slide;
    }

    private static Slide Tiles(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        Blip blip = NewBlip(scene);
        var half = new Ratio(50_000);
        AddFilled("default", 50, 50, TileMode.Default);
        AddFilled("offset", 300, 50, new TileMode(Length.FromPoints(10), Length.FromPoints(5), half, half, TileFlip.None, RectAlignment.TopLeft));
        AddFilled("bottomRight", 550, 50, new TileMode(default, default, half, half, TileFlip.XY, RectAlignment.BottomRight));
        AddFilled("mirroredAcross", 50, 200, new TileMode(default, default, Ratio.One, half, TileFlip.X, RectAlignment.TopLeft));
        AddFilled("withoutMode", 300, 200, null);
        AddFilled("resolution", 550, 200, TileMode.Default, new Blip(PictureScene.AddImage(scene, pixelsPerMeter: 5669)));
        return slide;

        void AddFilled(string name, double x, double y, PictureFillMode? mode, Blip? other = null)
        {
            SceneDeckFactory.AddPlain(slide.Shapes.Shapes, name, SceneDeckFactory.Red, x, y, 200, 100).Format.Fill = new PictureFill(other ?? blip, mode: mode);
        }
    }

    /// <summary>The top left tenth of the picture is cut off, so that every pose shows where which corner goes.</summary>
    private static Slide Flips(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        PictureFill fill = Stretch(NewBlip(scene)) with { SourceRect = PictureScene.Percent(10, 10, 0, 0) };
        foreach ((string name, double x, double y, int degrees, bool flipHorizontal, bool flipVertical) in new[]
        {
            ("horizontal", 50.0, 50.0, 0, true, false),
            ("vertical", 300.0, 50.0, 0, false, true),
            ("both", 550.0, 50.0, 0, true, true),
            ("turned", 50.0, 250.0, 90, false, false),
            ("turnedAndFlipped", 300.0, 250.0, 90, true, false),
        })
        {
            PictureFrame picture = AddPicture(slide, name, x, y, fill);
            picture.Transform = picture.Transform! with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flipHorizontal, FlipVertical = flipVertical };
        }

        return slide;
    }

    /// <summary>A picture in a diamond with a fill behind it and a line of 4 points.</summary>
    private static Slide Geometry(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        PictureFrame picture = AddPicture(slide, "diamond", 50, 50, Stretch(NewBlip(scene)));
        picture.Geometry = new PresetGeometry(PresetShape.Diamond, []);
        picture.Format.Fill = Fill.Solid(SceneDeckFactory.Rgb(SceneDeckFactory.Green));
        picture.Format.Line = new LineProperties(width: Length.FromPoints(4), fill: Fill.Solid(SceneDeckFactory.Rgb(SceneDeckFactory.Blue)));
        return slide;
    }

    /// <summary>A picture of 80 by 40 pixels, 60 by 30 points, whose left half is green and whose right half is blue, with a raster image for readers without SVG.</summary>
    private static Slide VectorPicture(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        ImageReference svg = scene.Presentation.Images.Add(Encoding.UTF8.GetBytes(Svg)).Reference;
        AddPicture(slide, "svg", 50, 50, Stretch(new Blip(PictureScene.AddImage(scene, 80, 40), svgImage: svg)));
        return slide;
    }

    /// <summary>A file that ends in its header, and a link that nobody resolves.</summary>
    private static Slide Missing(TestSceneEnvironment scene)
    {
        Slide slide = scene.AddSlide();
        byte[] damaged = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4, 5, 6, 7, 8];
        AddPicture(slide, "damaged", 50, 50, Stretch(new Blip(scene.Presentation.Images.Add(damaged).Reference)));
        AddPicture(slide, "linked", 300, 50, Stretch(new Blip(link: new Uri("https://example.invalid/picture.png"))));
        return slide;
    }

    private static Blip NewBlip(TestSceneEnvironment scene)
    {
        return new Blip(PictureScene.AddImage(scene));
    }

    private static PictureFill Stretch(Blip blip, RelativeRect? fillRectangle = null)
    {
        return new PictureFill(blip, mode: new StretchMode(fillRectangle));
    }

    private static PictureFrame AddPicture(Slide slide, string name, double x, double y, PictureFill fill)
    {
        Rect2D box = TestSceneEnvironment.Box(x, y, 200, 100);
        var picture = new PictureFrame { Name = name, Fill = fill, DeclaredTransform = new DeclaredTransform(box.Location, box.Size, null, null, null) };
        slide.Shapes.Shapes.Add(picture);
        return picture;
    }
}
