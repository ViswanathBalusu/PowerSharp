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
/// The recorded profile excludes the signature structure and the core properties, which is the proposed default of open question 1 of spec 32.
/// It is unverified: no PowerPoint-signed package has been available, and no specification consulted lists the exclusions for packages (the list
/// of [MS-OFFCRYPTO] 2.5.2.4 is for binary documents). Excluded parts are still listed as uncovered.
/// </para>
/// <para>
/// A relationships part is covered when it has a verified reference and its Relationships Transform selects every relationship of the part; a
/// relationship that leads to the signature structure or to an excluded part need not be selected.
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

        HashSet<PartName> excluded = ExcludedParts(package, structure);
        if (!RelationshipsCovered("/_rels/.rels", package.Relationships, excluded, verified))
        {
            return false;
        }

        foreach (OpcPart part in package.Parts)
        {
            if (excluded.Contains(part.Name))
            {
                continue;
            }

            string name = part.Name.Value;
            int slash = name.LastIndexOf('/');
            string relationships = string.Concat(name.AsSpan(0, slash), "/_rels/", name.AsSpan(slash + 1), ".rels");
            if (!verified.ContainsKey(name) || !RelationshipsCovered(relationships, part.Relationships, excluded, verified))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets the parts that need not be covered: the signature structure and the core properties.</summary>
    /// <param name="package">The package.</param>
    /// <param name="structure">The parts of the signature structure.</param>
    /// <returns>The parts.</returns>
    internal static HashSet<PartName> ExcludedParts(OpcPackage package, HashSet<PartName> structure)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(structure);
        var excluded = new HashSet<PartName>(structure);
        foreach (Relationship relationship in package.Relationships)
        {
            if (relationship.Type.EndsWith("/metadata/core-properties", StringComparison.Ordinal) && relationship.ResolvedTarget is { } core)
            {
                excluded.Add(core);
            }
        }

        return excluded;
    }

    /// <summary>Tells whether a relationship must be covered: every one but those that lead to an excluded part.</summary>
    /// <param name="relationship">The relationship.</param>
    /// <param name="excluded">The parts of <see cref="ExcludedParts"/>.</param>
    /// <returns><see langword="true"/> when a signature of the document selects it.</returns>
    internal static bool MustCover(Relationship relationship, HashSet<PartName> excluded)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentNullException.ThrowIfNull(excluded);
        return relationship.TargetMode != TargetMode.Internal || relationship.ResolvedTarget is not { } target || !excluded.Contains(target);
    }

    private static bool RelationshipsCovered(
        string relationshipsPart,
        RelationshipCollection relationships,
        HashSet<PartName> excluded,
        Dictionary<string, RelationshipSelection?> verified)
    {
        bool referenced = verified.TryGetValue(relationshipsPart, out RelationshipSelection? selection);
        foreach (Relationship relationship in relationships)
        {
            if (!MustCover(relationship, excluded))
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
