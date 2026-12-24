// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Pictures;

/// <summary><c>compressImages</c> (spec 14 section 12.3, FR-IMG-664): the compression engine of section 6.5 as an operation.</summary>
internal static class CompressImagesOperations
{
    // The nodes of the scope, as the validator resolved them.
    private static readonly ConditionalWeakTable<CompressImagesOperation, List<ModelNode>> s_scopes = [];

    public static void Validate(CompressImagesOperation operation, ValidationContext context)
    {
        ValidateRanges(operation.TargetPpi, operation.JpegQuality, string.Empty, context);
        if (operation.ContentAware == true)
        {
            OutOfRange(context, "/contentAware", "false", "true");
        }

        if (context.Layout.Images is null)
        {
            PictureErrors.Report(context, PictureErrors.NoService, "");
        }

        if (operation.Scope is { } scope)
        {
            var nodes = new List<ModelNode>(scope.Count);
            for (int i = 0; i < scope.Count; i++)
            {
                if (context.TryResolveTarget(scope[i], "/scope/" + i.ToString(CultureInfo.InvariantCulture), out object? node) && node is ModelNode model)
                {
                    nodes.Add(model);
                }
            }

            s_scopes.AddOrUpdate(operation, nodes);
        }
    }

    /// <summary>Checks the numbers, which <c>compressPresentation</c> has too.</summary>
    internal static void ValidateRanges(TargetPpiJson? targetPpi, int? jpegQuality, string pointer, ValidationContext context)
    {
        if (targetPpi is { } target && !TryGetOptions(target.Value, out _, out _))
        {
            OutOfRange(context, pointer + "/targetPpi", "330, 220, 150, 96, 72, \"document\" or 36 to 1200", target.Value.ToString());
        }

        if (jpegQuality is { } quality && quality is < 1 or > 100)
        {
            OutOfRange(context, pointer + "/jpegQuality", "1 to 100", quality.ToString(CultureInfo.InvariantCulture));
        }
    }

    public static void Apply(CompressImagesOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        List<ModelNode>? scope = operation.Scope is not null && s_scopes.TryGetValue(operation, out List<ModelNode>? nodes) ? nodes : null;
        _ = TryGetOptions(operation.TargetPpi?.Value, out PictureResolution resolution, out int? custom);
        var options = new PictureCompressionOptions(
            resolution,
            custom,
            operation.DeleteCroppedAreas ?? true,
            operation.JpegQuality ?? 90,
            operation.ConvertUncompressed ?? true);

        if (operation.TranscodeIncompatible ?? true)
        {
            Transcode(context, scope);
        }

        var kept = new List<PictureFrame>();
        IReadOnlyList<ImageChange> changes = CompressionPlanner.Plan(presentation, options, context.Layout.Images!, scope, context.Scope.Cancellation, kept);
        var changed = new List<ElementRef>();
        foreach (ImageChange change in changes)
        {
            foreach ((PresentationImage image, ImageUsage usage) in presentation.Images.ListUses())
            {
                if (ReferenceEquals(image, change.Source) && ElementRef.TryOf(usage.Node, out ElementRef? owner))
                {
                    context.ReportChanging(owner);
                    changed.Add(owner);
                }
            }

            var made = new HashSet<NewImage>(ReferenceEqualityComparer.Instance);
            if (change.Replacement is { } replacement)
            {
                _ = made.Add(replacement);
            }

            foreach (CroppedFrame cropped in change.Cropped)
            {
                _ = made.Add(cropped.Image);
            }

            long after = 0;
            foreach (NewImage image in made)
            {
                after += image.Data.Length;
            }

            context.Scope.Diagnostics.Report(
                DiagnosticDescriptors.PictureRecompressed,
                arguments:
                [
                    new("image", "image:" + change.Source.Id.ToShortString()),
                    new("before", change.Source.ByteLength.ToString(CultureInfo.InvariantCulture)),
                    new("after", after.ToString(CultureInfo.InvariantCulture)),
                ],
                deduplicationKey: change.Source.Id.ToString());
        }

        CompressionPlanner.Apply(presentation, changes, CompressionPlanner.GetState(options.GetTargetPpi(presentation.ImageSettings)));
        foreach (ElementRef reference in changed)
        {
            context.ReportChanged(reference);
        }

        foreach (PictureFrame frame in kept)
        {
            string reference = ElementRef.Of(frame).ToString();
            context.Scope.Diagnostics.Report(DiagnosticDescriptors.PictureCropKept, deduplicationKey: reference, elementRef: reference);
        }
    }

    // The formats that PowerPoint may not display become PNG or JPEG first, so that the compression sees what a viewer can show (spec 14 section 6.2.7).
    private static void Transcode(ApplyContext context, List<ModelNode>? scope)
    {
        if (context.Layout.ImageTranscoder is not { } transcoder || context.IsDryRun)
        {
            return;
        }

        Presentation presentation = context.Presentation;
        var sources = new List<PresentationImage>();
        var owners = new List<ElementRef>();
        foreach ((PresentationImage image, ImageUsage usage) in presentation.Images.ListUses())
        {
            if (image.Format is ImageFormat.WebP or ImageFormat.Avif or ImageFormat.JpegXl or ImageFormat.Heic
                && (scope is null || IsUnder(usage.Node, scope)))
            {
                if (!sources.Contains(image))
                {
                    sources.Add(image);
                }

                if (ElementRef.TryOf(usage.Node, out ElementRef? owner))
                {
                    owners.Add(owner);
                }
            }
        }

        foreach (ElementRef owner in owners)
        {
            context.ReportChanging(owner);
        }

        foreach (PresentationImage source in sources)
        {
            if (transcoder.Transcode(source.ReadAllBytes(), context.Scope.Cancellation) is { } converted)
            {
                presentation.Images.ReplaceEverywhere(source, presentation.Images.Add(converted));
                context.Scope.Diagnostics.Report(DiagnosticDescriptors.ImageTranscoded, deduplicationKey: source.Id.ToString());
            }
        }

        foreach (ElementRef owner in owners)
        {
            context.ReportChanged(owner);
        }
    }

    private static bool IsUnder(ModelNode node, List<ModelNode> roots)
    {
        for (ModelNode? current = node; current is not null; current = current.Parent)
        {
            if (roots.Contains(current))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryGetOptions(JsonElement? target, out PictureResolution resolution, out int? custom)
    {
        resolution = PictureResolution.Document;
        custom = null;
        if (target is not { } value)
        {
            return true;
        }

        if (value.ValueKind == JsonValueKind.String)
        {
            return value.GetString() == "document";
        }

        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out int ppi) || ppi is < 36 or > 1200)
        {
            return false;
        }

        resolution = ppi switch
        {
            330 => PictureResolution.Ppi330,
            220 => PictureResolution.Ppi220,
            150 => PictureResolution.Ppi150,
            96 => PictureResolution.Ppi96,
            72 => PictureResolution.Ppi72,
            _ => PictureResolution.Custom,
        };
        custom = resolution == PictureResolution.Custom ? ppi : null;
        return true;
    }

    private static void OutOfRange(ValidationContext context, string pointer, string expected, string found)
    {
        PictureErrors.Report(context, PictureErrors.CompressionRange, pointer, expected: [expected], found: found);
    }
}
