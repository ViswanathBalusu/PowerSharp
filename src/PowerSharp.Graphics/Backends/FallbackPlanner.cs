// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// Finds the constructs of a display list that a backend cannot draw because it lacks a capability, and names the fallback of
/// spec 03 section 5.2 for each (FR-DLS-073, FR-DLS-070).
/// </summary>
/// <remarks>
/// <para>
/// The analysis is the first half of the shared planner; <see cref="BackendRunner"/> runs it for every page, and the rewriter of
/// T03.08.03 turns the <see cref="FallbackPlan"/> into the list the backend receives. It reads the list and never changes it, is
/// deterministic (the same list and capabilities give the same plan on every platform and run), and allocates nothing but the plan
/// when the backend lacks nothing that the list uses.
/// </para>
/// <para>The constructs and the capability each needs:</para>
/// <list type="table">
/// <listheader><term>Capability</term><description>Construct (the entry covers the scope, or the command)</description></listheader>
/// <item><term><see cref="BackendCapabilities.BlendModes"/></term><description>a <c>PushLayer</c> with a blend mode other than <c>Normal</c></description></item>
/// <item><term><see cref="BackendCapabilities.SoftMasks"/></term><description>a <c>PushLayer</c> with a soft mask</description></item>
/// <item><term><see cref="BackendCapabilities.Effects"/></term><description>a <c>PushLayer</c> with a non-empty effect stack</description></item>
/// <item><term><see cref="BackendCapabilities.Isolation"/></term><description>an isolated <c>PushLayer</c> whose content blends with a non-<c>Normal</c> blend mode, which is the only case in which isolation changes a pixel</description></item>
/// <item><term><see cref="BackendCapabilities.RectGradients"/>, <see cref="BackendCapabilities.ShapeGradients"/></term><description>a fill, stroke or glyph run painted with a rect or shape gradient</description></item>
/// <item><term><see cref="BackendCapabilities.PatternPaint"/></term><description>a fill, stroke or glyph run painted with a pattern paint</description></item>
/// <item><term><see cref="BackendCapabilities.ImageTiling"/></term><description>a fill, stroke or glyph run painted with an image paint whose tile mode is not <c>None</c></description></item>
/// <item><term><see cref="BackendCapabilities.TextAsGlyphs"/></term><description>a <c>DrawGlyphRun</c> or a <c>PushClipGlyphs</c></description></item>
/// <item><term><see cref="BackendCapabilities.Links"/></term><description>a <c>Link</c></description></item>
/// <item><term><see cref="BackendCapabilities.StructureTags"/></term><description>a <c>BeginTag</c> or a <c>BeginArtifact</c></description></item>
/// </list>
/// <para>
/// Sub-lists that the page draws (by <c>DrawList</c>, a pattern paint or a soft mask) are analyzed once each, wherever they are used,
/// and their entries carry the sub-list. A construct that a layer reaches only through an effect, such as the paint of a fill-overlay
/// effect, is part of the effect and is not analyzed on its own. <see cref="BackendCapabilities.SweepGradients"/> and
/// <see cref="BackendCapabilities.CompositeOperators"/> are planned by the stories that define the paint and the layer field
/// (FR-DLS-038, FR-DLS-047, FR-DLS-079); until then the planner does not look for them.
/// </para>
/// </remarks>
public static class FallbackPlanner
{
    // The capabilities that the planner can find a use of today.
    internal const BackendCapabilities Analyzed =
        BackendCapabilities.BlendModes
        | BackendCapabilities.SoftMasks
        | BackendCapabilities.Effects
        | BackendCapabilities.RectGradients
        | BackendCapabilities.ShapeGradients
        | BackendCapabilities.PatternPaint
        | BackendCapabilities.ImageTiling
        | BackendCapabilities.TextAsGlyphs
        | BackendCapabilities.Links
        | BackendCapabilities.StructureTags
        | BackendCapabilities.Isolation;

    /// <summary>Finds what a backend with the given capabilities cannot draw in a display list.</summary>
    /// <param name="list">The page to analyze.</param>
    /// <param name="capabilities">The capabilities of the backend.</param>
    /// <returns>
    /// The plan: empty, with <see cref="FallbackPlan.List"/> being <paramref name="list"/> itself, when the backend supports every
    /// construct the list uses; otherwise the entries for the constructs that need a missing capability.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="list"/> is <see langword="null"/>.</exception>
    public static FallbackPlan Plan(DisplayList list, BackendCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(list);
        BackendCapabilities missing = ~capabilities & Analyzed;
        if (missing == BackendCapabilities.None || list.CommandCount == 0)
        {
            return FallbackPlan.CreateEmpty(list, capabilities);
        }

        return new FallbackScan(list, missing).Run(capabilities);
    }

    /// <summary>Gets the fallback rule of spec 03 section 5.2 for one missing capability.</summary>
    /// <param name="capability">Exactly one capability flag.</param>
    /// <returns>The rule that replaces constructs needing <paramref name="capability"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="capability"/> is not exactly one defined flag.</exception>
    public static FallbackRule RuleFor(BackendCapabilities capability)
    {
        switch (capability)
        {
            case BackendCapabilities.Effects:
            case BackendCapabilities.SoftMasks:
            case BackendCapabilities.Isolation:
            case BackendCapabilities.CompositeOperators:
                return FallbackRule.LayerIsland;
            case BackendCapabilities.BlendModes:
                return FallbackRule.BackdropIsland;
            case BackendCapabilities.RectGradients:
            case BackendCapabilities.ShapeGradients:
            case BackendCapabilities.SweepGradients:
                return FallbackRule.FillIsland;
            case BackendCapabilities.PatternPaint:
            case BackendCapabilities.ImageTiling:
                return FallbackRule.TileExpansion;
            case BackendCapabilities.TextAsGlyphs:
                return FallbackRule.GlyphOutlines;
            case BackendCapabilities.Links:
            case BackendCapabilities.StructureTags:
                return FallbackRule.Ignore;
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(capability),
                    capability,
                    string.Create(CultureInfo.InvariantCulture, $"Exactly one defined capability flag is required, not {capability}."));
        }
    }
}
