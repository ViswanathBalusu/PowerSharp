// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Media;

/// <summary>
/// The diagnostics of media and objects, <c>PS1501</c> to <c>PS1512</c> (spec 15 section 8, FR-MED-301). Their severities and texts are in the
/// code registry, from which the descriptors and the catalog with the remediation text are generated.
/// </summary>
internal static class MediaDiagnostics
{
    /// <summary>Gets the descriptors in the order of their codes.</summary>
    internal static IReadOnlyList<DiagnosticDescriptor> All { get; } =
    [
        DiagnosticDescriptors.MediaPartMissingOrRelationshipBroken, DiagnosticDescriptors.LegacyMediaElementAndP14Media,
        DiagnosticDescriptors.InvalidCaptionTrackPreserved, DiagnosticDescriptors.InvalidOLECompoundFilePreserved,
        DiagnosticDescriptors.OLEPreviewMissing, DiagnosticDescriptors.ActiveXControlPartMissingOrInvalid,
        DiagnosticDescriptors.LegacyDiagramCouldNotBeConverted, DiagnosticDescriptors.ZoomTargetMissing,
        DiagnosticDescriptors.InkMLInvalidOrOverLimits, DiagnosticDescriptors.ThreeDModelInvalidOrPosterStale,
        DiagnosticDescriptors.MediaProbingIncomplete, DiagnosticDescriptors.LinkedMediaOrObjectNotResolved,
    ];
}
