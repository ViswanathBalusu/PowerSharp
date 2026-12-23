// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Operations.Formatting;

/// <summary>
/// <c>setImageEffects</c> (spec 10 section 12.4, FR-FMT-415): replaces or appends the image effects of pictures and of shapes with a
/// picture fill. Artistic effects and corrections of the picture stay as they are.
/// </summary>
public sealed record SetImageEffectsOperation() : DeckOperation("setImageEffects")
{
    /// <summary>Gets the refs of the pictures or shapes with a picture fill.</summary>
    public required IReadOnlyList<string> Targets { get; init; }

    /// <summary>Gets the effects, or <c>"none"</c>; give this or <see cref="Preset"/>.</summary>
    public ImageEffectSpecJson? Effects { get; init; }

    /// <summary>Gets the name of a recolor preset such as <c>grayscale</c> or <c>accent1Dark</c>.</summary>
    public string? Preset { get; init; }

    /// <summary>Gets whether the effects are added after the ones that the picture has; false by default.</summary>
    public bool? Append { get; init; }
}

internal static class SetImageEffectsOperations
{
    private static readonly ConditionalWeakTable<SetImageEffectsOperation, IReadOnlyList<ImageEffect>> s_parsed = [];

    public static void Validate(SetImageEffectsOperation operation, ValidationContext context)
    {
        var reader = new SpecReader(context);
        IReadOnlyList<ImageEffect>? chain = null;
        if (operation.Effects is null && operation.Preset is null)
        {
            context.Report(
                "PSA3805", string.Empty, PsaCodes.Format("PSA3805", "Neither effects nor preset is given."), null, ["effects", "preset"], null, "Give effects, \"none\" or a recolor preset.");
        }
        else if (operation.Effects is not null && operation.Preset is not null)
        {
            reader.Violation("/preset", "Give effects or preset, not both.", ["effects", "preset"], operation.Preset, "Leave one of the two out.");
        }
        else if (operation.Effects is { } spec)
        {
            chain = ImageEffectRequest.Parse(reader, spec.Value, "/effects");
        }
        else if (!RecolorPresets.TryGet(operation.Preset!, out chain))
        {
            reader.Error("PSA1014", "/preset", "The recolor preset is not known.", [.. RecolorPresets.Names], operation.Preset, "Use a preset that expected lists.");
        }

        var targets = new List<(Shape Shape, string Pointer, string Ref)>();
        _ = FormattingOperationErrors.TryTargets(context, operation.Targets, targets);
        foreach ((Shape shape, string pointer, string target) in targets)
        {
            if (FillOf(shape) is null)
            {
                FormattingOperationErrors.UnsupportedKind(context, pointer, target, shape, "image effects", "Image effects go with pictures and with shapes that declare a picture fill.");
            }
            else if (operation.Append == true && chain is not null && FillOf(shape)!.Blip.Effects.Count + chain.Count > ImageEffectRequest.MaxEffects)
            {
                reader.Violation(pointer, "The chain would hold too many effects.", ["at most 100 effects"], target, "Replace the chain instead of appending.");
            }
        }

        if (chain is not null)
        {
            s_parsed.AddOrUpdate(operation, chain);
        }
    }

    public static void Apply(SetImageEffectsOperation operation, ApplyContext context)
    {
        IReadOnlyList<ImageEffect> chain = s_parsed.TryGetValue(operation, out IReadOnlyList<ImageEffect>? parsed)
            ? parsed
            : throw new System.InvalidOperationException("The image effects were not parsed.");
        foreach (string target in operation.Targets)
        {
            Shape shape = context.ResolveTarget<Shape>(target);
            var reference = ElementRef.Of(shape);
            context.ReportChanging(reference);
            PictureFill fill = FillOf(shape)!;
            IReadOnlyList<ImageEffect> effects = operation.Append == true ? [.. fill.Blip.Effects, .. chain] : chain;
            PictureFill changed = fill with { Blip = fill.Blip.WithEffects(effects) };
            if (shape is PictureFrame picture)
            {
                picture.Fill = changed;
            }
            else
            {
                FormattingOperationErrors.FormatOf(shape)!.Fill = changed;
            }

            context.ReportChanged(reference);
        }
    }

    private static PictureFill? FillOf(Shape shape)
    {
        return shape is PictureFrame picture ? picture.Fill : FormattingOperationErrors.FormatOf(shape)?.Fill as PictureFill;
    }
}
