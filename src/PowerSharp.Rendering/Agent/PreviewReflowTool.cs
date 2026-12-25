// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Text;
using PowerSharp.Rendering.Vision;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using ShapeFrame = PowerSharp.Shapes.ShapeFrame;

namespace PowerSharp.Rendering.Reflow;

/// <summary>What <see cref="PreviewReflowTool"/> answers: pictures with a report, or the error of the request.</summary>
public sealed class PreviewReflowResult
{
    internal PreviewReflowResult(IReadOnlyList<VisionImage> images, string? report, string? errorCode, string? jsonPointer, string? errorMessage)
    {
        Images = images;
        Report = report;
        ErrorCode = errorCode;
        JsonPointer = jsonPointer;
        ErrorMessage = errorMessage;
    }

    /// <summary>Gets a picture of each requested slide at the new size, in the order of the request. Its marks are on the shapes that have another place or size. Empty when the request is invalid.</summary>
    public IReadOnlyList<VisionImage> Images { get; }

    /// <summary>Gets the report: compact JSON of the schema <c>reflow-preview</c>, or <see langword="null"/> when the request is invalid.</summary>
    public string? Report { get; }

    /// <summary>Gets the code of the error, such as <c>PSA3806</c> for a size that is out of range, or <see langword="null"/>.</summary>
    public string? ErrorCode { get; }

    /// <summary>Gets the JSON Pointer of the error in the request, such as <c>/size/width</c>.</summary>
    public string? JsonPointer { get; }

    /// <summary>Gets what is wrong with the request.</summary>
    public string? ErrorMessage { get; }
}

/// <summary>
/// The read-only, idempotent tool <c>previewReflow</c> (spec 40 section 12, FR-ENH-122, FR-ENH-903): what <c>resizeSlides</c> would make of a deck. It applies the operation to a copy, so the deck stays
/// as it is, and renders the slides of the copy (RR-ENH-002).
/// </summary>
public static class PreviewReflowTool
{
    /// <summary>Shows a deck at another slide size.</summary>
    /// <param name="presentation">The deck, which is not changed.</param>
    /// <param name="size">The new size.</param>
    /// <param name="mode">How the content follows; <see cref="SlideResizeMode.Reflow"/> lays it out again.</param>
    /// <param name="slides">The refs of the slides to render, such as <c>slide:256</c>, or <see langword="null"/> for every slide.</param>
    /// <param name="options">How the slides are rendered, or <see langword="null"/> for the defaults. A crop and an animation position are refused, and a cache is not used.</param>
    /// <param name="cancellationToken">Cancels the preview.</param>
    /// <returns>The pictures and the report, or the error of the request. The report lists the shapes that moved and the same warnings as <c>resizeSlides</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> or <paramref name="size"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option is invalid or does not apply.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static PreviewReflowResult Run(
        Presentation presentation, SlideSizeJson size, SlideResizeMode mode, IReadOnlyList<string>? slides = null, VisionRenderOptions? options = null, CancellationToken cancellationToken = default)
    {
        return Run(presentation, size, mode, slides, options, fonts: null, cancellationToken);
    }

    /// <summary>Shows a deck with given fonts.</summary>
    internal static PreviewReflowResult Run(
        Presentation presentation, SlideSizeJson size, SlideResizeMode mode, IReadOnlyList<string>? slides, VisionRenderOptions? options, IFontProvider? fonts, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(size);
        options ??= new VisionRenderOptions();
        options.Validate();
        if (options.Crop is not null || options.AnimationPosition is not null)
        {
            throw new ArgumentException("A preview shows whole slides as they are declared; take the crop and the animation position out of the options.", nameof(options));
        }

        var wanted = new List<ElementRef>();
        for (int i = 0; i < (slides?.Count ?? 0); i++)
        {
            string pointer = "/slides/" + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!ElementRef.TryParse(slides![i], out ElementRef? reference))
            {
                return Error(PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, "It is not a ref such as slide:256."));
            }

            if (!RefResolver.Default.TryResolve(presentation, reference, out object? node, out RefError? problem) || node is not Slide)
            {
                return Error(PsaCodes.SchemaViolation, pointer, PsaCodes.Format(PsaCodes.SchemaViolation, problem?.Message ?? "It is not the ref of a slide."));
            }

            wanted.Add(reference);
        }

        using Presentation copy = Copy(presentation, cancellationToken);
        var before = copy.Slides.SelectMany(static slide => Frames(slide)).ToDictionary(static item => item.Ref, static item => item.Frame);
        ApplyResult applied = copy.Apply(
            [new ResizeSlidesOperation { Size = size, Mode = mode }],
            new ApplyOptions { Layout = fonts is null ? RenderingLayoutServices.Default : RenderingLayoutServices.Create(fonts) },
            cancellationToken);
        if (applied.Status != ApplyStatus.Applied)
        {
            // The pointers of the request are those of the operation.
            OpError error = applied.Errors[0];
            return Error(error.Code, error.JsonPointer.StartsWith("/ops/0", StringComparison.Ordinal) ? error.JsonPointer["/ops/0".Length..] : error.JsonPointer, error.Message);
        }

        var images = new List<VisionImage>();
        var reports = new List<ReflowPreviewSlideContract>();
        foreach (Slide slide in slides is null ? copy.Slides : wanted.Distinct().Select(reference => (Slide)RefResolver.Default.Resolve(copy, reference).Node!))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ElementRef[] moved = [.. Frames(slide).Where(item => before.TryGetValue(item.Ref, out ShapeFrame old) && old != item.Frame).Select(static item => item.Ref)];
            VisionImage image = VisionRenderer.Render(slide, options with { MarkOnly = moved.ToHashSet(), Render = options.Render with { Cache = null } }, fonts, cancellationToken);
            images.Add(image);
            reports.Add(new ReflowPreviewSlideContract
            {
                Ref = ElementRef.Of(slide).ToString(),
                Number = copy.Slides.IndexOf(slide) + 1,
                Image = images.Count - 1,
                Moved = [.. moved.Select(static reference => reference.ToString())],
            });
        }

        string report = ReflowPreviewContract.ToJson(new ReflowPreviewContract
        {
            WidthEmu = copy.SlideSize.Width.Emu,
            HeightEmu = copy.SlideSize.Height.Emu,
            Mode = mode,
            Slides = reports,
            Warnings = [.. applied.Operations[0].Diagnostics.Where(static item => item.Severity >= DiagnosticSeverity.Warning).Select(static item => new ReflowPreviewWarningContract { Code = item.Code, Ref = item.Ref, Message = item.Message })],
        });
        return new PreviewReflowResult(images, report, null, null, null);
    }

    // A member of a group stays where it is in the group, so the shapes of the slide say what moves.
    private static IEnumerable<(ElementRef Ref, ShapeFrame Frame)> Frames(Slide slide)
    {
        foreach (Shape shape in slide.Shapes.Shapes)
        {
            if (ElementRef.TryOf(shape, out ElementRef? reference))
            {
                yield return (reference, shape.GetEffectiveFrame().Value);
            }
        }
    }

    // Through a file in memory: the copy has the same refs and shares nothing with the original.
    private static Presentation Copy(Presentation presentation, CancellationToken cancellationToken)
    {
        using var stream = new MemoryStream();
        presentation.SaveAsync(
            stream, presentation.VbaProject is null ? DocumentFormat.Pptx : DocumentFormat.Pptm, new SaveOptions(), FormatTable.BuiltIn, cancellationToken, isCopyInMemory: true).AsTask().GetAwaiter().GetResult();
        stream.Position = 0;
        return Presentation.Load(stream, new LoadOptions { Password = presentation.Security.Password });
    }

    private static PreviewReflowResult Error(string code, string pointer, string message)
    {
        return new PreviewReflowResult([], null, code, pointer, message);
    }
}
