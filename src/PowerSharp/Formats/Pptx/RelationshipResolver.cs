// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Pptx;

/// <summary>What a relationship of a PPTX-family package leads to once its target is resolved (spec 21 section 6.1, FR-PPTX-020).</summary>
internal enum RelationshipResolution
{
    /// <summary>The target is a part of the package that exists; the relationship is an edge of the part graph.</summary>
    Part = 0,

    /// <summary>The target is a resource outside the package (<c>TargetMode="External"</c>): recorded, never resolved or followed.</summary>
    External,

    /// <summary>The target is a valid part name that no part of the package has; the relationship is dropped (PS2104).</summary>
    Missing,

    /// <summary>The target does not resolve to a part name: malformed, with a scheme or a query, or climbing out of the package; the relationship is dropped (PS2107).</summary>
    Invalid,
}

/// <summary>The outcome of resolving one relationship.</summary>
/// <param name="Kind">What the relationship leads to.</param>
/// <param name="Part">The part of the package that the target denotes when <paramref name="Kind"/> is <see cref="RelationshipResolution.Part"/>; <see langword="null"/> otherwise.</param>
internal readonly record struct ResolvedRelationship(RelationshipResolution Kind, OpcPart? Part)
{
    /// <summary>Gets a value indicating whether the relationship is kept as an edge to a part.</summary>
    public bool IsEdge => Kind == RelationshipResolution.Part;
}

/// <summary>
/// Resolves the targets of relationships against a package and applies the target repairs of spec 21 section 6.10: PS2104 (a missing target),
/// PS2105 (a target spelled with a case that differs from the part it names) and PS2107 (a malformed target or one outside the package)
/// (FR-PPTX-020, FR-PPTX-033).
/// </summary>
/// <remarks>
/// <para>
/// <b>Resolution.</b> An internal target is resolved against the folder of the source part, or against the package root for a package
/// relationship, with <see cref="PartName.TryResolve(string, out PartName)"/>: RFC 3986 clause 5.2 reference resolution with dot-segment
/// removal, the fragment ignored, and every target refused that has a scheme, an authority or a query, that climbs above the package root
/// or that does not make a valid part name. The result is in canonical form (the hexadecimal digits of percent-encoded octets in uppercase,
/// non-ASCII characters percent-encoded), and part names compare ignoring the case of ASCII letters, so a target and a part that differ only
/// in the case of letters, or in the form of their percent-encoding, are one name (ECMA-376-2, FR-PPTX-033). An external target is never
/// looked at.
/// </para>
/// <para>
/// <b>Repairs.</b> A relationship that is not an edge is dropped from the graph; the owner of the element that refers to it repairs the
/// element. Each repair is reported once per source part (FR-PPTX-240), at the relationship part's source and with the simplified path of
/// the relationship in its relationships part. PS2105 is reported when the target is spelled with letters of another case than the part
/// that it names: the package layer already ignores a later item whose name equals an earlier one ignoring case (PS0612), so the
/// spelling that the target uses is how the graph learns that the ignored spelling was the one that was meant. The relationship still
/// leads to the part that the package kept.
/// </para>
/// </remarks>
internal static class RelationshipResolver
{
    // Any part in the root folder: the folder is all that matters when the source of a relationship is the package itself.
    private static readonly PartName s_packageRoot = PartName.Parse("/x");

    /// <summary>
    /// Resolves the target of a relationship to a part of the package, and reports the repair when the relationship is not an edge or when
    /// the target spells the part's name with another case.
    /// </summary>
    /// <param name="package">The package that the relationship belongs to.</param>
    /// <param name="source">The part that holds the relationship, or <see langword="null"/> for a package relationship.</param>
    /// <param name="relationship">The relationship.</param>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="repairs">
    /// The repair log of the load, or <see langword="null"/>: with a log the repairs go through it, once per (code, source part) (FR-PPTX-240); without one they
    /// are reported to <paramref name="diagnostics"/> directly.
    /// </param>
    /// <returns>What the relationship leads to.</returns>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="repairs"/> is <see langword="null"/>.</exception>
    public static ResolvedRelationship Resolve(OpcPackage package, PartName? source, Relationship relationship, DiagnosticsReporter diagnostics, RepairLog? repairs = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(relationship);
        ArgumentNullException.ThrowIfNull(diagnostics);

        if (relationship.TargetMode == TargetMode.External)
        {
            return new ResolvedRelationship(RelationshipResolution.External, null);
        }

        if (!TryResolveTarget(source, relationship.Target, out PartName target))
        {
            Repair(DiagnosticDescriptors.RelationshipTargetInvalid, source, relationship, diagnostics, repairs);
            return new ResolvedRelationship(RelationshipResolution.Invalid, null);
        }

        OpcPart? part = package.GetPart(target);
        if (part is null)
        {
            Repair(DiagnosticDescriptors.RelationshipTargetMissing, source, relationship, diagnostics, repairs);
            return new ResolvedRelationship(RelationshipResolution.Missing, null);
        }

        // The names are equal ignoring case; a different spelling means that the target names the ignored duplicate (FR-PPTX-033).
        if (!string.Equals(target.Value, part.Name.Value, StringComparison.Ordinal))
        {
            Repair(DiagnosticDescriptors.PartNameConflict, source, relationship, diagnostics, repairs, part.Name.Value);
        }

        return new ResolvedRelationship(RelationshipResolution.Part, part);
    }

    /// <summary>
    /// Resolves an internal target without looking at the package or reporting anything (RFC 3986 clause 5.2, spec 21 section 6.1 step 1).
    /// </summary>
    /// <param name="source">The part that holds the relationship, or <see langword="null"/> for a package relationship.</param>
    /// <param name="target">The <c>Target</c> attribute as written.</param>
    /// <param name="resolved">The part name that the target denotes, or <c>default</c>.</param>
    /// <returns><see langword="true"/> when the target resolves to a valid part name inside the package.</returns>
    public static bool TryResolveTarget(PartName? source, string? target, out PartName resolved)
    {
        if (target is null)
        {
            resolved = default;
            return false;
        }

        if (source is { } part)
        {
            return part.TryResolve(target, out resolved);
        }

        // The package is not a part: a target without a path ("" or "#frag") would denote the package itself.
        if (target.Length == 0 || target[0] == '#')
        {
            resolved = default;
            return false;
        }

        return s_packageRoot.TryResolve(target, out resolved);
    }

    // A repair of the catalog: through the log when there is one (keyed by the part that holds the relationship), otherwise to the reporter.
    private static void Repair(
        DiagnosticDescriptor descriptor,
        PartName? source,
        Relationship relationship,
        DiagnosticsReporter diagnostics,
        RepairLog? repairs,
        string? deduplicationKey = null)
    {
        DiagnosticLocation location = Locate(source, relationship);
        if (repairs is not null)
        {
            _ = repairs.Report(descriptor, location.PartName!, location: location);
            return;
        }

        diagnostics.Report(descriptor, location, deduplicationKey: deduplicationKey);
    }

    private static DiagnosticLocation Locate(PartName? source, Relationship relationship)
    {
        string part = source is { } name ? name.Value : PartName.PackageRelationships.Value;
        string id = MessageText.Sanitize(relationship.Id);
        return new DiagnosticLocation(PartName: part, XmlPath: "/Relationships/Relationship[@Id=\"" + id + "\"]");
    }
}
