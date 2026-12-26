// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Conversion.Export;
using PowerSharp.Export.Svg;
using PowerSharp.Export.Svg.Requests;
using PowerSharp.Export.Web;
using PowerSharp.Export.Web.Requests;
using PowerSharp.Export.Xps;
using PowerSharp.Export.Xps.Requests;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Export.Requests;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Contracts;
using PowerSharp.Shapes;
using RasterSize = PowerSharp.Primitives.Geometry.SizeF;

namespace PowerSharp.Conversion;

// The members of a request that have the name of their format (spec 28 section 12, spec 29 section 12, spec 25 section 12).
public sealed partial class ExportOperations
{
    private static readonly TiffOptions s_tiff = new();

    // A member of another format would be ignored, so it is told.
    private static void CheckFormatOptions(Plan plan, List<OpError> errors)
    {
        foreach ((string name, JsonElement? json) in plan.Request.FormatOptions)
        {
            if (json is not null && name != plan.Format.Name)
            {
                errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/" + name, "The member belongs to the format " + name + ".", ["format: " + name], plan.Format.Name));
            }
        }
    }

    private static void PrepareOptions(Presentation presentation, Plan plan, List<OpError> errors)
    {
        string? target = plan.Request.Output?.Target;
        var page = new RasterSize((float)presentation.SlideSize.Width.ToPoints(), (float)presentation.SlideSize.Height.ToPoints());
        switch (plan.Format.Format)
        {
            case ExportFormat.Xps:
                plan.Xps = XpsRequestValidator.ResolveVariant(XpsRequestMapper.Map(plan.Request.Xps, errors), target, errors) with
                {
                    Layout = plan.Layout,
                    SlideFrame = plan.Request.SlideFrame == true ? new SlideFrameStyle() : null,
                };
                break;

            case ExportFormat.Svg:
                {
                    SvgDeckOptions deck = SvgRequestMapper.Map(plan.Request.Svg, out SvgExportRequest request, errors);
                    if (errors.Count == 0)
                    {
                        plan.Shapes = SvgRequestValidator.FindShapes(presentation, plan.Positions, request.Shapes, "/svg/shapes", errors);
                        deck = deck with { Svg = deck.Svg with { Callbacks = SvgRequestValidator.MakeCallbacks(presentation, plan.Positions, request.ShapeAttributes, errors) } };
                    }

                    plan.Svg = deck;
                    break;
                }

            case ExportFormat.Emf:
                {
                    plan.Emf = SvgRequestMapper.MapEmf(plan.Request.Emf, out EmfExportRequest request, errors);
                    if (errors.Count == 0)
                    {
                        plan.Shapes = SvgRequestValidator.FindShapes(presentation, plan.Positions, request.Shapes, "/emf/shapes", errors);
                    }

                    break;
                }

            case ExportFormat.Png:
                plan.Raster = MapRaster(plan.Request.Png, "/png", RasterFormat.Png, page, errors);
                break;
            case ExportFormat.Jpeg:
                plan.Raster = MapRaster(plan.Request.Jpeg, "/jpeg", RasterFormat.Jpeg, page, errors);
                break;
            case ExportFormat.Tiff:
                plan.Tiff = MapTiff(plan.Request.Tiff, page, errors);
                break;
            case ExportFormat.Html:
                plan.Html = WebRequestMapper.MapHtml(plan.Request.Html, HtmlNotesOptions.FromPageLayout(plan.Layout), out bool hasFiles, errors);
                plan.HasWebFiles = hasFiles;
                break;
            case ExportFormat.Html5:
                plan.Html5 = WebRequestMapper.MapHtml5(plan.Request.Html5, HtmlNotesOptions.FromPageLayout(plan.Layout), out bool hasParts, errors);
                plan.HasWebFiles = hasParts;
                break;
            case ExportFormat.Markdown:
                plan.Markdown = WebRequestMapper.MapMarkdown(plan.Request.Markdown, errors);
                break;
            case ExportFormat.Xaml:
                plan.Xaml = WebRequestMapper.MapXaml(plan.Request.Xaml, out bool hasPattern, errors);
                plan.HasXamlNames = hasPattern;
                break;
            case ExportFormat.Gif:
                plan.Gif = WebRequestMapper.MapGif(plan.Request.Gif, errors);
                break;
            case null:
                plan.Frames = WebRequestMapper.MapFrames(plan.Request.Frames, MaxFrames, errors);
                break;
            default:
                break;
        }
    }

    // Some web formats have an option of their own for hidden slides (spec 30 section 12.1); the slides are selected before the options are read.
    private static bool AsksForHiddenSlides(ExportRequest request)
    {
        foreach ((string name, JsonElement? json) in request.FormatOptions)
        {
            if (name == request.Format && json is { ValueKind: JsonValueKind.Object } options && options.TryGetProperty("includeHiddenSlides", out JsonElement hidden))
            {
                return hidden.ValueKind == JsonValueKind.True;
            }
        }

        return false;
    }

    private static RasterOptions? MapRaster(JsonElement? json, string slot, RasterFormat format, RasterSize page, List<OpError> errors)
    {
        var defaults = new RasterOptions();
        return json is null || !TryRead(json.Value, RasterJsonContext.Default.RasterOptionsContract, slot, contract => contract.ToOptions(defaults), errors, out RasterOptions? options)
            ? null
            : CheckRaster(options, slot, format, page, errors);
    }

    private static TiffOptions? MapTiff(JsonElement? json, RasterSize page, List<OpError> errors)
    {
        if (json is not { } element)
        {
            return null;
        }

        // The request itself has the members for these two, and they apply to every format.
        if (element.ValueKind == JsonValueKind.Object && element.TryGetProperty("render", out JsonElement render) && render.ValueKind == JsonValueKind.Object)
        {
            foreach ((string name, string instead) in new[] { ("pageLayout", "layout"), ("includeHiddenSlides", "includeHidden") })
            {
                if (render.TryGetProperty(name, out _))
                {
                    errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, "/tiff/render/" + name, "The request has the member " + instead + " for this.", [instead]));
                    return null;
                }
            }
        }

        if (!TryRead(element, RasterJsonContext.Default.TiffOptionsContract, "/tiff", static contract => contract.ToOptions(), errors, out TiffOptions? options))
        {
            return null;
        }

        return CheckRaster(options.Raster, "/tiff/raster", RasterFormat.Tiff, page, errors) is { } raster ? options with { Raster = raster } : null;
    }

    private static RasterOptions? CheckRaster(RasterOptions options, string slot, RasterFormat format, RasterSize page, List<OpError> errors)
    {
        int before = errors.Count;
        if (options.IsFormatSet && options.Format != format)
        {
            string name = JsonNamingPolicy.CamelCase.ConvertName(format.ToString());
            errors.Add(ExportRequestJson.Error(
                PsaCodes.SchemaViolation, slot + "/format", "The format is the one of the request.", [name], JsonNamingPolicy.CamelCase.ConvertName(options.Format.ToString()), "Leave the member out."));
            return null;
        }

        options = options with { Format = format };
        new ExportRequestChecks(errors).Range(options.JpegQuality, 1, 100, slot + "/jpegQuality");
        foreach (OpError error in RasterParameterValidator.Validate(options, page))
        {
            errors.Add(new OpError(error.Code, null, null, slot + error.JsonPointer, error.Message, null, error.Expected, error.Found, error.Hint));
        }

        return errors.Count == before ? options : null;
    }

    private static bool TryRead<TContract, TOptions>(
        JsonElement json, JsonTypeInfo<TContract> type, string slot, Func<TContract, TOptions> convert, List<OpError> errors,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out TOptions? options)
        where TContract : class
        where TOptions : class
    {
        options = null;
        if (!ExportRequestJson.TryRead(json, type, slot, out TContract? contract, out OpError? error))
        {
            errors.Add(error);
            return false;
        }

        try
        {
            options = convert(contract);
            return true;
        }
        catch (ArgumentException)
        {
            // A length or a color that its own type refuses.
            errors.Add(ExportRequestJson.Error(PsaCodes.ValueOutOfRange, slot, "A value of the options is outside its range."));
            return false;
        }
    }

    // The files of SVG and EMF in a ZIP file, with the names of the request, and shapes in place of slides (spec 29 section 12.3).
    private static DispatchResult WriteDrawings(Presentation presentation, Plan plan, DispatchTarget target, ConvertOptions options, CancellationToken ct)
    {
        ExportPageSelection pages = ExportPageSelection.FromPositions([.. plan.Positions]) with { IncludeHidden = true };
        IExportOutput? resources = plan.HasExternalFiles ? target.Output : null;
        if (plan.Shapes.Count > 0)
        {
            return WriteShapes(plan, target, options, resources, ct);
        }

        if (plan.Svg is { } svg)
        {
            SvgExportOptions page = options.Svg!;
            SvgDeckExportResult drawings = presentation.SaveAsSvg(
                target.Output, svg with { Pages = pages, Svg = page with { Resources = resources, Runtime = FormatDispatch.Runtime(page.Runtime, target, options) } }, ct);
            return new DispatchResult(drawings.Files.Count, drawings);
        }

        EmfExportOptions emf = options.Emf!;
        EmfDeckExportResult result = presentation.SaveAsEmf(target.Output, plan.Emf! with { Pages = pages, Emf = emf with { Runtime = FormatDispatch.Runtime(emf.Runtime, target, options) } }, ct);
        return new DispatchResult(result.Files.Count, result);
    }

    private static DispatchResult WriteShapes(Plan plan, DispatchTarget target, ConvertOptions options, IExportOutput? resources, CancellationToken ct)
    {
        for (int i = 0; i < plan.Shapes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            Shape shape = plan.Shapes[i];
            Slide slide = shape.FindAncestor<Slide>()!;
            string stem = FormattableString.Invariant($"shape-{slide.Id}-{shape.Id}");

            // A ZIP file takes one file at a time, and the pictures of a drawing are written before it.
            using var drawing = new MemoryStream();
            if (plan.Svg is not null)
            {
                SvgExportOptions svg = options.Svg! with { Runtime = FormatDispatch.Quiet(options.Svg!.Runtime, target, options) };
                _ = shape.SaveAsSvg(drawing, resources is null ? svg : svg with { Resources = new FolderOutput(resources, stem + "/"), ResourceUrl = resource => stem + "/" + SvgResourceUrl(resource) }, ct);
            }
            else
            {
                _ = shape.SaveAsEmf(drawing, options.Emf! with { Runtime = FormatDispatch.Quiet(options.Emf!.Runtime, target, options) }, ct);
            }

            using (Stream file = target.Output.CreateFile(stem + plan.Extension, plan.Format.MediaType))
            {
                drawing.WriteTo(file);
            }

            FormatDispatch.Report(target, i + 1, plan.Shapes.Count, slide.Index);
        }

        return new DispatchResult(plan.Shapes.Count);
    }

    private static string SvgResourceUrl(SvgResource resource)
    {
        return PowerSharp.Export.Svg.Images.SvgResourceWriter.EncodePath(resource.SuggestedPath);
    }

    // The files of one shape in a folder of their own: two shapes can have pictures with the same name.
    private sealed class FolderOutput(IExportOutput output, string folder) : IExportOutput
    {
        public Stream CreateFile(string relativePath, string contentType)
        {
            return output.CreateFile(folder + relativePath, contentType);
        }

        public bool Exists(string relativePath)
        {
            return output.Exists(folder + relativePath);
        }
    }
}
