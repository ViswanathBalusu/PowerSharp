// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.CodeAnalysis;

namespace PowerSharp.Analyzers;

/// <summary>
/// The diagnostic descriptors of the PowerSharp API analyzers (IR-ARC-003). The IDs use the <c>PSR</c> prefix of the
/// repository analyzers (spec README, diagnostic ID blocks). Every rule is an error by default; the help link points at
/// the checklist of docs/api/review-guide.md.
/// </summary>
internal static class ApiRules
{
    /// <summary>The category of every rule in this assembly.</summary>
    public const string Category = "PowerSharp.Api";

    /// <summary>The name of the attribute that opts a public class into being non-sealed (spec 09 section 3, spec 14 section 3.3).</summary>
    public const string ModelHierarchyAttributeName = "ModelHierarchyAttribute";

    // The repository URL is the placeholder of eng/Packaging.props (PowerSharpRepositoryUrl); replace both together.
    private const string GuideUrl = "https://github.com/REPLACE-WITH-OWNER/PowerSharp/blob/main/docs/api/review-guide.md#3-checklist";

    /// <summary>PSR001: a public class that is not sealed and not marked <c>[ModelHierarchy]</c> (API3).</summary>
    public static readonly DiagnosticDescriptor NonSealedPublicClass = Create(
        "PSR001",
        "Public class must be sealed or marked [ModelHierarchy]",
        "Public class '{0}' is not sealed; seal it or mark it [ModelHierarchy] if it is an intended hierarchy root (API3)",
        "API3: model types are sealed classes. A class that is meant to be derived from, such as an abstract shape base, opts in with [ModelHierarchy]. Exceptions, attributes and static classes are exempt.");

    /// <summary>PSR002: a public property of a collection type with a setter (API4).</summary>
    public static readonly DiagnosticDescriptor SettableCollectionProperty = Create(
        "PSR002",
        "Public collection property must not be settable",
        "Public property '{0}' is a collection with a {1} accessor; expose IReadOnlyList<T> and explicit Add, Insert, Remove and Move methods (API4)",
        "API4: collections expose a read-only view plus explicit mutation methods. A get-only property, or an init-only property of a read-only collection type such as IReadOnlyList<T> on an options record, is accepted.");

    /// <summary>PSR003: a public <c>float</c> or <c>double</c> member named like a length or an angle (API5).</summary>
    public static readonly DiagnosticDescriptor BareUnitValue = Create(
        "PSR003",
        "Use Length or Angle instead of a bare floating-point value",
        "{0} uses '{1}' for a value named like a {2}; use '{3}' so the unit is part of the type (API5)",
        "API5: units are explicit in types. A float or double named Width, Height, Left, Top, Right, Bottom, Length, Radius, Margin and so on is a length; one named Angle or Rotation is an angle. Names that also contain Ratio, Scale, Percent, Factor, Count or Index are dimensionless and accepted.");

    /// <summary>PSR004: a <c>System.Drawing</c> type in the public API (API12).</summary>
    public static readonly DiagnosticDescriptor SystemDrawingInPublicApi = Create(
        "PSR004",
        "System.Drawing type in public API",
        "Public {0} '{1}' exposes System.Drawing type '{2}'; use the PowerSharp.Graphics types (API12)",
        "API12: no public type from System.Drawing. Interop helpers for System.Drawing.Color may live in an optional package.");

    /// <summary>PSR005: a public async method without a <c>CancellationToken</c> parameter (API6).</summary>
    public static readonly DiagnosticDescriptor AsyncWithoutCancellationToken = Create(
        "PSR005",
        "Public async method must accept a CancellationToken",
        "Public async method '{0}' has no CancellationToken parameter; add 'CancellationToken cancellationToken = default' (API6)",
        "API6: long-running operations accept a CancellationToken. Overrides and interface implementations are exempt because their signature is fixed.");

    private static DiagnosticDescriptor Create(string id, string title, string messageFormat, string description)
    {
        return new DiagnosticDescriptor(
            id,
            title,
            messageFormat,
            Category,
            DiagnosticSeverity.Error,
            isEnabledByDefault: true,
            description: description,
            helpLinkUri: GuideUrl);
    }
}
