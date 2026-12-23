// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The data of the result is points and percent (spec 12 section 12.3).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Fonts;

/// <summary>How <c>fitText</c> makes text fit.</summary>
public enum FitTextMode
{
    /// <summary>The scales of normal autofit are computed.</summary>
    Autofit,

    /// <summary>All text gets the largest size at which it fits.</summary>
    ShrinkFont,
}

/// <summary>Makes text fit its shape (spec 12 section 12.3, FR-LYT-454). It needs the layout services of the rendering package.</summary>
public sealed record FitTextOperation() : DeckOperation("fitText")
{
    /// <summary>Gets the ref of a shape or its text.</summary>
    public string? Target { get; init; }

    /// <summary>Gets several refs.</summary>
    public IReadOnlyList<string>? Targets { get; init; }

    /// <summary>Gets how the text is made to fit.</summary>
    [JsonConverter(typeof(FitTextModeConverter))]
    public FitTextMode Mode { get; init; }

    /// <summary>Gets the smallest size for the mode <c>shrinkFont</c>; 10 points when left out.</summary>
    public LengthJson? MinSize { get; init; }

    /// <summary>Gets the largest size for the mode <c>shrinkFont</c>, or <see langword="null"/> for the largest size of the text, which then only gets smaller.</summary>
    public LengthJson? MaxSize { get; init; }

    /// <summary>Gets whether shapes whose text is locked are changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class FitTextModeConverter() : JsonStringEnumConverter<FitTextMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class FitTextOperations
{
    private static readonly Length s_defaultMinimum = Length.FromPoints(10);

    public static void Validate(FitTextOperation operation, ValidationContext context)
    {
        if (context.Layout.TextFit is not ITextFitter)
        {
            FontOperationErrors.NeedsLayout(context, "fitText");
        }

        Length? minimum = Size(operation.MinSize, "/minSize");
        Length? maximum = Size(operation.MaxSize, "/maxSize");
        if (maximum is { } most && most < (minimum ?? s_defaultMinimum))
        {
            context.Report(
                PsaCodes.ValueOutOfRange, "/maxSize", "maxSize is smaller than minSize, which is 10pt when left out.", null, ["minSize or more"], operation.MaxSize!.ToString(),
                "Give a maxSize that is not below minSize.");
        }

        foreach ((string target, string pointer) in TextTargets.List(context, operation.Target, operation.Targets) ?? [])
        {
            Check(context, target, pointer, operation.OverrideLocks);
        }

        Length? Size(LengthJson? value, string pointer)
        {
            if (value is null)
            {
                return null;
            }

            if (operation.Mode == FitTextMode.Autofit)
            {
                context.Report(
                    PsaCodes.SchemaViolation, pointer, pointer[1..] + " goes with the mode shrinkFont.", null, ["mode shrinkFont"], "mode autofit",
                    "Leave " + pointer[1..] + " out, or set mode to shrinkFont.");
                return null;
            }

            if (!value.TryResolve(context, pointer, null, out Length size))
            {
                return null;
            }

            return context.CheckRange(size, Length.FromPoints(1), Length.FromPoints(4000), pointer) ? size : null;
        }
    }

    public static void Apply(FitTextOperation operation, ApplyContext context)
    {
        var fitter = (ITextFitter)context.Layout.TextFit!;
        var results = new JsonArray();
        foreach (string target in TextTargets.List(operation.Target, operation.Targets))
        {
            ModelNode node = context.ResolveTarget<ModelNode>(target);
            _ = TextTargets.TryOwner(node, out TextBody? body, out _);
            ElementRef reference = TextTargets.RefOf(node);
            JsonObject result = operation.Mode == FitTextMode.Autofit
                ? FitByAutofit(context, fitter, body!, reference)
                : FitBySize(operation, context, fitter, body!, reference);
            results.Add((JsonNode)result);
            context.ReportChanged(reference);
        }

        context.ReportData(FontEmbeddingOperations.ToData(new JsonObject { ["results"] = results }));
    }

    private static JsonObject FitByAutofit(ApplyContext context, ITextFitter fitter, TextBody body, ElementRef reference)
    {
        TextFitOutcome fit = fitter.FitByAutofit(body, context.Scope.Cancellation);
        body.Properties.Autofit = new Autofit.Normal(
            fit.FontScale == Ratio.One ? null : fit.FontScale,
            fit.LineSpacingReduction == Ratio.Zero ? null : fit.LineSpacingReduction);
        double scale = Math.Round(fit.FontScale.Percent, 1);
        if (fit.Overflow > Length.Zero)
        {
            FontOperationErrors.StillOverflows(context, reference.ToString(), TextOperationErrors.Say($"a font scale of {scale:0.#}%"), fit.Overflow.ToPoints());
        }

        return new JsonObject
        {
            ["target"] = reference.ToString(),
            ["fits"] = fit.Overflow <= Length.Zero,
            ["fontScale"] = scale,
            ["lineSpacingReduction"] = Math.Round(fit.LineSpacingReduction.Percent, 1),
        };
    }

    private static JsonObject FitBySize(FitTextOperation operation, ApplyContext context, ITextFitter fitter, TextBody body, ElementRef reference)
    {
        Length largest = body.Paragraphs.SelectMany(static paragraph => paragraph.Items).Select(SizeOf).DefaultIfEmpty(Length.Zero).Max();
        if (operation.MaxSize is null && fitter.FitsAsDeclared(body, context.Scope.Cancellation))
        {
            // Text that fits is not made uniform.
            DropScale(body);
            return Result(reference, largest, fits: true);
        }

        Length minimum = operation.MinSize?.Resolve(Length.Zero) ?? s_defaultMinimum;
        Length maximum = operation.MaxSize?.Resolve(Length.Zero) ?? largest;
        minimum = operation.MaxSize is null && maximum < minimum ? maximum : minimum;
        TextFitOutcome fit = fitter.FitBySize(body, minimum, maximum, context.Scope.Cancellation);
        body.ApplyRunFormat(new RunFormatPatch { Size = fit.Size });

        DropScale(body);
        if (fit.Overflow > Length.Zero)
        {
            FontOperationErrors.StillOverflows(context, reference.ToString(), TextOperationErrors.Say($"{fit.Size.ToPoints():0.#} pt"), fit.Overflow.ToPoints());
        }

        return Result(reference, fit.Size, fit.Overflow <= Length.Zero);
    }

    private static JsonObject Result(ElementRef reference, Length size, bool fits)
    {
        return new JsonObject { ["target"] = reference.ToString(), ["fits"] = fits, ["fontSize"] = Math.Round(size.ToPoints(), 1) };
    }

    // The sizes fit as they are written, so a declared scale would make them smaller again.
    private static void DropScale(TextBody body)
    {
        if (body.Properties.Autofit is Autofit.Normal { FontScale: not null } or Autofit.Normal { LineSpacingReduction: not null })
        {
            body.Properties.Autofit = new Autofit.Normal(null, null);
        }
    }

    private static Length SizeOf(InlineItem item)
    {
        return item switch
        {
            Run run => run.GetEffective().Size,
            TextField field => field.GetEffective().Size,
            _ => Length.Zero,
        };
    }

    private static void Check(ValidationContext context, string target, string pointer, bool overrideLocks)
    {
        if (!TextTargets.RefuseRange(context, target, pointer) || !context.TryResolveTarget(target, pointer, out object? node))
        {
            return;
        }

        if (!TextTargets.TryOwner(node, out TextBody? body, out ModelNode? owner) || body is null)
        {
            TextTargets.ReportNoText(context, node, pointer, "a shape with text or its text");
        }
        else if (body.Parent is not PowerSharp.Shapes.AutoShape shape)
        {
            context.Report(
                PsaCodes.WrongTargetKind, pointer, "Only the text of a shape has an area that does not grow with it.", TextTargets.RefOf(owner).ToString(), ["a shape or its text"],
                body.Parent?.GetType().Name ?? "a text", "Use autoFitTable for the text of table cells.");
        }
        else if (shape.GetLocalToSlideTransform().LocalSize is { Width.Emu: 0, Height.Emu: 0 })
        {
            context.Report(
                PsaCodes.WrongTargetKind, pointer, "The shape has no size, so its text has no area.", TextTargets.RefOf(owner).ToString(), ["a shape with a size"], "no size", "Set the bounds of the shape first.");
        }
        else
        {
            _ = TextTargets.CheckLock(context, owner, overrideLocks, pointer);
        }
    }
}
