// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Brand.Fixtures;

/// <summary>Generated decks for the brand rules (TR-ENH-009): a theme with known fonts and one titled layout.</summary>
internal static class BrandDeckBuilder
{
    public const string Major = "Contoso Display";
    public const string Minor = "Contoso Text";

    // The signature and header of a PNG of one pixel.
    private static readonly byte[] s_png =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 1, 0, 0, 0, 1, 8, 6, 0, 0, 0, 0, 0, 0, 0,
    ];

    public static string LogoHash => Convert.ToHexStringLower(SHA256.HashData(s_png));

    public static Rect2D Points(long x, long y, long width, long height)
    {
        return new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height));
    }

    // One slide of a layout with a title placeholder; the slide has no shapes but those the test adds, and its title.
    public static (Presentation Presentation, Slide Slide) NewDeck()
    {
        var presentation = Presentation.Create();
        FontScheme fonts = presentation.Masters[0].Theme.Fonts;
        fonts.Major.Latin = new ThemeFont(Major);
        fonts.Minor.Latin = new ThemeFont(Minor);
        SlideLayout layout = presentation.Masters[0].Layouts.First(static l => l.Shapes.Shapes.Any(static s => s.Placeholder is { } p && p.Type == PlaceholderType.Title));
        Slide slide = presentation.Slides.Add(layout);
        foreach (Shape shape in slide.Shapes.Shapes.Where(static s => s.Placeholder is not { Type: PlaceholderType.Title }).ToList())
        {
            _ = slide.Shapes.Shapes.Remove(shape);
        }

        return (presentation, slide);
    }

    public static Shape Title(Slide slide)
    {
        return slide.Shapes.Shapes.First(static s => s.Placeholder is { Type: PlaceholderType.Title });
    }

    public static PictureFrame Picture(Presentation presentation, Rect2D bounds)
    {
        var picture = PictureFrame.CreateNew(new Blip(presentation.Images.Add(s_png).Reference, null));
        Place(picture, bounds);
        return picture;
    }

    public static void Place(Shape shape, Rect2D bounds)
    {
        shape.Transform = new DeclaredTransform(new Point2D(bounds.X, bounds.Y), new Size2D(bounds.Width, bounds.Height), null, null, null);
    }

    public static LogoRule Logo(bool required = true)
    {
        var size = new Size2D(Length.FromPoints(20), Length.FromPoints(10));
        var max = new Size2D(Length.FromPoints(80), Length.FromPoints(40));
        return new LogoRule(LogoHash, [new LogoPlacement(null, Points(600, 0, 100, 50), size, max)]) { IsRequired = required };
    }

    public static List<LintFinding> Lint(Presentation presentation, BrandKit kit)
    {
        return [.. new DeckLinter().Lint(presentation, new LintOptions { BrandKit = kit }).Findings.Where(static f => f.RuleId.StartsWith("PSL40", StringComparison.Ordinal))];
    }

    public static string Ref(object node)
    {
        return ElementRef.TryOf(node, out ElementRef? reference) ? reference.ToString() : string.Empty;
    }

    public static ApplyResult ApplyAll(Presentation presentation, IEnumerable<DeckOperation> operations)
    {
        ApplyResult result = presentation.Apply([.. operations]);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        return result;
    }
}
