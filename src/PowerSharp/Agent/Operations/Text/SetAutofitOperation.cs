// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable PSR003 // The scales are percent (spec 11 section 12.3).

using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.AgentInterface.Operations.Text;

/// <summary>How a text and its shape are made to fit.</summary>
public enum AutofitModeJson
{
    /// <summary>Text that does not fit stands out of the shape.</summary>
    None,

    /// <summary>The text shrinks to fit the shape.</summary>
    Normal,

    /// <summary>The shape grows or shrinks to fit the text.</summary>
    Shape,
}

/// <summary>Sets the autofit of a text, and computes the scale when a layout engine is present (spec 11 section 12.3, FR-TXT-427).</summary>
public sealed record SetAutofitOperation() : DeckOperation("setAutofit")
{
    /// <summary>Gets the ref of a shape or its text.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the mode.</summary>
    [JsonConverter(typeof(AutofitModeConverter))]
    public required AutofitModeJson Mode { get; init; }

    /// <summary>Gets the scale of the font sizes in percent, 1 to 100, for the mode <c>normal</c>.</summary>
    public double? FontScale { get; init; }

    /// <summary>Gets by how much the line spacing is reduced, in percent, 0 to 100, for the mode <c>normal</c>.</summary>
    public double? LineSpacingReduction { get; init; }

    /// <summary>Gets whether the values are computed from the layout of the text; <see langword="true"/> when left out. Computed values replace the given ones.</summary>
    public bool? Recompute { get; init; }

    /// <summary>Gets whether a shape whose text is locked is changed.</summary>
    public bool OverrideLocks { get; init; }
}

internal sealed class AutofitModeConverter() : JsonStringEnumConverter<AutofitModeJson>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal static class SetAutofitOperations
{
    public static void Validate(SetAutofitOperation operation, ValidationContext context)
    {
        Check(operation.FontScale, 1, "/fontScale");
        Check(operation.LineSpacingReduction, 0, "/lineSpacingReduction");
        TextBodyFormatOperations.ValidateTarget(context, operation.Target, operation.OverrideLocks);

        void Check(double? value, double minimum, string pointer)
        {
            if (value is not { } number)
            {
                return;
            }

            _ = context.CheckRange<double>(number, minimum, 100, pointer);
            if (operation.Mode != AutofitModeJson.Normal)
            {
                context.Report(PsaCodes.SchemaViolation, pointer, pointer[1..] + " goes with the mode normal.", null, ["mode normal"], "another mode", "Leave " + pointer[1..] + " out, or set mode to normal.");
            }
        }
    }

    public static void Apply(SetAutofitOperation operation, ApplyContext context)
    {
        (ModelNode node, TextBody body) = TextBodyFormatOperations.Resolve(context, operation.Target);
        body.Properties.Autofit = operation.Mode switch
        {
            AutofitModeJson.Normal => new Autofit.Normal(Percent(operation.FontScale), Percent(operation.LineSpacingReduction)),
            AutofitModeJson.Shape => new Autofit.Shape(),
            _ => new Autofit.None(),
        };
        ElementRef reference = TextTargets.RefOf(node);
        if (operation.Mode != AutofitModeJson.None && (operation.Recompute ?? true))
        {
            // The service resizes shapes with the mode shape when the deck is saved; only the scales are values of this body alone.
            if (context.Layout.TextFit is not { } service)
            {
                TextOperationErrors.NoTextFit(context, reference.ToString());
            }
            else if (operation.Mode == AutofitModeJson.Normal)
            {
                TextFitMeasurement fit = service.Measure(body.Parent!, CancellationToken.None);
                body.Properties.Autofit = new Autofit.Normal(
                    fit.FontScale == Ratio.One ? null : fit.FontScale,
                    fit.LineSpacingReduction == Ratio.Zero ? null : fit.LineSpacingReduction);
            }
        }

        context.ReportChanged(reference);
    }

    private static Ratio? Percent(double? value)
    {
        return value is { } percent ? Ratio.FromPercent(percent) : null;
    }
}
