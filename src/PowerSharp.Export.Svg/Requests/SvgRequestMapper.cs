// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Rendering.Export;

namespace PowerSharp.Export.Svg.Requests;

/// <summary>
/// Makes the options of an SVG or EMF export from the member <c>svg</c> or <c>emf</c> of an export request (spec 29 section 12.1, FR-SVG-150, FR-SVG-154). What the refs of a request
/// lead to is checked by <see cref="SvgRequestValidator"/>, which has the presentation.
/// </summary>
internal static class SvgRequestMapper
{
    private const int MaxPatternLength = 64;
    private const int MaxDescriptionLength = 256;
    private const int MaxShapes = 1000;

    private static readonly (string Name, SvgExportOptions Value)[] s_presets = [("default", SvgExportOptions.Default), ("simple", SvgExportOptions.Simple), ("wysiwyg", SvgExportOptions.Wysiwyg)];
    private static readonly (string Name, SvgProfile Value)[] s_profiles = [("svg1.1", SvgProfile.Svg11), ("svg2", SvgProfile.Svg2)];
    private static readonly (string Name, SvgTextMode Value)[] s_texts = [("text", SvgTextMode.Text), ("outlines", SvgTextMode.Outlines)];

    private static readonly (string Name, SvgFontMode Value)[] s_fonts =
    [
        ("embedWoff2", SvgFontMode.EmbedWoff2), ("embedWoff", SvgFontMode.EmbedWoff), ("link", SvgFontMode.Link), ("system", SvgFontMode.SystemOnly),
    ];

    private static readonly (string Name, SvgEffectsMode Value)[] s_effects = [("filters", SvgEffectsMode.Filters), ("raster", SvgEffectsMode.RasterIslands), ("drop", SvgEffectsMode.Drop)];
    private static readonly (string Name, SvgResourceMode Value)[] s_images = [("dataUri", SvgResourceMode.DataUri), ("external", SvgResourceMode.External)];

    private static readonly (string Name, SvgUnit Value)[] s_units =
    [
        ("in", SvgUnit.Inch), ("cm", SvgUnit.Centimeter), ("mm", SvgUnit.Millimeter), ("pt", SvgUnit.Point), ("pc", SvgUnit.Pica), ("em", SvgUnit.Em), ("ex", SvgUnit.Ex), ("px", SvgUnit.Pixel),
        ("%", SvgUnit.Percent),
    ];

    /// <summary>Reads the member <c>svg</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="request">The request that was read, for its shapes.</param>
    /// <param name="errors">Gets the errors, with pointers from the start of the export request.</param>
    /// <returns>The options; of no use when there are errors. External files need <see cref="SvgExportOptions.Resources"/>, which the caller sets.</returns>
    public static SvgDeckOptions Map(JsonElement? json, out SvgExportRequest request, ICollection<OpError> errors)
    {
        request = new SvgExportRequest();
        var deck = new SvgDeckOptions();
        if (json is not { } element)
        {
            return deck;
        }

        if (SvgRequestValidator.FindHandler(element) is { } handler)
        {
            errors.Add(handler);
            return deck;
        }

        if (!ExportRequestJson.TryRead(element, SvgExportRequestJsonContext.Default.SvgExportRequest, "/svg", out SvgExportRequest? read, out OpError? error))
        {
            errors.Add(error);
            return deck;
        }

        request = read;
        var check = new ExportRequestChecks(errors);
        SvgExportOptions preset = check.Choice(read.Preset, s_presets, SvgExportOptions.Default, "/svg/preset");
        check.Range(read.Size?.EmSizePoints, 1, 144, "/svg/size/emSizePoints");
        check.Range(read.Size?.PixelsPerInch, 24, 1200, "/svg/size/pixelsPerInch");
        check.Range(read.JpegQuality, 1, 100, "/svg/jpegQuality");
        check.Range(read.SufficientResolution, 36, 2400, "/svg/sufficientResolution");
        check.Range(read.MetafileRasterDpi, 72, 1200, "/svg/metafileRasterDpi");
        check.Range(read.RasterIslandDpi, 72, 1200, "/svg/rasterIslandDpi");
        check.Range(read.CoordinateDecimals, 0, 6, "/svg/coordinateDecimals");
        check.Count(read.Shapes?.Count ?? 0, MaxShapes, "/svg/shapes");
        check.Count(read.ShapeAttributes?.Count ?? 0, MaxShapes, "/svg/shapeAttributes");
        if (read.IdPrefix is { } prefix && !SvgDefinitions.IsValidPrefix(prefix))
        {
            check.Refuse("/svg/idPrefix", "The prefix is empty, or a letter and up to 31 letters, digits, _ or -.", ["^[A-Za-z][A-Za-z0-9_-]{0,31}$"]);
        }

        SvgSizing size = preset.Size;
        return deck with
        {
            FileNamePattern = Pattern(read.FileNamePattern, ".svg", deck.FileNamePattern, "/svg/fileNamePattern", check),
            SharedResources = read.SharedResources ?? deck.SharedResources,
            Svg = preset with
            {
                Profile = check.Choice(read.Profile, s_profiles, preset.Profile, "/svg/profile"),
                Text = check.Choice(read.Text, s_texts, preset.Text, "/svg/text"),
                Fonts = check.Choice(read.Fonts, s_fonts, preset.Fonts, "/svg/fonts"),
                Effects = check.Choice(read.Effects, s_effects, preset.Effects, "/svg/effects"),
                Images = check.Choice(read.Images, s_images, preset.Images, "/svg/images"),
                Size = new SvgSizing(
                    check.Choice(read.Size?.Unit, s_units, size.Unit, "/svg/size/unit"), read.Size?.EmSizePoints ?? size.EmSizePoints, read.Size?.PixelsPerInch ?? size.PixelsPerInch),
                Responsive = read.Responsive ?? preset.Responsive,
                Accessibility = read.Accessibility ?? preset.Accessibility,
                DeleteCroppedAreas = read.DeleteCroppedAreas ?? preset.DeleteCroppedAreas,
                SplitRectGradients = read.SplitRectGradients ?? preset.SplitRectGradients,
                MetafilesAsImages = read.MetafilesAsImages ?? preset.MetafilesAsImages,
                JpegQuality = read.JpegQuality ?? preset.JpegQuality,
                SufficientResolution = ExportRequestJson.IsNull(element, "sufficientResolution") ? null : read.SufficientResolution ?? preset.SufficientResolution,
                MetafileRasterDpi = read.MetafileRasterDpi ?? preset.MetafileRasterDpi,
                RasterIslandDpi = read.RasterIslandDpi ?? preset.RasterIslandDpi,
                IdPrefix = read.IdPrefix ?? preset.IdPrefix,
                CoordinateDecimals = read.CoordinateDecimals ?? preset.CoordinateDecimals,
                ShapeExport = Shape(read.ShapeExport, preset.ShapeExport),
            },
        };
    }

    /// <summary>Reads the member <c>emf</c> and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="request">The request that was read, for its shapes.</param>
    /// <param name="errors">Gets the errors, with pointers from the start of the export request.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static EmfDeckOptions MapEmf(JsonElement? json, out EmfExportRequest request, ICollection<OpError> errors)
    {
        request = new EmfExportRequest();
        var deck = new EmfDeckOptions();
        if (json is not { } element)
        {
            return deck;
        }

        if (!ExportRequestJson.TryRead(element, SvgExportRequestJsonContext.Default.EmfExportRequest, "/emf", out EmfExportRequest? read, out OpError? error))
        {
            errors.Add(error);
            return deck;
        }

        request = read;
        var check = new ExportRequestChecks(errors);
        check.Range(read.ReferenceDpi, 72, 600, "/emf/referenceDpi");
        check.Range(read.RasterIslandDpi, 72, 1200, "/emf/rasterIslandDpi");
        check.Range(read.JpegQuality, 1, 100, "/emf/jpegQuality");
        check.Range(read.SufficientResolution, 36, 2400, "/emf/sufficientResolution");
        check.Text(read.Description, MaxDescriptionLength, "/emf/description");
        check.Count(read.Shapes?.Count ?? 0, MaxShapes, "/emf/shapes");
        EmfExportOptions defaults = deck.Emf;
        return deck with
        {
            FileNamePattern = Pattern(read.FileNamePattern, ".emf", deck.FileNamePattern, "/emf/fileNamePattern", check),
            Emf = new EmfExportOptions
            {
                Mode = read.Mode ?? defaults.Mode,
                Text = read.Text ?? defaults.Text,
                ReferenceDpi = read.ReferenceDpi ?? defaults.ReferenceDpi,
                RasterIslandDpi = read.RasterIslandDpi ?? defaults.RasterIslandDpi,
                Images = read.Images ?? defaults.Images,
                JpegQuality = read.JpegQuality ?? defaults.JpegQuality,
                SufficientResolution = ExportRequestJson.IsNull(element, "sufficientResolution") ? null : read.SufficientResolution ?? defaults.SufficientResolution,
                Description = read.Description,
                ShapeExport = Shape(read.ShapeExport, defaults.ShapeExport),
            },
        };
    }

    private static SvgShapeExportOptions Shape(ShapeExportRequest? request, SvgShapeExportOptions standard)
    {
        return new SvgShapeExportOptions(request?.UseFrameSize ?? standard.UseFrameSize, request?.UseFrameRotation ?? standard.UseFrameRotation);
    }

    private static string Pattern(string? pattern, string extension, string standard, string pointer, ExportRequestChecks check)
    {
        if (pattern is null)
        {
            return standard;
        }

        if (pattern.Length > MaxPatternLength)
        {
            check.Text(pattern, MaxPatternLength, pointer);
            return standard;
        }

        string[] parts = pattern.Split("{0}");
        if (parts.Length != 2 || pattern.AsSpan().Count('{') != 1 || pattern.AsSpan().Count('}') != 1 || !pattern.EndsWith(extension, StringComparison.OrdinalIgnoreCase)
            || !ExportPathValidator.TryValidate(string.Join('1', parts), out _))
        {
            check.Refuse(pointer, "The names have {0}, the number of the slide, once, end in " + extension + " and are relative paths.", [standard]);
            return standard;
        }

        return pattern;
    }
}
