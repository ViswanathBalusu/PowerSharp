// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Which parts a signature must cover to cover the document (FR-SEC-120, T32.05.06).
/// </summary>
/// <remarks>
/// <para>
/// Open question: the parts that the Office signing profile excludes. No specification consulted lists them for OPC packages (the exclusion list of
/// [MS-OFFCRYPTO] 2.5.2.4 is for binary documents), and no PowerPoint-signed package has been available to observe it. So the recorded profile
/// excludes nothing but the signature structure itself: every part and every relationship must be covered. That never calls a document covered
/// that is not; a PowerPoint signature that leaves parts out reads as not covering the document until the profile is recorded from a signed file.
/// </para>
/// <para>
/// A relationships part is covered when it has a verified reference and its Relationships Transform selects every relationship of the part; a
/// relationship that leads to the signature structure need not be selected.
/// </para>
/// </remarks>
internal static class OfficeSigningProfile
{
    /// <summary>Decides whether the verified references of a manifest cover the document.</summary>
    /// <param name="package">The signed package.</param>
    /// <param name="structure">The parts of the signature structure.</param>
    /// <param name="manifest">The verification of the manifest.</param>
    /// <returns><see langword="true"/> when every other part and relationship is covered.</returns>
    internal static bool CoversDocument(OpcPackage package, HashSet<PartName> structure, ManifestVerification manifest)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(structure);
        ArgumentNullException.ThrowIfNull(manifest);
        var verified = new Dictionary<string, RelationshipSelection?>(StringComparer.OrdinalIgnoreCase);
        foreach (ManifestReferenceResult reference in manifest.References)
        {
            if (reference is { IsValid: true, Reference: { } resolved })
            {
                verified[resolved.Part.Value] = reference.Selection;
            }
        }

        if (!RelationshipsCovered("/_rels/.rels", package.Relationships, structure, verified))
        {
            return false;
        }

        foreach (OpcPart part in package.Parts)
        {
            if (structure.Contains(part.Name))
            {
                continue;
            }

            string name = part.Name.Value;
            int slash = name.LastIndexOf('/');
            string relationships = string.Concat(name.AsSpan(0, slash), "/_rels/", name.AsSpan(slash + 1), ".rels");
            if (!verified.ContainsKey(name) || !RelationshipsCovered(relationships, part.Relationships, structure, verified))
            {
                return false;
            }
        }

        return true;
    }

    private static bool RelationshipsCovered(
        string relationshipsPart,
        RelationshipCollection relationships,
        HashSet<PartName> structure,
        Dictionary<string, RelationshipSelection?> verified)
    {
        bool referenced = verified.TryGetValue(relationshipsPart, out RelationshipSelection? selection);
        foreach (Relationship relationship in relationships)
        {
            if (relationship.TargetMode == TargetMode.Internal && relationship.ResolvedTarget is { } target && structure.Contains(target))
            {
                continue;
            }

            if (!referenced || selection is null || !selection.Selects(relationship.Id, relationship.Type))
            {
                return false;
            }
        }

        return true;
    }
}
