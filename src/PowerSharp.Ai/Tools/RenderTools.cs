// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Ai;

/// <summary><c>render_slide</c>: an image of a slide with numbered marks, and the map from marks to refs (FR-AIS-012).</summary>
internal sealed class RenderSlideTool(ToolsetOptions options) : Tool<RenderSlideArguments>(s_definition.Value, options, ToolJsonContext.Default.RenderSlideArguments)
{
    internal const string ImageProperties = """
        "version": { "type": "integer", "description": "The version of the deck that the image shows." },
        "mediaType": { "type": "string", "description": "The media type of the image." }
        """;

    internal const string SizeProperty = """
        "maxLongEdge": { "type": "integer", "minimum": 64, "maximum": 8192, "description": "The longer side of the image in pixels; 1568 by default. The host limits the pixels." }
        """;

    internal const string FormatProperty = """
        "format": { "type": "string", "enum": ["png", "jpeg"], "default": "png", "description": "The image format." }
        """;

    internal const string ChartsProperty = """
        "charts": {
          "type": "object",
          "description": "What charts have beyond what PowerPoint draws. The deck does not change.",
          "properties": {
            "colorVisionSafe": { "type": "boolean", "default": false, "description": "Tells series apart by pattern, dash and symbol too." },
            "resolveLabelCollisions": { "type": "boolean", "default": false, "description": "Moves data labels that cover each other." },
            "dataTable": { "type": "string", "enum": ["off", "auto", "always"], "default": "auto", "description": "The data as a table for screen readers, in tagged PDF only." }
          },
          "additionalProperties": false
        }
        """;

    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "render_slide",
        "Render slide",
        "Draws a slide as an image to look at. Shapes get numbered marks; entries maps each mark to its ref. Look after every change of the layout. Example: {\"slide\":\"slide:256\"}",
        ToolSchemas.Input(
            $$"""
            {{ToolSchemas.DeckProperty}},
            {{DescribeSlideTool.SlideProperty}},
            {{SizeProperty}},
            "marks": { "type": "boolean", "default": true, "description": "Whether the numbers are drawn. entries maps the shapes in either case." },
            "markScope": { "type": "string", "enum": ["topLevelShapes", "allShapes", "textShapes", "picturesAndFrames"], "default": "topLevelShapes", "description": "Which shapes get marks." },
            "crop": { "type": "string", "description": "Ref of a shape of the slide to show alone and larger." },
            {{ChartsProperty}},
            {{FormatProperty}}
            """,
            "\"slide\""),
        ToolSchemas.Published(
            "mark-map",
            "\"slide\": { \"type\": \"string\", \"description\": \"Ref of the slide.\" }," + ImageProperties + ",\"scale\": { \"type\": \"number\", \"description\": \"Pixels of the image for each point of the slide.\" }",
            ["slide", "version", "mediaType", "scale"]),
        ToolAnnotations.Reads));

    /// <summary>The pixels that an image may have: those of the profile, more when the caller asks for a longer side, never more than the host allows.</summary>
    internal static long PixelsOf(int? maxLongEdge, ToolsetOptions options)
    {
        long wanted = maxLongEdge is { } edge ? Math.Max((long)edge * edge, 1) : VisionProfiles.Standard.MaxPixels;
        return Math.Min(wanted, options.MaxRenderPixels);
    }

    private protected override async ValueTask<ToolOutcome> RunAsync(RenderSlideArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(ResolveDeck(arguments.Deck), Render, cancellationToken).ConfigureAwait(false);

        ToolOutcome Render(OpenDeck deck)
        {
            Slide slide = ResolveSlide(deck.Presentation, arguments.Slide, "/slide");
            ElementRef? crop = arguments.Crop is { } text ? ResolveRefs(deck.Presentation, [text], "/crop")![0] : null;
            VisionImage image;
            try
            {
                image = slide.RenderForVision(
                    new VisionRenderOptions
                    {
                        MaxLongEdge = arguments.MaxLongEdge ?? VisionProfiles.Standard.MaxLongEdge,
                        MaxPixels = PixelsOf(arguments.MaxLongEdge, Options),
                        Format = arguments.Format,
                        Marks = arguments.Marks,
                        MarkScope = arguments.MarkScope,
                        Crop = crop,
                        Render = new RenderOptions { Charts = arguments.Charts?.ToOptions() ?? ChartRenderOptions.Default },
                    },
                    cancellationToken);
            }
            catch (ArgumentException) when (crop is not null)
            {
                throw new ToolFailureException(ToolError.Of(PsaCodes.WrongTargetKind) with
                {
                    Pointer = "/crop",
                    Target = MessageText.Sanitize(arguments.Crop),
                    Hint = "Give the ref of a shape of the same slide.",
                });
            }

            var reference = ElementRef.Of(slide);
            JsonObject root = ToolJson.Read(image.Marks.ToJson());
            root["slide"] = reference.ToString();
            root["version"] = image.DeckVersion;
            root["mediaType"] = image.MediaType;
            root["scale"] = image.Scale;
            string result = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(ToolJson.Write(root), TrimmableList.Of("entries", "ref"));
            return new ToolOutcome(result) { Images = [new DataContent(image.Data, image.MediaType)], Deck = deck.Handle, Slide = reference };
        }
    }
}

/// <summary><c>render_contact_sheet</c>: small images of many slides in one.</summary>
internal sealed class RenderContactSheetTool(ToolsetOptions options)
    : Tool<RenderContactSheetArguments>(s_definition.Value, options, ToolJsonContext.Default.RenderContactSheetArguments)
{
    private static readonly Lazy<ToolDefinition> s_definition = new(static () => new ToolDefinition(
        "render_contact_sheet",
        "Render contact sheet",
        "Draws many slides small in one image, to judge the deck as a whole. cells maps each picture to its slide. Example: {\"first\":1,\"last\":12}",
        ToolSchemas.Input($$"""
            {{ToolSchemas.DeckProperty}},
            "first": { "type": "integer", "minimum": 1, "description": "The first slide, counted from 1." },
            "last": { "type": "integer", "minimum": 1, "description": "The last slide, counted from 1." },
            "columns": { "type": "integer", "minimum": 1, "maximum": 50, "description": "The number of columns; chosen by default." },
            {{RenderSlideTool.SizeProperty}},
            "includeHidden": { "type": "boolean", "default": false, "description": "Whether hidden slides are drawn." },
            {{RenderSlideTool.FormatProperty}}
            """),
        ToolSchemas.Output(
            RenderSlideTool.ImageProperties + """
            ,
            "width": { "type": "integer", "description": "The width of the image in pixels." },
            "height": { "type": "integer", "description": "The height of the image in pixels." },
            "cells": {
              "type": "array",
              "items": {
                "type": "object",
                "properties": {
                  "slide": { "type": "string", "description": "Ref of the slide." },
                  "number": { "type": "integer", "description": "The position of the slide, counted from 1." },
                  "bounds": {
                    "type": "object",
                    "properties": { "x": { "type": "integer" }, "y": { "type": "integer" }, "width": { "type": "integer" }, "height": { "type": "integer" } },
                    "required": ["x", "y", "width", "height"],
                    "description": "Where the slide is in the image, in pixels."
                  }
                },
                "required": ["slide", "number", "bounds"]
              }
            }
            """,
            "\"version\",\"mediaType\",\"width\",\"height\",\"cells\""),
        ToolAnnotations.Reads));

    private protected override async ValueTask<ToolOutcome> RunAsync(RenderContactSheetArguments arguments, JsonElement json, CancellationToken cancellationToken)
    {
        return await Session.UseAsync(ResolveDeck(arguments.Deck), Render, cancellationToken).ConfigureAwait(false);

        ToolOutcome Render(OpenDeck deck)
        {
            int count = deck.Presentation.Slides.Count;
            int first = arguments.First ?? 1;
            int last = Math.Min(arguments.Last ?? count, count);
            if (first > last)
            {
                throw new ToolFailureException(ToolError.Of(PsaCodes.ValueOutOfRange, "The deck has " + MessageText.Invariant(count) + " slides.") with
                {
                    Pointer = arguments.First is null ? "/last" : "/first",
                    Expected = count == 0 ? [] : ["1.." + MessageText.Invariant(last)],
                    Found = MessageText.Invariant(first),
                    Hint = count == 0 ? "Add a slide first." : "Give a first slide that is not after the last one.",
                });
            }

            ContactSheet sheet;
            try
            {
                sheet = deck.Presentation.RenderContactSheet(
                    new ContactSheetOptions
                    {
                        Slides = PageSelection.SlideRange(first - 1, last - 1) with { IncludeHidden = arguments.IncludeHidden },
                        Columns = arguments.Columns,
                        MaxLongEdge = arguments.MaxLongEdge ?? VisionProfiles.Standard.MaxLongEdge,
                        MaxPixels = RenderSlideTool.PixelsOf(arguments.MaxLongEdge, Options),
                        Format = arguments.Format,
                        Render = new RenderOptions { Progress = Progress },
                    },
                    cancellationToken);
            }
            catch (ArgumentException)
            {
                // No visible slide in the range, or too many slides for the size: both depend on the deck and not on the form of the arguments.
                throw new ToolFailureException(ToolError.Of(PsaCodes.ValueOutOfRange, "The slides do not fit into one image, or all of them are hidden.") with
                {
                    Pointer = "/first",
                    Hint = "Ask for fewer slides or columns or a larger image, or set includeHidden.",
                });
            }

            string cells = ToolJson.Write(writer =>
            {
                writer.WriteNumber("version", deck.Presentation.Version);
                writer.WriteString("mediaType", sheet.Image.MediaType);
                writer.WriteNumber("width", sheet.Image.Width);
                writer.WriteNumber("height", sheet.Image.Height);
                writer.WriteStartArray("cells");
                foreach (ContactSheetCell cell in sheet.Cells)
                {
                    writer.WriteStartObject();
                    writer.WriteString("slide", cell.Slide.ToString());
                    writer.WriteNumber("number", cell.Index + 1);
                    writer.WriteStartObject("bounds");
                    writer.WriteNumber("x", cell.Bounds.X);
                    writer.WriteNumber("y", cell.Bounds.Y);
                    writer.WriteNumber("width", cell.Bounds.Width);
                    writer.WriteNumber("height", cell.Bounds.Height);
                    writer.WriteEndObject();
                    writer.WriteEndObject();
                }

                writer.WriteEndArray();
            });
            string result = new ResultBudget(Options.MaxResultTokens, Options.Tokens).Fit(cells, TrimmableList.Of("cells", "slide"));
            return new ToolOutcome(result) { Images = [new DataContent(sheet.Image.Data, sheet.Image.MediaType)], Deck = deck.Handle };
        }
    }
}
