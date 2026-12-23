// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Odf.Formatting;

/// <summary>Maps the fill properties of a style to a fill of the model (FR-ODP-160 to FR-ODP-167).</summary>
internal sealed class OdfFillMapper
{
    private readonly OdfReadContext _document;

    /// <summary>Initializes the mapper.</summary>
    /// <param name="document">The context of the document.</param>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> is <see langword="null"/>.</exception>
    public OdfFillMapper(OdfReadContext document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
    }

    /// <summary>Maps the fill that style layers resolve to.</summary>
    /// <param name="layers">The places the properties are looked for.</param>
    /// <param name="group">The property group: graphic properties of a shape or drawing-page properties of a page.</param>
    /// <param name="source">The part the names of gradients, hatches and pictures are looked up from.</param>
    /// <param name="location">Where the element is, or <see langword="null"/>.</param>
    /// <param name="size">The size of what is filled, or <see langword="null"/> when it is not known.</param>
    /// <param name="preserve">Gets a resource that the fill only approximates, or <see langword="null"/>.</param>
    /// <returns>The fill, <see cref="Fill.None"/> for <c>none</c>, or <see langword="null"/> when nothing says how to fill.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="layers"/> is <see langword="null"/>.</exception>
    public Fill? Map(
        OdfStyleLayers layers,
        OdfPropertyGroup group,
        OdfStyleSource source,
        DiagnosticLocation? location,
        Size2D? size = null,
        Action<OdfStyleElement>? preserve = null)
    {
        var properties = new OdfPropertyReader(_document, layers, group, source, location);
        string? kind = properties.Get(OdfNamespace.Draw, "fill");
        if (kind == "none")
        {
            return Fill.None;
        }

        // An opacity gradient overrides the constant opacity (ODF 1.4 part 3, draw:opacity-name).
        OdfStyleResource? opacityGradient = properties.FindResource("opacity-name", "opacity");
        Ratio? opacity = opacityGradient is null ? properties.GetPercent(OdfNamespace.Draw, "opacity") : null;
        switch (kind)
        {
            case null or "solid":
                break;
            case "gradient":
                if (properties.FindResource("fill-gradient-name", "gradient") is { } gradient)
                {
                    return _document.Gradients.Map(properties, gradient, default, opacityGradient, opacity, size);
                }

                break;
            case "hatch":
                if (properties.FindResource("fill-hatch-name", "hatch") is { } hatch)
                {
                    preserve?.Invoke(hatch.Element);
                    return HatchMapper.Map(properties, hatch, opacity ?? Flatten(opacityGradient, properties));
                }

                break;
            case "bitmap":
                if (MapPicture(properties, opacity, opacityGradient, size) is { } picture)
                {
                    return picture;
                }

                break;
            default:
                properties.ReportInvalid("draw:fill");
                break;
        }

        // A style without draw:fill but with a color is a solid fill: LibreOffice writes its default graphic style that way. The color is also what is
        // left of a fill whose resource is missing.
        return properties.GetColor(OdfNamespace.Draw, "fill-color") is not { } color
            ? null
            : opacityGradient is null
                ? new SolidFill(OdfPropertyReader.Color(color, opacity))
                : _document.Gradients.Map(properties, null, color, opacityGradient, null, size);
    }

    // Patterns and pictures have one opacity; they get the mean of the ends.
    private Ratio? Flatten(OdfStyleResource? opacityGradient, OdfPropertyReader properties)
    {
        if (opacityGradient is null)
        {
            return null;
        }

        _document.Scope.Diagnostics.Report(DiagnosticDescriptors.GradientApproximatedOnLoad, properties.Location, deduplicationKey: "odf.opacity:" + opacityGradient.Name);
        return new Ratio((int)(((long)Read("start") + Read("end")) / 2));

        int Read(string name)
        {
            return OdfPercent.TryRead(opacityGradient.Element.GetAttribute(OdfNamespace.Draw, name), _document.Scope, "draw:" + name, opacityGradient.Location, out Ratio value)
                ? OdfColor.OpacityToAlpha(value).Units
                : Ratio.UnitsPerWhole;
        }
    }

    private PictureFill? MapPicture(OdfPropertyReader properties, Ratio? opacity, OdfStyleResource? opacityGradient, Size2D? size)
    {
        if (properties.FindResource("fill-image-name", "fill-image") is not { } resource)
        {
            return null;
        }

        string? href = resource.Element.GetAttribute(OdfNamespace.Xlink, "href")?.Trim();
        if (string.IsNullOrEmpty(href) || _document.ImageLookup?.Invoke(href) is not { } image)
        {
            _document.Scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, properties.Location, deduplicationKey: "odf.image:" + href);
            return null;
        }

        var blip = new Blip(image);
        Ratio? constant = opacity ?? Flatten(opacityGradient, properties);
        if (constant is { } value && OdfColor.OpacityToAlpha(value) is var alpha && alpha != Ratio.One)
        {
            blip = blip.WithEffect(new AlphaModulateFixedEffect(alpha));
        }

        return new PictureFill(blip, mode: MapMode(properties, image, size), rotateWithShape: true);
    }

    private PictureFillMode MapMode(OdfPropertyReader properties, ImageReference image, Size2D? size)
    {
        string? repeat = properties.Get(OdfNamespace.Style, "repeat");
        switch (repeat)
        {
            case "stretch":
                return new StretchMode(null);
            case null or "repeat" or "no-repeat":
                break;
            default:
                properties.ReportInvalid("style:repeat");
                break;
        }

        Size2D? natural = image.TryResolve(_document.Presentation, out PresentationImage? file) ? ImageNaturalSize.FromInfo(file.Info) : null;
        Length width = ReadSize(properties, "fill-image-width", natural?.Width, size?.Width);
        Length height = ReadSize(properties, "fill-image-height", natural?.Height, size?.Height);
        bool single = repeat == "no-repeat";
        RectAlignment alignment = ReadAlignment(properties, single ? RectAlignment.Center : RectAlignment.TopLeft);
        if (single)
        {
            return size is { } box && box.Width > Length.Zero && box.Height > Length.Zero && width > Length.Zero && height > Length.Zero
                ? new StretchMode(Place(alignment, width, height, box))
                : new StretchMode(null);
        }

        if (properties.Get(OdfNamespace.Draw, "tile-repeat-offset") is { } offset && !IsNoOffset(offset))
        {
            // The rows and columns of the model cannot be shifted.
            _document.Scope.Diagnostics.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, properties.Location, deduplicationKey: "odf.fill.tile-offset");
        }

        return new TileMode(
            Part(properties.GetPercent(OdfNamespace.Draw, "fill-image-ref-point-x"), width),
            Part(properties.GetPercent(OdfNamespace.Draw, "fill-image-ref-point-y"), height),
            Scale(width, natural?.Width),
            Scale(height, natural?.Height),
            TileFlip.None,
            alignment);
    }

    // The size of a tile: a length, or a percentage of what is filled. Zero is the size of the picture itself.
    private static Length ReadSize(OdfPropertyReader properties, string localName, Length? natural, Length? box)
    {
        Length own = natural ?? Length.Zero;
        if (properties.Get(OdfNamespace.Draw, localName) is not { } text)
        {
            return own;
        }

        if (OdfPercent.TryParse(text, out Ratio percent))
        {
            return percent > Ratio.Zero && box is { } whole && OdfPercent.TryResolve(percent, whole, out Length part) && part.IsCoordinate ? part : own;
        }

        return properties.GetDistance(OdfNamespace.Draw, localName) is { } length && length > Length.Zero ? length : own;
    }

    private static Length Part(Ratio? percent, Length size)
    {
        return percent is { } value && OdfPercent.TryResolve(value, size, out Length offset) && offset.IsCoordinate ? offset : Length.Zero;
    }

    private static Ratio Scale(Length size, Length? natural)
    {
        return natural is { } own && own > Length.Zero && size > Length.Zero
            ? new Ratio((int)Math.Clamp(Math.Round((double)size.Emu / own.Emu * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero), 1, int.MaxValue))
            : Ratio.One;
    }

    private static RectAlignment ReadAlignment(OdfPropertyReader properties, RectAlignment missing)
    {
        switch (properties.Get(OdfNamespace.Draw, "fill-image-ref-point"))
        {
            case null:
                return missing;
            case "top-left":
                return RectAlignment.TopLeft;
            case "top":
                return RectAlignment.Top;
            case "top-right":
                return RectAlignment.TopRight;
            case "left":
                return RectAlignment.Left;
            case "center":
                return RectAlignment.Center;
            case "right":
                return RectAlignment.Right;
            case "bottom-left":
                return RectAlignment.BottomLeft;
            case "bottom":
                return RectAlignment.Bottom;
            case "bottom-right":
                return RectAlignment.BottomRight;
            default:
                properties.ReportInvalid("draw:fill-image-ref-point");
                return missing;
        }
    }

    // One picture is a stretched one whose rectangle has the size of the picture. The members of RectAlignment count the rows of three from the top left.
    private static RelativeRect Place(RectAlignment alignment, Length width, Length height, Size2D box)
    {
        double x = (box.Width.Emu - (double)width.Emu) * ((int)alignment % 3) / 2 / box.Width.Emu;
        double y = (box.Height.Emu - (double)height.Emu) * ((int)alignment / 3) / 2 / box.Height.Emu;
        return new RelativeRect(Inset(x), Inset(y), Inset(1 - x - ((double)width.Emu / box.Width.Emu)), Inset(1 - y - ((double)height.Emu / box.Height.Emu)));
    }

    private static Ratio Inset(double fraction)
    {
        return new Ratio((int)Math.Clamp(Math.Round(fraction * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero), int.MinValue, int.MaxValue));
    }

    private static bool IsNoOffset(string text)
    {
        int end = text.IndexOf('%', StringComparison.Ordinal);
        return end > 0 && OdfPercent.TryParse(text.AsSpan(0, end + 1), out Ratio offset) && offset == Ratio.Zero;
    }
}
