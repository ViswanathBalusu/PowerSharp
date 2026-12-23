// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Formatting;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Formats.Odf.Media;

/// <summary>
/// Maps the picture properties of a graphic style (FR-ODP-252, T23.10.02): the clip becomes a crop, luminance, contrast, color mode and opacity become effects,
/// mirroring becomes flips. Gamma, the color channels and inversion have no effect in the model; they are kept and reported (PS2325).
/// </summary>
internal static class PicturePropertiesMapper
{
    // The washout of the model: brightness +70%, contrast -70%.
    private const int WashoutUnits = 70_000;
    private const int HalfUnits = 50_000;
    private static readonly char[] s_separators = [' ', ',', '\t', '\r', '\n'];

    /// <summary>Applies the picture properties to a picture whose image is known.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="attributes">The attributes of the frame.</param>
    /// <param name="page">The page.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Apply(PictureFrame picture, OdfShapeAttributes attributes, OdfPageContext page)
    {
        ArgumentNullException.ThrowIfNull(picture);
        ArgumentNullException.ThrowIfNull(attributes);
        ArgumentNullException.ThrowIfNull(page);
        OdfReadContext document = page.Part.Document;
        var properties = new OdfPropertyReader(document, attributes.Layers, OdfPropertyGroup.Graphic, page.Part.Source, attributes.Location);
        PictureFill fill = picture.Fill;
        fill = fill with { Blip = ApplyEffects(fill.Blip, properties) };
        if (properties.Get(OdfNamespace.Fo, "clip") is { Length: > 0 } clip && !string.Equals(clip, "auto", StringComparison.Ordinal))
        {
            if (!TryReadClip(clip, out Length top, out Length right, out Length bottom, out Length left))
            {
                properties.ReportInvalid("fo:clip");
            }
            else if ((fill.Blip.Image ?? fill.Blip.SvgImage) is { } image && document.Presentation.Images.FindForUse(image)?.NaturalSize is { } size)
            {
                fill = fill with { SourceRect = GetCrop(top, right, bottom, left, size) };
            }
        }

        picture.Fill = fill;
        Mirror(picture, properties);
        Keep(picture, properties, page);
    }

    /// <summary>Reads a clip: <c>rect(top, right, bottom, left)</c> with commas or blanks, where <c>auto</c> cuts nothing.</summary>
    /// <param name="text">The value of <c>fo:clip</c>.</param>
    /// <param name="top">What is cut from the top; negative to add space.</param>
    /// <param name="right">What is cut from the right.</param>
    /// <param name="bottom">What is cut from the bottom.</param>
    /// <param name="left">What is cut from the left.</param>
    /// <returns><see langword="false"/> when the value is not such a rectangle.</returns>
    public static bool TryReadClip(string text, out Length top, out Length right, out Length bottom, out Length left)
    {
        ArgumentNullException.ThrowIfNull(text);
        top = right = bottom = left = Length.Zero;
        ReadOnlySpan<char> span = text.AsSpan().Trim();
        if (!span.StartsWith("rect(", StringComparison.Ordinal) || span[^1] != ')')
        {
            return false;
        }

        string[] parts = span[5..^1].ToString().Split(s_separators, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length == 4 && TryReadSide(parts[0], out top) && TryReadSide(parts[1], out right) && TryReadSide(parts[2], out bottom) && TryReadSide(parts[3], out left);
    }

    /// <summary>Turns a clip into the crop of the model.</summary>
    /// <param name="top">What is cut from the top.</param>
    /// <param name="right">What is cut from the right.</param>
    /// <param name="bottom">What is cut from the bottom.</param>
    /// <param name="left">What is cut from the left.</param>
    /// <param name="size">The natural size of the image, which the clip is measured against.</param>
    /// <returns>The crop, or <see langword="null"/> when nothing is cut or nothing would be left.</returns>
    public static RelativeRect? GetCrop(Length top, Length right, Length bottom, Length left, Size2D size)
    {
        if (size.Width <= Length.Zero || size.Height <= Length.Zero || (Int128)left.Emu + right.Emu >= size.Width.Emu || (Int128)top.Emu + bottom.Emu >= size.Height.Emu)
        {
            return null;
        }

        var crop = new RelativeRect(Part(left, size.Width), Part(top, size.Height), Part(right, size.Width), Part(bottom, size.Height));
        return crop.IsNone ? null : crop;
    }

    private static Blip ApplyEffects(Blip blip, OdfPropertyReader properties)
    {
        int brightness = (properties.GetPercent(OdfNamespace.Draw, "luminance") ?? Ratio.Zero).Units;
        int contrast = (properties.GetPercent(OdfNamespace.Draw, "contrast") ?? Ratio.Zero).Units;
        string? mode = properties.Get(OdfNamespace.Draw, "color-mode");
        switch (mode)
        {
            case "greyscale":
                blip = blip.WithEffect(new GrayscaleEffect());
                break;
            case "mono":
                blip = blip.WithEffect(new BiLevelEffect(new Ratio(HalfUnits)));
                break;
            case "watermark":
                brightness = (int)Math.Min((long)brightness + WashoutUnits, Ratio.UnitsPerWhole);
                contrast = (int)Math.Max((long)contrast - WashoutUnits, -Ratio.UnitsPerWhole);
                break;
            case null or "" or "standard":
                break;
            default:
                properties.ReportInvalid("draw:color-mode");
                break;
        }

        if (brightness != 0 || contrast != 0)
        {
            blip = blip.WithEffect(new LuminanceEffect(Clamp(brightness), Clamp(contrast)));
        }

        return properties.GetPercent(OdfNamespace.Draw, "image-opacity") is { } opacity && opacity.Units < Ratio.UnitsPerWhole
            ? blip.WithEffect(new AlphaModulateFixedEffect(new Ratio(Math.Max(opacity.Units, 0))))
            : blip;
    }

    private static void Mirror(PictureFrame picture, OdfPropertyReader properties)
    {
        if (properties.Get(OdfNamespace.Style, "mirror") is not { Length: > 0 } mirror || mirror == "none")
        {
            return;
        }

        bool horizontal = false;
        bool vertical = false;
        foreach (string token in mirror.Split(s_separators, StringSplitOptions.RemoveEmptyEntries))
        {
            // The forms for odd and even pages are for text documents; a page of a presentation is mirrored in both.
            horizontal |= token is "horizontal" or "horizontal-on-even" or "horizontal-on-odd";
            vertical |= token == "vertical";
        }

        if (!horizontal && !vertical)
        {
            properties.ReportInvalid("style:mirror");
            return;
        }

        DeclaredTransform transform = picture.DeclaredTransform ?? new DeclaredTransform(null, null, null, null, null);
        picture.DeclaredTransform = transform with
        {
            FlipHorizontal = horizontal ? transform.FlipHorizontal != true : transform.FlipHorizontal,
            FlipVertical = vertical ? transform.FlipVertical != true : transform.FlipVertical,
        };
    }

    private static void Keep(PictureFrame picture, OdfPropertyReader properties, OdfPageContext page)
    {
        List<OdfStyleAttribute>? kept = null;
        Check("gamma", Ratio.UnitsPerWhole);
        Check("red", 0);
        Check("green", 0);
        Check("blue", 0);
        if (properties.GetBoolean(OdfNamespace.Draw, "color-inversion") == true)
        {
            Add("color-inversion");
        }

        if (kept is null)
        {
            return;
        }

        OdfResourcePreservation.Preserve(page.Part, picture, new OdfStyleElement(OdfNamespaces.UriOf(OdfNamespace.Style)!, "graphic-properties", "style", kept, [], string.Empty));
        page.Part.Scope.Diagnostics.Report(DiagnosticDescriptors.TextPictureOrFieldFeatureApproximated, properties.Location, deduplicationKey: "odf.picture.color");

        void Check(string name, int neutral)
        {
            if (properties.GetPercent(OdfNamespace.Draw, name) is { } value && value.Units != neutral)
            {
                Add(name);
            }
        }

        void Add(string name)
        {
            (kept ??= []).Add(new OdfStyleAttribute(OdfNamespace.Draw, OdfNamespaces.UriOf(OdfNamespace.Draw)!, name, "draw", properties.Get(OdfNamespace.Draw, name)!));
        }
    }

    private static bool TryReadSide(string text, out Length value)
    {
        value = Length.Zero;
        return text == "auto" || (OdfLength.TryParse(text, out value) && value.IsCoordinate);
    }

    private static Ratio Part(Length cut, Length whole)
    {
        double units = Math.Round(cut.Emu * (double)Ratio.UnitsPerWhole / whole.Emu, MidpointRounding.AwayFromZero);
        return new Ratio((int)Math.Clamp(units, int.MinValue, int.MaxValue));
    }

    private static Ratio Clamp(int units)
    {
        return new Ratio(Math.Clamp(units, -Ratio.UnitsPerWhole, Ratio.UnitsPerWhole));
    }
}
