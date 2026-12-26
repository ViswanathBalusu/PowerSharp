// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Text.Json.Serialization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>The JSON of a <see cref="BrandKit"/> (spec 40 FR-ENH-104). Its schema is published as <c>brand-kit</c>; <see cref="BrandKitJson"/> reads it with the place of the first error.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class BrandKitContract
{
    public IReadOnlyList<string>? AllowedFonts { get; init; }

    public IReadOnlyList<string>? Palette { get; init; }

    public double? ColorTolerance { get; init; }

    public double? MinFontSize { get; init; }

    public double? GridSpacing { get; init; }

    public double? SnapTolerance { get; init; }

    public IReadOnlyList<BrandLogoContract>? Logos { get; init; }

    public IReadOnlyList<BrandTitleContract>? Titles { get; init; }

    // The JSON of a kit, or null when a palette color has no string form.
    internal static BrandKitContract? TryFrom(BrandKit kit)
    {
        string[] palette = new string[kit.Palette.Count];
        for (int i = 0; i < palette.Length; i++)
        {
            ColorSpec color = kit.Palette[i];
            if (color.Transforms.Count > 0 || !ColorLiteralJson.TryFormatString(color, out string? text))
            {
                return null;
            }

            palette[i] = text;
        }

        var logos = new BrandLogoContract[kit.Logos.Count];
        for (int i = 0; i < logos.Length; i++)
        {
            LogoRule logo = kit.Logos[i];
            var placements = new BrandPlacementContract[logo.Placements.Count];
            for (int j = 0; j < placements.Length; j++)
            {
                LogoPlacement placement = logo.Placements[j];
                placements[j] = new BrandPlacementContract { Layout = placement.LayoutName, Area = Rect(placement.Area), MinSize = Size(placement.MinSize), MaxSize = Size(placement.MaxSize) };
            }

            logos[i] = new BrandLogoContract { ImageSha256 = logo.ImageSha256, Required = logo.IsRequired, Placements = placements };
        }

        var titles = new BrandTitleContract[kit.Titles.Count];
        for (int i = 0; i < titles.Length; i++)
        {
            TitleRule title = kit.Titles[i];
            titles[i] = new BrandTitleContract { Layout = title.LayoutName, Bounds = Rect(title.Bounds), Tolerance = Points(title.Tolerance) };
        }

        return new BrandKitContract
        {
            AllowedFonts = kit.AllowedFonts,
            Palette = palette,
            ColorTolerance = kit.ColorTolerance,
            MinFontSize = Points(kit.MinFontSize),
            GridSpacing = Points(kit.GridSpacing),
            SnapTolerance = Points(kit.SnapTolerance),
            Logos = logos,
            Titles = titles,
        };
    }

    private static double Points(Length length)
    {
        return length.Emu / BrandKitJson.EmuPerPoint;
    }

    private static BrandRectContract Rect(Rect2D rect)
    {
        return new BrandRectContract { X = Points(rect.X), Y = Points(rect.Y), Width = Points(rect.Width), Height = Points(rect.Height) };
    }

    private static BrandSizeContract Size(Size2D size)
    {
        return new BrandSizeContract { Width = Points(size.Width), Height = Points(size.Height) };
    }
}

/// <summary>The JSON of a <see cref="LogoRule"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class BrandLogoContract
{
    public required string ImageSha256 { get; init; }

    public bool? Required { get; init; }

    public IReadOnlyList<BrandPlacementContract>? Placements { get; init; }
}

/// <summary>The JSON of a <see cref="LogoPlacement"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class BrandPlacementContract
{
    public string? Layout { get; init; }

    public required BrandRectContract Area { get; init; }

    public required BrandSizeContract MinSize { get; init; }

    public required BrandSizeContract MaxSize { get; init; }
}

/// <summary>The JSON of a <see cref="TitleRule"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class BrandTitleContract
{
    public required string Layout { get; init; }

    public required BrandRectContract Bounds { get; init; }

    public double? Tolerance { get; init; }
}

/// <summary>A rectangle in points.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class BrandRectContract
{
    public double X { get; init; }

    public double Y { get; init; }

    public double Width { get; init; }

    public double Height { get; init; }
}

/// <summary>A size in points.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed class BrandSizeContract
{
    public double Width { get; init; }

    public double Height { get; init; }
}

/// <summary>The published schema of a brand kit.</summary>
internal static class BrandKitSchema
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "brand-kit";

    // The largest coordinate of a presentation in points, as BrandKitJson checks it.
    private const string Limit = "2147483647";

    private const string Position = "{ \"minimum\": -" + Limit + ", \"maximum\": " + Limit + " }";

    private const string Extent = "{ \"minimum\": 0, \"maximum\": " + Limit + " }";

    /// <summary>Adds what the types cannot say: ranges, the pattern of a hash, that no member takes null, and descriptions.</summary>
    /// <param name="constraints">The constraints to add to.</param>
    /// <returns>Both together.</returns>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Array<BrandKitContract>("allowedFonts", "The allowed font families, each once ignoring case; empty or absent for no restriction."),
                Array<BrandKitContract>("palette", "The allowed colors: #RRGGBB, a theme slot such as accent1, a preset name such as steelBlue, or sys: and a system color name. Empty or absent for no restriction."),
                new(typeof(BrandKitContract), "colorTolerance", """{ "type": "number", "minimum": 0, "maximum": 100, "default": 3, "description": "How far a color may be from a palette color, as a CIEDE2000 difference." }"""),
                Points<BrandKitContract>("minFontSize", "The smallest allowed font size in points; 0 or absent for none."),
                Points<BrandKitContract>("gridSpacing", "The distance of the grid lines in points; 0 or absent for no grid."),
                Points<BrandKitContract>("snapTolerance", "How far a position may be off the grid, in points; 2 when absent."),
                Array<BrandKitContract>("logos", "The logo rules, one for each image."),
                Array<BrandKitContract>("titles", "The title rules, one for each layout name."),
                new(typeof(BrandLogoContract), "imageSha256", """{ "pattern": "^[0-9a-fA-F]{64}$", "description": "The SHA-256 hash of the bytes of the image file, in hexadecimal digits." }"""),
                new(typeof(BrandLogoContract), "required", """{ "type": "boolean", "default": true, "description": "Whether a slide without the logo is a finding." }"""),
                Array<BrandLogoContract>("placements", "Where the logo may be, one entry for each layout name and at most one without a layout."),
                new(typeof(BrandPlacementContract), "layout", """{ "type": "string", "minLength": 1, "description": "The name of the layout; absent for every layout without its own entry." }"""),
                new(typeof(BrandTitleContract), "layout", """{ "minLength": 1, "description": "The name of the layout." }"""),
                Points<BrandTitleContract>("tolerance", "How far the title may be from the bounds, in points; 2 when absent."),
                new(typeof(BrandRectContract), "x", Position),
                new(typeof(BrandRectContract), "y", Position),
                new(typeof(BrandRectContract), "width", Extent),
                new(typeof(BrandRectContract), "height", Extent),
                new(typeof(BrandSizeContract), "width", Extent),
                new(typeof(BrandSizeContract), "height", Extent),
            ]));
    }

    private static SchemaConstraint Array<T>(string property, string description)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"type\": \"array\", \"description\": \"" + description + "\" }");
    }

    private static SchemaConstraint Points<T>(string property, string description)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"type\": \"number\", \"minimum\": 0, \"maximum\": " + Limit + ", \"description\": \"" + description + "\" }");
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(BrandKitContract))]
internal sealed partial class BrandKitJsonContext : JsonSerializerContext;
