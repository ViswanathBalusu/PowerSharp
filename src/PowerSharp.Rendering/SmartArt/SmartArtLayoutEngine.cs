// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.Rendering.SmartArt.TextFit;
using PowerSharp.Rendering.SmartArt.Tracing;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;
using Descriptors = PowerSharp.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.SmartArt;

#pragma warning disable PSR003 // Float points, the unit that layout computes in (spec 12 section 3.4).

/// <summary>Lays out one diagram: the phases of spec 18 section 6.8, one after the other. The model does not change.</summary>
internal static class SmartArtLayoutEngine
{
    /// <summary>What the engine made of a diagram.</summary>
    /// <param name="Shapes">The shapes in z-order.</param>
    /// <param name="Fit">The font size of every shape with text.</param>
    internal sealed record Result(IReadOnlyList<OutputShape> Shapes, IReadOnlyList<SmartArtFitReport> Fit)
    {
        /// <summary>Gets the steps, when a trace was asked for.</summary>
        internal IReadOnlyList<SmartArtTraceEntry> Trace { get; init; } = [];

        internal static Result Empty { get; } = new([], []);
    }

    /// <summary>Lays out a diagram.</summary>
    /// <param name="diagram">The diagram.</param>
    /// <param name="width">The width of the frame.</param>
    /// <param name="height">The height of the frame.</param>
    /// <param name="fonts">The fonts, asked for when there is text.</param>
    /// <param name="diagnostics">Receives what is wrong with the definition.</param>
    /// <param name="cancellationToken">Cancels the layout between its phases and in its loops.</param>
    /// <param name="trace">Whether to record what the layout does.</param>
    internal static Result Run(SmartArtDiagram diagram, Length width, Length height, Func<IFontProvider> fonts, DiagnosticsReporter diagnostics, CancellationToken cancellationToken, bool trace = false)
    {
        var location = new DiagnosticLocation();
        if (diagram.Definitions?.Layout is not { } definition)
        {
            diagnostics.Report(Descriptors.LayoutDefinitionCouldNotBeEvaluated, location);
            return Result.Empty;
        }

        // Phase 1: the presentation tree.
        ResourceLimits limits = diagram.Limits;
        PresentationBuild build = PresentationTreeBuilder.Build(diagram.Data, definition, limits, cancellationToken: cancellationToken);
        build.Report(diagnostics, location, string.Empty);
        if (build.Root is null)
        {
            return Result.Empty;
        }

        cancellationToken.ThrowIfCancellationRequested();

        // Phases 2 to 4: the constraints. They are evaluated when the layout needs them.
        var root = LayoutItem.Create(build.Root);
        var solver = new ConstraintSolver(root, limits.SmartArtMaxConstraintEvaluations);
        cancellationToken.ThrowIfCancellationRequested();

        // Phases 5 to 7: sizes, places, text and rules.
        var text = new TextMeasurer(fonts, solver, cancellationToken);
        LayoutTraceRecorder? recorder = trace ? new LayoutTraceRecorder(definition) : null;
        var pass = new LayoutPass(solver, text, limits.SmartArtMaxRelayouts, cancellationToken) { Trace = recorder };
        double frameWidth = LayoutUnits.FromEmu(Math.Max(0, width.Emu));
        double frameHeight = LayoutUnits.FromEmu(Math.Max(0, height.Emu));
        (double x, double y, double boxWidth, double boxHeight) = FrameFitter.Fit(solver, root, frameWidth, frameHeight);
        LayoutBlock block = pass.Arrange(root, new LayoutSlot(boxWidth, boxHeight, boxWidth, boxHeight));
        if (recorder is not null && (Math.Abs(boxWidth - frameWidth) > LayoutPass.Tolerance || Math.Abs(boxHeight - frameHeight) > LayoutPass.Tolerance))
        {
            recorder.FrameFit(root, FormattableString.Invariant($"composed in {boxWidth:0.##} mm x {boxHeight:0.##} mm of a frame of {frameWidth:0.##} mm x {frameHeight:0.##} mm"));
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (pass.Approximated || HasUnknown(root))
        {
            diagnostics.Report(Descriptors.UnknownOrUnsupportedDefinitionFeature, location);
        }

        if (solver.HadCycle)
        {
            diagnostics.Report(Descriptors.ConstraintDependencyCycleWasBroken, location);
        }

        if (pass.IsOutOfRelayouts)
        {
            ReportLimit(diagnostics, location, nameof(ResourceLimits.SmartArtMaxRelayouts), limits.SmartArtMaxRelayouts);
        }

        if (solver.IsExhausted)
        {
            ReportLimit(diagnostics, location, nameof(ResourceLimits.SmartArtMaxConstraintEvaluations), limits.SmartArtMaxConstraintEvaluations);
            diagnostics.Report(Descriptors.LayoutDefinitionCouldNotBeEvaluated, location);
            return Result.Empty;
        }

        // Phase 8: the shapes.
        var result = new Result(OutputShapeBuilder.Build(new PlacedBlock(block, x, y), frameWidth, frameHeight, text), FitReportBuilder.Build(block, text, diagnostics, location));
        return recorder is null ? result : result with { Trace = recorder.Entries(root, solver, limits.SmartArtMaxConstraintEvaluations) };
    }

    private static void ReportLimit(DiagnosticsReporter diagnostics, DiagnosticLocation location, string name, int value)
    {
        diagnostics.Report(
            Descriptors.SmartArtLimitWasExceeded,
            location,
            [new KeyValuePair<string, string>("limit", name), new KeyValuePair<string, string>("value", value.ToString(CultureInfo.InvariantCulture))]);
    }

    // Unknown values of parameters read as their defaults (FR-SMA-184).
    private static bool HasUnknown(LayoutItem root)
    {
        return root.SelfAndDescendants().Any(static item =>
            item.Instance.Algorithm is { } algorithm && (algorithm.Type == AlgorithmType.Unknown || algorithm.Parameters.Any(static parameter => !parameter.IsUnderstood()))
            || (item.Instance.Shape is { } shape && !OutputGeometry.IsKnown(shape)));
    }
}
