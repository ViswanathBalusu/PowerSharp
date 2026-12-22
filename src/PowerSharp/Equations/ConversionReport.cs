// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Conversion;

namespace PowerSharp.Equations;

/// <summary>
/// What a conversion of math content could not carry over (chapter 19 section 6.4, FR-MTH-124): one <see cref="ConversionLoss"/> with
/// the code PS1909 for each kind of loss, targeting the math item when the content is in a presentation.
/// </summary>
public sealed class MathConversionReport
{
    private const string Code = "PS1909";

    private MathConversionReport(IReadOnlyList<ConversionLoss> losses)
    {
        Losses = losses;
    }

    /// <summary>Gets the losses, in the order in which they were first met; empty when the conversion is exact.</summary>
    public IReadOnlyList<ConversionLoss> Losses { get; }

    /// <summary>Gets a value indicating whether nothing was lost.</summary>
    public bool IsLossless => Losses.Count == 0;

    internal static MathConversionReport Create(MathContent content, IReadOnlyList<(string Feature, string Action, int Count)> items)
    {
        if (items.Count == 0)
        {
            return new MathConversionReport([]);
        }

        ElementRef? target = null;
        if (content.Item is { } item && ElementRef.TryOf(item, out ElementRef? reference))
        {
            target = reference;
        }

        var losses = new ConversionLoss[items.Count];
        for (int i = 0; i < losses.Length; i++)
        {
            (string feature, string action, int count) = items[i];
            bool dropped = action.Contains("dropped", StringComparison.Ordinal) || action.Contains("left out", StringComparison.Ordinal);
            bool isContent = feature is "preserved content" or "nesting";
            losses[i] = new ConversionLoss(
                Code,
                dropped ? ConversionLossKind.Dropped : ConversionLossKind.Approximated,
                isContent ? LossSeverity.Major : LossSeverity.Minor,
                feature,
                target,
                count,
                action);
        }

        return new MathConversionReport(Array.AsReadOnly(losses));
    }
}
