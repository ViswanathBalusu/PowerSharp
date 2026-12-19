// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Shapes;

/// <summary>
/// The diagnostic codes of the shape model, the shape-tree reader and the geometry evaluator (spec 09 section 8, FR-SHP-304, T09.17.02): the
/// descriptors that the code registry generates, gathered under the names of the chapter, in the order of their numbers.
/// </summary>
/// <remarks>
/// <para>
/// The registry (<c>eng/diagnostics/registry.json</c>) is the source of truth for every code, severity, message and remediation text, and the
/// catalog <c>docs/reference/codes.md</c> (with its anchors <c>#ps0901</c> to <c>#ps0911</c>, which <see cref="DiagnosticDescriptor.HelpAnchor"/> names) is generated
/// from it, so nothing here repeats one.
/// </para>
/// <para>
/// The limits that PS0907 and PS0911 report are in <see cref="PowerSharp.Primitives.Limits.ResourceLimits"/>: <c>MaxShapesPerSlide</c> (the <c>MaxShapesPerTree</c> of spec 09
/// section 8, which fails the load with PS0511 and no PS09xx code), <c>MaxGroupDepth</c> (PS0911), and <c>MaxGeometryGuides</c>, <c>MaxGeometryPathCommands</c>,
/// <c>MaxGeometryPaths</c>, <c>MaxGeometryConnectionSites</c> and <c>MaxGeometryHandles</c> (PS0907).
/// </para>
/// </remarks>
internal static class ShapeDiagnostics
{
    private static readonly DiagnosticDescriptor[] s_descriptors =
    [
        DiagnosticDescriptors.UnknownShapeTreeElementPreserved,
        DiagnosticDescriptors.DuplicateShapeIDRepaired,
        DiagnosticDescriptors.MissingOrPartialTransform,
        DiagnosticDescriptors.ZeroChildExtentInGroupTransform,
        DiagnosticDescriptors.AlternateContentBranchOrFallbackKeptStale,
        DiagnosticDescriptors.UnknownPresetGeometryOrTextWarp,
        DiagnosticDescriptors.InvalidGeometry,
        DiagnosticDescriptors.ConnectorEndReferencesMissingShape,
        DiagnosticDescriptors.CoordinateOutsideItsSimpleTypeRange,
        DiagnosticDescriptors.NonFiniteGeometryResult,
        DiagnosticDescriptors.GroupNestingDeeperThanMaxGroupDepth,
    ];

    /// <summary>Gets PS0901: an unknown shape-tree element is kept as an <c>UnknownShape</c> (FR-SHP-007).</summary>
    internal static DiagnosticDescriptor UnknownShapeTreeElementPreserved => DiagnosticDescriptors.UnknownShapeTreeElementPreserved;

    /// <summary>Gets PS0902: a duplicate shape ID was repaired (FR-SHP-270).</summary>
    internal static DiagnosticDescriptor DuplicateShapeIdRepaired => DiagnosticDescriptors.DuplicateShapeIDRepaired;

    /// <summary>Gets PS0903: a transform is missing or partial (SR-SHP-042, SR-SHP-043).</summary>
    internal static DiagnosticDescriptor MissingOrPartialTransform => DiagnosticDescriptors.MissingOrPartialTransform;

    /// <summary>Gets PS0904: a group transform has a zero child extent and scale 1 is used (FR-SHP-055).</summary>
    internal static DiagnosticDescriptor ZeroChildExtentInGroupTransform => DiagnosticDescriptors.ZeroChildExtentInGroupTransform;

    /// <summary>Gets PS0905: an <c>mc:AlternateContent</c> branch or fallback was kept stale after an edit (SR-SHP-071, SR-SHP-073).</summary>
    internal static DiagnosticDescriptor AlternateContentKeptStale => DiagnosticDescriptors.AlternateContentBranchOrFallbackKeptStale;

    /// <summary>Gets PS0906: a preset geometry or text-warp token is unknown (FR-SHP-087).</summary>
    internal static DiagnosticDescriptor UnknownPresetGeometryOrTextWarp => DiagnosticDescriptors.UnknownPresetGeometryOrTextWarp;

    /// <summary>Gets PS0907: geometry is invalid or over a geometry limit (FR-SHP-101, FR-SHP-120, FR-SHP-303).</summary>
    internal static DiagnosticDescriptor InvalidGeometry => DiagnosticDescriptors.InvalidGeometry;

    /// <summary>Gets PS0908: a connector end references a missing shape or connection site (FR-SHP-182).</summary>
    internal static DiagnosticDescriptor ConnectorEndReferencesMissingShape => DiagnosticDescriptors.ConnectorEndReferencesMissingShape;

    /// <summary>Gets PS0909: a coordinate outside its simple-type range was clamped (SR-SHP-046).</summary>
    internal static DiagnosticDescriptor CoordinateOutsideRange => DiagnosticDescriptors.CoordinateOutsideItsSimpleTypeRange;

    /// <summary>Gets PS0910: a path with a non-finite coordinate was dropped (FR-SHP-139).</summary>
    internal static DiagnosticDescriptor NonFiniteGeometryResult => DiagnosticDescriptors.NonFiniteGeometryResult;

    /// <summary>Gets PS0911: groups nest deeper than <c>MaxGroupDepth</c> (FR-SHP-302, RR-SHP-016).</summary>
    internal static DiagnosticDescriptor GroupNestingDeeperThanMaxGroupDepth => DiagnosticDescriptors.GroupNestingDeeperThanMaxGroupDepth;

    /// <summary>Gets the descriptors of the eleven codes of the shape chapter in the order of their numbers.</summary>
    internal static IReadOnlyList<DiagnosticDescriptor> Descriptors => s_descriptors;
}
