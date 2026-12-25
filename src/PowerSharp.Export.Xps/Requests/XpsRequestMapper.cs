// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.IO.Compression;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;

namespace PowerSharp.Export.Xps.Requests;

/// <summary>Makes <see cref="XpsExportOptions"/> from the member <c>xps</c> of an export request (spec 28 section 12.1, FR-XPS-110).</summary>
internal static class XpsRequestMapper
{
    /// <summary>The names of the variants.</summary>
    internal static readonly (string Name, XpsVariant Value)[] Variants = [("xps", XpsVariant.MsXps), ("oxps", XpsVariant.OpenXps)];

    private static readonly (string Name, CompressionLevel Value)[] s_levels =
    [
        ("fastest", CompressionLevel.Fastest), ("optimal", CompressionLevel.Optimal), ("smallest", CompressionLevel.SmallestSize),
    ];

    /// <summary>Reads the member and makes the options.</summary>
    /// <param name="json">The member, or <see langword="null"/> for the defaults.</param>
    /// <param name="errors">Gets the errors, with pointers from the start of the export request.</param>
    /// <returns>The options; of no use when there are errors.</returns>
    public static XpsExportOptions Map(JsonElement? json, ICollection<OpError> errors)
    {
        var defaults = new XpsExportOptions();
        if (json is not { } element)
        {
            return defaults;
        }

        if (!ExportRequestJson.TryRead(element, XpsExportRequestJsonContext.Default.XpsExportRequest, "/xps", out XpsExportRequest? request, out OpError? error))
        {
            errors.Add(error);
            return defaults;
        }

        var check = new ExportRequestChecks(errors);
        XpsThumbnailOptions? thumbnail = defaults.Thumbnail;
        if (request.Thumbnail is { } picture)
        {
            check.Range(picture.MaxLongEdge, 32, 1024, "/xps/thumbnail/maxLongEdge");
            var standard = new XpsThumbnailOptions();
            thumbnail = new XpsThumbnailOptions(picture.MaxLongEdge ?? standard.MaxLongEdge, picture.Format ?? standard.Format);
        }
        else if (ExportRequestJson.IsNull(element, "thumbnail"))
        {
            thumbnail = null;
        }

        XpsExportOptions options = new()
        {
            Fonts = Fonts(request.Fonts),
            Images = Images(request.Images, ExportRequestJson.IsNull(element, "images", "sufficientResolution"), check),
            DocumentOutline = request.DocumentOutline ?? defaults.DocumentOutline,
            Thumbnail = thumbnail,
            CoreProperties = request.CoreProperties ?? defaults.CoreProperties,
            ReuseSharedContent = request.ReuseSharedContent ?? defaults.ReuseSharedContent,
            ZipCompression = check.Choice(request.ZipCompression, s_levels, defaults.ZipCompression, "/xps/zipCompression"),
        };

        // A variant that is not given stays open, so that the extension of the target can decide.
        return request.Variant is null ? options : options with { Variant = check.Choice(request.Variant, Variants, defaults.Variant, "/xps/variant") };
    }

    private static XpsFontOptions Fonts(XpsFontsRequest? request)
    {
        var defaults = new XpsFontOptions();
        return new XpsFontOptions
        {
            Embedding = request?.Embedding ?? defaults.Embedding,
            Obfuscate = request?.Obfuscate ?? defaults.Obfuscate,
            Restricted = request?.Restricted ?? defaults.Restricted,
            SyntheticBold = request?.SyntheticBold ?? defaults.SyntheticBold,
        };
    }

    private static XpsImageOptions Images(XpsImagesRequest? request, bool keepsResolution, ExportRequestChecks check)
    {
        var defaults = new XpsImageOptions();
        check.Range(request?.JpegQuality, 1, 100, "/xps/images/jpegQuality");
        check.Range(request?.SufficientResolution, 36, 2400, "/xps/images/sufficientResolution");
        check.Range(request?.MetafileRasterDpi, 72, 1200, "/xps/images/metafileRasterDpi");
        check.Range(request?.RasterIslandDpi, 72, 1200, "/xps/images/rasterIslandDpi");
        return new XpsImageOptions
        {
            JpegQuality = request?.JpegQuality ?? defaults.JpegQuality,
            PassThroughJpeg = request?.PassThroughJpeg ?? defaults.PassThroughJpeg,
            SufficientResolution = keepsResolution ? null : request?.SufficientResolution ?? defaults.SufficientResolution,
            MetafilesAsPng = request?.MetafilesAsPng ?? defaults.MetafilesAsPng,
            MetafileRasterDpi = request?.MetafileRasterDpi ?? defaults.MetafileRasterDpi,
            RasterIslandDpi = request?.RasterIslandDpi ?? defaults.RasterIslandDpi,
        };
    }
}
