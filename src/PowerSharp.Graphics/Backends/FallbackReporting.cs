// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.Metrics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// How the shared fallback planner reports the fallbacks it applies: info diagnostic <c>PS0302</c> and the counter
/// <see cref="FallbacksInstrumentName"/> (spec 03 section 5, FR-DLS-077, T03.08.06).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is reported.</b> <see cref="FallbackRewriter"/> reports every fallback of spec 03 section 5.2 that it applies to a page: a
/// raster island for a layer, a fill or a stroke, a sub-list or an image, an expansion of a pattern or tiled image paint, the outlines of
/// a glyph run or glyph clip, and a link, structure tag or artifact that it leaves out. A construct that a bigger island covers is not
/// applied on its own and is not reported, except for links, tags and artifacts inside the island, which the rewriter still leaves out.
/// When one island stands in for several missing capabilities (a layer with a blend mode and an effect stack), each capability is
/// reported on its own, in the order of the <see cref="BackendCapabilities"/> values.
/// </para>
/// <para>
/// <b>Diagnostic.</b> Each fallback is one <c>PS0302</c> (<c>RasterFallbackApplied</c>, severity info) to
/// <see cref="PlannerOptions.Diagnostics"/>, located at the zero-based page index (<see cref="DiagnosticLocation.PageIndex"/>) with the
/// arguments <c>capability</c> (the name of the <see cref="BackendCapabilities"/> flag), <c>rule</c> (the name of the
/// <see cref="FallbackRule"/>), <c>page</c>, <c>command</c> (the index of the command, or of the opening command of a scope, in the
/// command stream that holds it), <c>subList</c> (the index of the sub-list that holds the command; left out for the page itself),
/// <c>pixelWidth</c> and <c>pixelHeight</c> (the size of the raster island; 0 for a fallback that is not an island or an island that has
/// nothing visible to rasterize) and <c>backend</c> (<see cref="PlannerOptions.BackendName"/>). Reports are not merged: every fallback has
/// a de-duplication key of its own.
/// </para>
/// <para>
/// <b>Metric.</b> The counter <see cref="FallbacksInstrumentName"/> (unit <c>{fallback}</c>) on the shared meter
/// <see cref="PowerSharpTelemetry.Meter"/> is incremented once for every reported fallback, with the tags
/// <see cref="CapabilityTagName"/> (the name of the <see cref="BackendCapabilities"/> flag, for example <c>Effects</c>) and
/// <see cref="BackendTagName"/> (<see cref="PlannerOptions.BackendName"/>). It counts whether or not a diagnostics reporter is set, and
/// costs nothing when no listener observes it.
/// </para>
/// </remarks>
public static class FallbackReporting
{
    /// <summary>The name of the counter of applied fallbacks on <see cref="PowerSharpTelemetry.Meter"/>: <c>powersharp.render.fallbacks</c>.</summary>
    public const string FallbacksInstrumentName = "powersharp.render.fallbacks";

    /// <summary>The key of the tag that holds the name of the missing capability: <c>powersharp.render.fallback.capability</c>.</summary>
    public const string CapabilityTagName = "powersharp.render.fallback.capability";

    /// <summary>The key of the tag that holds the name of the backend: <c>powersharp.render.fallback.backend</c>.</summary>
    public const string BackendTagName = "powersharp.render.fallback.backend";

    // The backend name of options that name none.
    internal const string UnknownBackend = "unknown";

    private static readonly Counter<long> s_fallbacks = PowerSharpTelemetry.Meter.CreateCounter<long>(
        FallbacksInstrumentName,
        unit: "{fallback}",
        description: "Fallbacks that the shared planner applied because a backend lacked a capability, tagged with the capability and the backend.");

    /// <summary>Reports the fallbacks that the rewriter applied to one construct.</summary>
    /// <param name="options">The options of the planner: the reporter and the name of the backend.</param>
    /// <param name="pageIndex">The zero-based index of the page.</param>
    /// <param name="subList">The sub-list that holds the command, or <see langword="null"/> for the page itself.</param>
    /// <param name="commandIndex">The index of the command, or of the opening command of a scope, in its command stream.</param>
    /// <param name="capabilities">The missing capabilities that the construct stood in for; one fallback is reported for each defined flag.</param>
    /// <param name="pixelSize">The size of the raster island, or the zero size when there is none.</param>
    /// <exception cref="DiagnosticAbortedException">The <c>PS0302</c> diagnostic aborted the operation.</exception>
    /// <param name="backdrop">
    /// Whether the island rendered the backdrop under it. <see cref="BackendCapabilities.CompositeOperators"/> is then reported with rule
    /// <see cref="FallbackRule.BackdropIsland"/> instead of <see cref="FallbackRule.LayerIsland"/> (FR-DLS-079).
    /// </param>
    internal static void Report(PlannerOptions options, int pageIndex, SubListId? subList, int commandIndex, BackendCapabilities capabilities, Size2I pixelSize, bool backdrop = false)
    {
        for (int bit = 0; bit < 31; bit++)
        {
            var flag = (BackendCapabilities)(1 << bit);
            if ((capabilities & flag) != 0 && NameOf(flag) is { } name)
            {
                FallbackRule rule = flag == BackendCapabilities.CompositeOperators && backdrop
                    ? FallbackRule.BackdropIsland
                    : FallbackPlanner.RuleFor(flag);
                ReportOne(options, pageIndex, subList, commandIndex, name, rule, pixelSize);
            }
        }
    }

    private static void ReportOne(PlannerOptions options, int pageIndex, SubListId? subList, int commandIndex, string name, FallbackRule rule, Size2I pixelSize)
    {
        string backend = options.BackendName ?? UnknownBackend;
        if (s_fallbacks.Enabled)
        {
            s_fallbacks.Add(
                1,
                new KeyValuePair<string, object?>(CapabilityTagName, name),
                new KeyValuePair<string, object?>(BackendTagName, backend));
        }

        DiagnosticsReporter? reporter = options.Diagnostics;
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = Graphics.Diagnostics.DiagnosticDescriptors.RasterFallbackApplied;
        if (reporter.IsEnabled(descriptor))
        {
            string page = MessageText.Invariant(pageIndex);
            string command = MessageText.Invariant(commandIndex);
            string scope = subList is { } sub ? MessageText.Invariant(sub.Index) : "-";
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("capability", name),
                new KeyValuePair<string, string>("rule", rule.ToString()),
                new KeyValuePair<string, string>("page", page),
                new KeyValuePair<string, string>("command", command),
                new KeyValuePair<string, string>("subList", scope),
                new KeyValuePair<string, string>("pixelWidth", MessageText.Invariant(pixelSize.Width)),
                new KeyValuePair<string, string>("pixelHeight", MessageText.Invariant(pixelSize.Height)),
                new KeyValuePair<string, string>("backend", backend),
            ];
            reporter.Report(descriptor, new DiagnosticLocation(PageIndex: pageIndex), arguments, string.Concat(page, "|", scope, "|", command, "|", name));
        }

        reporter.ThrowIfAborted();
    }

    // The stable name of a defined capability flag, or null for anything else.
    private static string? NameOf(BackendCapabilities flag)
    {
        return flag switch
        {
            BackendCapabilities.BlendModes => nameof(BackendCapabilities.BlendModes),
            BackendCapabilities.SoftMasks => nameof(BackendCapabilities.SoftMasks),
            BackendCapabilities.Effects => nameof(BackendCapabilities.Effects),
            BackendCapabilities.RectGradients => nameof(BackendCapabilities.RectGradients),
            BackendCapabilities.ShapeGradients => nameof(BackendCapabilities.ShapeGradients),
            BackendCapabilities.PatternPaint => nameof(BackendCapabilities.PatternPaint),
            BackendCapabilities.ImageTiling => nameof(BackendCapabilities.ImageTiling),
            BackendCapabilities.TextAsGlyphs => nameof(BackendCapabilities.TextAsGlyphs),
            BackendCapabilities.Links => nameof(BackendCapabilities.Links),
            BackendCapabilities.StructureTags => nameof(BackendCapabilities.StructureTags),
            BackendCapabilities.Isolation => nameof(BackendCapabilities.Isolation),
            BackendCapabilities.SweepGradients => nameof(BackendCapabilities.SweepGradients),
            BackendCapabilities.CompositeOperators => nameof(BackendCapabilities.CompositeOperators),
            _ => null,
        };
    }
}
