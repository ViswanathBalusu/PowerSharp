// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Animation;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Transitions;

namespace PowerSharp.Formats.Ppt.Writer.Losses;

/// <summary>What happens to transitions and animations that the binary records cannot hold (FR-PPT-361).</summary>
/// <remarks>
/// <para>PS2247 <c>transition.kind</c>: a transition that came after PowerPoint 2003 becomes the nearest one of <see cref="TransitionDowngradeTable"/>. <c>transition.duration</c>: the format has
/// three speeds and no duration.</para>
/// <para>PS2248 <c>animation.</c> with the name of the element or attribute of PresentationML that the records do not have; the timing writer itself finds them. With
/// <see cref="PptSaveOptions.WriteRoundTripRecords"/> the page has the markup of its timing too, and newer versions lose nothing.</para>
/// </remarks>
internal sealed class TimingLossRules : IPptLossRule
{
    /// <inheritdoc/>
    public void Plan(object element, PptLossRecorder recorder)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(recorder);
        if (element is not SlideBase page)
        {
            return;
        }

        if (PageAnimationWriter.TransitionOf(page) is { } transition)
        {
            PlanTransition(transition, recorder);
        }

        if (!recorder.Options.WriteRoundTripRecords && PageAnimationMapper.TimingOf(page) is { } timing)
        {
            PlanTiming(page, timing, recorder);
        }
    }

    private static void PlanTransition(SlideTransition transition, PptLossRecorder recorder)
    {
        LegacyTransition effect = TransitionDowngradeTable.Find(transition.Kind, transition.Options);
        if (!effect.IsExact)
        {
            recorder.Report("PS2247", ConversionLossKind.Approximated, LossSeverity.Minor, "transition.kind", $"{transition.Kind} written as the nearest effect: {effect.Evidence}");
        }

        if (transition.Duration is { } duration && transition.Kind != TransitionKind.None && duration != EffectiveTransition.DurationOf(TransitionWriter.GetSpeed(transition)))
        {
            recorder.Report("PS2247", ConversionLossKind.Approximated, LossSeverity.Minor, "transition.duration", "written as the nearest of three speeds");
        }
    }

    private static void PlanTiming(SlideBase page, SlideTiming timing, PptLossRecorder recorder)
    {
        if (timing.IsReadOnly)
        {
            recorder.Report("PS2248", ConversionLossKind.Dropped, LossSeverity.Major, "animation.timing", "omitted, because the timing is beyond the limits of the model");
            return;
        }

        var losses = new Losses(page);
        using var content = new MemoryStream();
        _ = ExtTimeNodeWriter.Write(new RecordWriter(content, new DiagnosticsReporter(DiagnosticsSinks.Null)), timing, losses);
        foreach ((string part, int count) in losses.Parts)
        {
            recorder.Report("PS2248", ConversionLossKind.Approximated, LossSeverity.Minor, "animation." + part, "written without it", count);
        }
    }

    private sealed class Losses(SlideBase page) : ITimingTargets
    {
        internal SortedDictionary<string, int> Parts { get; } = new(StringComparer.Ordinal);

        public Shape? FindShape(uint id, out uint fileId)
        {
            fileId = id;
            return page.Shapes.FindById(id);
        }

        public uint AddSound(string? name, BlobId? sound)
        {
            return sound is null ? 0u : 1;
        }

        public Rgb24 Resolve(ColorSpec color)
        {
            return Quantization.ToRgb24(page.GetEffectiveTheme().Resolve(color));
        }

        public void Lose(string part)
        {
            Parts[part] = Parts.GetValueOrDefault(part) + 1;
        }
    }
}
