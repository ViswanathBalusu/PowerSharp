// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx.CustomParts;

/// <summary>
/// Where the C2PA manifest store of a deck lies in a package (spec 40 FR-ENH-162, SR-ENH-001). C2PA has no method of its own for OOXML that the specification builds on (decision D-014):
/// a change of that decision is a change of these three values. Office does not know the part and keeps it, and a deck opens without it as well (SR-ENH-004).
/// </summary>
internal static class PowerSharpPartTypes
{
    /// <summary>The content type of the manifest store.</summary>
    public const string ProvenanceContentType = "application/vnd.powersharp.c2pa+cbor";

    /// <summary>The type of the relationship of the package that leads to it.</summary>
    public const string ProvenanceRelationship = "http://schemas.powersharp.dev/2026/relationships/provenance";

    /// <summary>Gets the name of the part.</summary>
    public static PartName ProvenancePart { get; } = PartName.Parse("/powersharp/provenance/manifest.c2pa");

    /// <summary>Tells whether the package that a presentation was loaded from has a manifest store that a save keeps.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns><see langword="true"/> when it has one.</returns>
    public static bool HasProvenance(Presentation presentation)
    {
        return presentation.PreservedPartsOrNull is { } parts
            && !presentation.IsPreservedPartRemoved(ProvenancePart)
            && parts.TryGetPart(ProvenancePart, out PreservedPart? part)
            && part is not null;
    }
}
