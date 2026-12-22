// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Brand;

/// <summary>Deriving a kit from a template (T40.15.03): three generated templates with values the tests declare.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-101")]
public sealed class BrandKitDeriverTests
{
    // The signature and header of a PNG of one pixel.
    private static readonly byte[] s_png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
    ];

    private static Rect2D Points(long x, long y, long width, long height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    // A template whose only layout the test builds.
    private static Presentation NewTemplate(out SlideLayout layout)
    {
        var presentation = Presentation.Create();
        SlideMaster master = presentation.Masters[0];
        while (master.Layouts.Count > 0)
        {
            _ = master.Layouts.DetachAt(master.Layouts.Count - 1);
        }

        layout = master.Layouts.Add(SlideLayoutType.Blank, "Only");
        foreach (Shape shape in layout.Shapes.Shapes.ToList())
        {
            _ = layout.Shapes.Shapes.Remove(shape);
        }

        return presentation;
    }

    private static PictureFrame Picture(Presentation presentation, Rect2D bounds)
    {
        var picture = PictureFrame.CreateNew(new Blip(presentation.Images.Add(s_png).Reference, null));
        picture.Transform = new DeclaredTransform(new Point2D(bounds.X, bounds.Y), new Size2D(bounds.Width, bounds.Height), null, null, null);
        return picture;
    }

    private static string Describe(BrandKit kit)
    {
        static string Pt(Length length)
        {
            return (length.Emu / 12700.0).ToString("0.##", CultureInfo.InvariantCulture);
        }

        static string Area(Rect2D r)
        {
            return Pt(r.X) + "," + Pt(r.Y) + "," + Pt(r.Width) + "," + Pt(r.Height);
        }

        return "fonts=" + string.Join('|', kit.AllowedFonts)
            + ";palette=" + string.Join('|', kit.Palette.Select(static c => c.Scheme.ToString()))
            + ";min=" + Pt(kit.MinFontSize)
            + ";grid=" + Pt(kit.GridSpacing)
            + ";titles=" + string.Join('|', kit.Titles.Select(static t => t.LayoutName + "@" + Area(t.Bounds)))
            + ";logos=" + string.Join(
                '|',
                kit.Logos.Select(static l => l.ImageSha256 + ":" + string.Join('+', l.Placements.Select(static p => (p.LayoutName ?? "*") + "@" + Area(p.Area)))));
    }

    private const string Slots =
        "Dark1|Light1|Dark2|Light2|Accent1|Accent2|Accent3|Accent4|Accent5|Accent6|Hyperlink|FollowedHyperlink";

    private static void SetFonts(Presentation presentation, string major, string minor)
    {
        FontScheme fonts = presentation.Masters[0].Theme.Fonts;
        fonts.Major.Latin = new ThemeFont(major);
        fonts.Minor.Latin = new ThemeFont(minor);
        fonts.Major.EastAsian = ThemeFont.Empty;
        fonts.Minor.EastAsian = ThemeFont.Empty;
    }

    [TestMethod]
    public void Derive_TakesFontsColorsGridAndTitleOfTheLayouts()
    {
        using Presentation presentation = NewTemplate(out SlideLayout layout);
        SetFonts(presentation, "Contoso Display", "Contoso Text");
        _ = layout.AddPlaceholder(PlaceholderKind.Content, Points(48, 96, 600, 240));
        Shape title = layout.Shapes.Shapes[0];
        title.Placeholder = new Placeholder(PlaceholderType.Title);
        title.Transform = new DeclaredTransform(new Point2D(Length.FromPoints(48), Length.FromPoints(24)), new Size2D(Length.FromPoints(600), Length.FromPoints(48)), null, null, null);

        // Edges 48, 24, 648 and 72 points: the greatest common divisor is 24. A title has no body size.
        Assert.AreEqual(
            "fonts=Contoso Display|Contoso Text;palette=" + Slots + ";min=0;grid=24;titles=Only@48,24,600,48;logos=",
            Describe(presentation.DeriveBrandKit()));
    }

    [TestMethod]
    public void Derive_TakesTheSmallestBodySizeAndAtLeastFourPointsOfGrid()
    {
        using Presentation presentation = NewTemplate(out SlideLayout layout);
        SetFonts(presentation, "One Family", "one family");
        foreach ((long x, int size) in new[] { (49L, 20), (401L, 14) })
        {
            Shape body = layout.AddPlaceholder(PlaceholderKind.Text, Points(x, 100, 301, 200));
            ((ITextBodyOwner)body).TextBody!.ListStyle.GetOrCreateLevel(0).DefaultRunProperties!.Size = Length.FromPoints(size);
        }

        // Edges 49, 350, 401, 702, 100 and 300 points have no common divisor above 1, so the grid is 4.
        Assert.AreEqual("fonts=One Family;palette=" + Slots + ";min=14;grid=4;titles=;logos=", Describe(presentation.DeriveBrandKit()));
    }

    [TestMethod]
    public void Derive_MakesLogoRulesOfMasterAndLayoutPictures()
    {
        using Presentation presentation = NewTemplate(out SlideLayout layout);
        SetFonts(presentation, "A", "B");
        presentation.Masters[0].Shapes.Shapes.Add(Picture(presentation, Points(10, 20, 30, 40)));
        layout.Shapes.Shapes.Add(Picture(presentation, Points(600, 8, 60, 16)));
        layout.Shapes.Shapes.Add(Picture(presentation, Points(500, 8, 30, 8)));
        string hash = Convert.ToHexStringLower(SHA256.HashData(s_png));

        BrandKit kit = presentation.DeriveBrandKit();

        Assert.AreEqual(
            "fonts=A|B;palette=" + Slots + ";min=0;grid=0;titles=;logos=" + hash + ":*@10,20,30,40+Only@500,8,160,16",
            Describe(kit));
        LogoPlacement placement = kit.Logos[0].Placements[1];
        Assert.AreEqual(new Size2D(Length.FromPoints(30), Length.FromPoints(8)), placement.MinSize);
        Assert.AreEqual(new Size2D(Length.FromPoints(60), Length.FromPoints(16)), placement.MaxSize);
    }

    [TestMethod]
    public void Derive_OfTheDefaultTemplateIsDeterministicAndChangesNothing()
    {
        using var presentation = Presentation.Create();
        long version = presentation.Version;

        BrandKit first = presentation.DeriveBrandKit();

        Assert.AreEqual(Describe(first), Describe(presentation.DeriveBrandKit()));
        Assert.AreEqual(version, presentation.Version);
        Assert.IsNotEmpty(first.Titles);
        Assert.IsGreaterThan(0L, first.MinFontSize.Emu);
    }
}
