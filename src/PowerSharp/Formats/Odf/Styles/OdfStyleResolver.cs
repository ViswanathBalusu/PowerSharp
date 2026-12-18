// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Styles;

/// <summary>Where a resolved property value was found in the inheritance order of ODF (FR-ODP-051).</summary>
internal enum OdfResolutionLevel
{
    /// <summary>The style that was asked about defines the property itself.</summary>
    Direct = 0,

    /// <summary>A parent of the style, however far up the chain, defines the property.</summary>
    Inherited,

    /// <summary>The <c>style:default-style</c> of the family defines the property.</summary>
    Default,
}

/// <summary>The value one property resolved to, and where it came from (FR-ODP-052).</summary>
/// <param name="Value">The attribute value as the document wrote it; its interpretation (length, color, percentage of the parent's value) is the caller's.</param>
/// <param name="Style">The style whose property element defined the value.</param>
/// <param name="Level">Whether the style itself, one of its parents or the default style of the family defined it.</param>
internal readonly record struct OdfResolvedValue(string Value, OdfStyle Style, OdfResolutionLevel Level);

/// <summary>
/// The styles that a style inherits from, in the order ODF looks at them (FR-ODP-051): the style itself, its parent, the parent's parent, and so on to
/// the root, each style once, then the default style of the family.
/// </summary>
internal sealed class OdfStyleChain
{
    internal OdfStyleChain(IReadOnlyList<OdfStyle> styles, OdfStyle? defaultStyle, bool parentMissing, bool cycle)
    {
        Styles = styles;
        DefaultStyle = defaultStyle;
        ParentMissing = parentMissing;
        HasCycle = cycle;
    }

    /// <summary>Gets the style, then its parents up to the root; never empty, and no style twice.</summary>
    public IReadOnlyList<OdfStyle> Styles { get; }

    /// <summary>Gets the style that asked: <see cref="Styles"/> at 0.</summary>
    public OdfStyle Style => Styles[0];

    /// <summary>
    /// Gets the default style of the family, or <see langword="null"/> when the document has none for it and when the chain is the chain of a default
    /// style itself.
    /// </summary>
    public OdfStyle? DefaultStyle { get; }

    /// <summary>Gets a value that tells whether the walk stopped at a <c>style:parent-style-name</c> that names no style (PS2306 was reported).</summary>
    public bool ParentMissing { get; }

    /// <summary>Gets a value that tells whether the walk stopped at a parent that is already in the chain (PS2307 was reported).</summary>
    public bool HasCycle { get; }
}

/// <summary>
/// Resolves the properties of ODF styles along the parent chains to the default styles (spec 23 section 6.2, FR-ODP-051, FR-ODP-052): the style
/// is looked at first, then the style named by its <c>style:parent-style-name</c>, and so on to the root, then the <c>style:default-style</c> of the
/// family. Each property resolves on its own: a style that has a property element but not the property takes the value of the parent, so a child
/// that sets only the font size inherits the font name of its parent (FR-ODP-052).
/// </summary>
/// <remarks>
/// <para>
/// <b>The chain.</b> The parent of a style is a common style of the same family (ODF 1.4 section 16.2, <c>style:parent-style-name</c>), so the walk
/// goes through <see cref="OdfStyleIndex.TryFindCommon(string, string?, out OdfStyle)"/> whatever the file of the style it started from. A parent that
/// no common style of the family has ends the chain there and is reported with PS2306, and the properties the chain does not define resolve against
/// the default style. A parent that is already in the chain closes a cycle: the walk stops there, each style of the cycle counts once (a style
/// that names itself as parent has the chain of one style), PS2307 is reported once per cycle (however many styles lead into it), and the
/// default style supplies the rest. A cycle therefore loses no property of its members, and no member is read twice. The chain of a style is
/// computed once and kept.
/// </para>
/// <para>
/// <b>Bound.</b> The walk never follows more than <see cref="OdpLimits.MaxStyleChainDepth"/> styles (64 by default, FR-ODP-450): a chain that is
/// longer, which no producer writes, stops the operation with <see cref="ResourceLimitExceededException"/> (PS0511)
/// before the walk goes on, so that a hostile file cannot make the resolution run long or recurse deep. The walk is a loop, not a recursion.
/// </para>
/// <para>
/// <b>What it does not do.</b> A value that nothing defines is not found: the ODF default of the property (spec 23 section 6.2 step 2) is the
/// caller's, as is the order of the families of a shape (the presentation chain before the graphic chain, FR-ODP-053), which the caller composes from
/// <see cref="TryResolveInChain(OdfStyle, OdfPropertyGroup, OdfNamespace, string, out OdfResolvedValue)"/> (the style and its parents only) and
/// <see cref="TryResolveDefault(string, OdfPropertyGroup, OdfNamespace, string, out OdfResolvedValue)"/> (the default style only). A value that is
/// relative to the parent's (<c>fo:font-size="80%"</c>) is returned as written; <see cref="OdfStyleChain.Styles"/> lets the caller look further up.
/// </para>
/// <para>
/// <b>Cache.</b> The value of a property of a style, found or not, is cached per style and property, and the resolver reads the index as it is: call
/// <see cref="Clear"/> after styles are added to the index, which the load does between the two files. The resolver is not thread safe.
/// </para>
/// </remarks>
internal sealed class OdfStyleResolver
{
    private readonly OdfStyleIndex _index;
    private readonly OperationScope _scope;
    private readonly OdpLimits _limits;
    private readonly Dictionary<OdfStyle, OdfStyleChain> _chains = [];
    private readonly Dictionary<PropertyKey, OdfResolvedValue?> _values = [];

    /// <summary>Initializes a resolver over an index.</summary>
    /// <param name="index">The index, read before content is mapped.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <param name="limits">The ODP limits, or <see langword="null"/> for those of the operation (<see cref="OdpLimits.From(PowerSharp.Primitives.Limits.ResourceLimits)"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="index"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="limits"/> is not valid.</exception>
    public OdfStyleResolver(OdfStyleIndex index, OperationScope scope, OdpLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(index);
        ArgumentNullException.ThrowIfNull(scope);
        _index = index;
        _scope = scope;
        _limits = limits ?? OdpLimits.From(scope.Limits);
        _limits.Validate();
    }

    /// <summary>Forgets the chains and values found so far, for use after the index has been given more styles.</summary>
    public void Clear()
    {
        _chains.Clear();
        _values.Clear();
    }

    /// <summary>
    /// Finds the style an element names (the automatic style of the element's file, else the common style) and reports PS2306 when a name is given
    /// and no style of the family has it.
    /// </summary>
    /// <param name="family">The family of the reference.</param>
    /// <param name="name">The style name the element carries, or <see langword="null"/> when it carries none (nothing is reported then).</param>
    /// <param name="scope">The file that contains the element.</param>
    /// <param name="location">Where the element is, for the report, or <see langword="null"/>.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style exists.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFindReferenced(OdfStyleFamily family, string? name, OdfStyleSource scope, DiagnosticLocation? location, out OdfStyle style)
    {
        return TryFindReferenced(OdfStyleFamilies.NameOf(family) ?? string.Empty, name, scope, location, out style);
    }

    /// <summary>Finds the style an element names, for a family that <see cref="OdfStyleFamily"/> does not list; see the overload for the family enumeration.</summary>
    /// <param name="familyName">The <c>style:family</c> value of the reference.</param>
    /// <param name="name">The style name the element carries, or <see langword="null"/> when it carries none.</param>
    /// <param name="scope">The file that contains the element.</param>
    /// <param name="location">Where the element is, for the report, or <see langword="null"/>.</param>
    /// <param name="style">The style, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style exists.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="scope"/> is not a member of <see cref="OdfStyleSource"/>.</exception>
    public bool TryFindReferenced(string familyName, string? name, OdfStyleSource scope, DiagnosticLocation? location, out OdfStyle style)
    {
        if (_index.TryFind(familyName, name, scope, out style))
        {
            return true;
        }

        if (!string.IsNullOrEmpty(name))
        {
            string key = "missing-style:" + scope.ToString() + ":" + familyName + ":" + name;
            _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, location, deduplicationKey: key);
        }

        return false;
    }

    /// <summary>Gets the chain of a style: the style, its parents and the default style of its family (FR-ODP-051).</summary>
    /// <param name="style">The style, from the index.</param>
    /// <returns>The chain; the same instance for the same style until <see cref="Clear"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public OdfStyleChain GetChain(OdfStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (_chains.TryGetValue(style, out OdfStyleChain? cached))
        {
            return cached;
        }

        OdfStyleChain chain = BuildChain(style);
        _chains.Add(style, chain);
        return chain;
    }

    /// <summary>Resolves one property of a style: the style itself, then its parents, then the default style of the family (FR-ODP-051, FR-ODP-052).</summary>
    /// <param name="style">The style.</param>
    /// <param name="group">The property element the property is written in, for example <see cref="OdfPropertyGroup.Text"/> for <c>fo:font-size</c>.</param>
    /// <param name="ns">The namespace of the property attribute.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style, a parent or the default style defines the property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public bool TryResolve(OdfStyle style, OdfPropertyGroup group, OdfNamespace ns, string localName, out OdfResolvedValue value)
    {
        return TryResolve(style, group, OdfNamespaces.UriOf(ns), localName, includeDefault: true, out value);
    }

    /// <summary>Resolves one property of a style for a property attribute of a foreign namespace or without one; see the overload for the table of namespaces.</summary>
    /// <param name="style">The style.</param>
    /// <param name="group">The property element.</param>
    /// <param name="namespaceUri">The namespace name; empty for none.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style, a parent or the default style defines the property.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public bool TryResolve(OdfStyle style, OdfPropertyGroup group, string namespaceUri, string localName, out OdfResolvedValue value)
    {
        return TryResolve(style, group, namespaceUri, localName, includeDefault: true, out value);
    }

    /// <summary>
    /// Resolves one property of a style without the default style: the style and its parents only, for a caller that composes several chains
    /// (the presentation chain, then the graphic chain, then the default style, FR-ODP-053).
    /// </summary>
    /// <param name="style">The style.</param>
    /// <param name="group">The property element.</param>
    /// <param name="ns">The namespace of the property attribute.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style or a parent defines the property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public bool TryResolveInChain(OdfStyle style, OdfPropertyGroup group, OdfNamespace ns, string localName, out OdfResolvedValue value)
    {
        return TryResolve(style, group, OdfNamespaces.UriOf(ns), localName, includeDefault: false, out value);
    }

    /// <summary>Resolves one property in the style and its parents only, for a property attribute of a foreign namespace or without one.</summary>
    /// <param name="style">The style.</param>
    /// <param name="group">The property element.</param>
    /// <param name="namespaceUri">The namespace name; empty for none.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the style or a parent defines the property.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The chain is longer than <see cref="OdpLimits.MaxStyleChainDepth"/> (PS0511).</exception>
    public bool TryResolveInChain(OdfStyle style, OdfPropertyGroup group, string namespaceUri, string localName, out OdfResolvedValue value)
    {
        return TryResolve(style, group, namespaceUri, localName, includeDefault: false, out value);
    }

    /// <summary>
    /// Resolves one property in the default style of a family alone: what an element gets when it names no style, or a style the document does not
    /// have (FR-ODP-051).
    /// </summary>
    /// <param name="family">The family.</param>
    /// <param name="group">The property element.</param>
    /// <param name="ns">The namespace of the property attribute.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the document has a default style for the family and it defines the property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="localName"/> is <see langword="null"/>.</exception>
    public bool TryResolveDefault(OdfStyleFamily family, OdfPropertyGroup group, OdfNamespace ns, string localName, out OdfResolvedValue value)
    {
        return TryResolveDefault(OdfStyleFamilies.NameOf(family) ?? string.Empty, group, ns, localName, out value);
    }

    /// <summary>Resolves one property in the default style of a family given by its <c>style:family</c> value.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <param name="group">The property element.</param>
    /// <param name="ns">The namespace of the property attribute.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the document has a default style for the family and it defines the property.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="familyName"/> or <paramref name="localName"/> is <see langword="null"/>.</exception>
    public bool TryResolveDefault(string familyName, OdfPropertyGroup group, OdfNamespace ns, string localName, out OdfResolvedValue value)
    {
        return TryResolveDefault(familyName, group, OdfNamespaces.UriOf(ns), localName, out value);
    }

    /// <summary>Resolves one property in the default style of a family for a property attribute of a foreign namespace or without one.</summary>
    /// <param name="familyName">The <c>style:family</c> value.</param>
    /// <param name="group">The property element.</param>
    /// <param name="namespaceUri">The namespace name; empty for none.</param>
    /// <param name="localName">The local name of the property attribute.</param>
    /// <param name="value">The value and where it came from, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the document has a default style for the family and it defines the property.</returns>
    /// <exception cref="ArgumentNullException">A reference argument is <see langword="null"/>.</exception>
    public bool TryResolveDefault(string familyName, OdfPropertyGroup group, string? namespaceUri, string localName, out OdfResolvedValue value)
    {
        ArgumentNullException.ThrowIfNull(familyName);
        ArgumentNullException.ThrowIfNull(localName);
        value = default;
        if (namespaceUri is null || !_index.TryFindDefault(familyName, out OdfStyle? defaultStyle))
        {
            return false;
        }

        if (!defaultStyle.TryGetProperty(group, namespaceUri, localName, out string found))
        {
            return false;
        }

        value = new OdfResolvedValue(found, defaultStyle, OdfResolutionLevel.Default);
        return true;
    }

    private bool TryResolve(OdfStyle style, OdfPropertyGroup group, string? namespaceUri, string localName, bool includeDefault, out OdfResolvedValue value)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(localName);
        value = default;
        if (namespaceUri is null)
        {
            return false;
        }

        var key = new PropertyKey(style, group, namespaceUri, localName, includeDefault);
        if (_values.TryGetValue(key, out OdfResolvedValue? cached))
        {
            if (cached is { } hit)
            {
                value = hit;
                return true;
            }

            return false;
        }

        OdfResolvedValue? found = Lookup(GetChain(style), group, namespaceUri, localName, includeDefault);
        _values.Add(key, found);
        if (found is { } resolved)
        {
            value = resolved;
            return true;
        }

        return false;
    }

    private static OdfResolvedValue? Lookup(OdfStyleChain chain, OdfPropertyGroup group, string namespaceUri, string localName, bool includeDefault)
    {
        IReadOnlyList<OdfStyle> styles = chain.Styles;
        for (int i = 0; i < styles.Count; i++)
        {
            if (styles[i].TryGetProperty(group, namespaceUri, localName, out string found))
            {
                return new OdfResolvedValue(found, styles[i], i == 0 ? OdfResolutionLevel.Direct : OdfResolutionLevel.Inherited);
            }
        }

        if (includeDefault && chain.DefaultStyle is { } defaultStyle && defaultStyle.TryGetProperty(group, namespaceUri, localName, out string inherited))
        {
            return new OdfResolvedValue(inherited, defaultStyle, OdfResolutionLevel.Default);
        }

        return null;
    }

    private OdfStyleChain BuildChain(OdfStyle style)
    {
        var styles = new List<OdfStyle>(4) { style };
        _limits.RequireStyleChainDepth(_scope.Diagnostics, 1, style.Location);
        bool missing = false;
        bool cycle = false;

        // A default style has no parent and no default style above it, whatever a malformed file says.
        OdfStyle current = style;
        while (style.Kind != OdfStyleKind.Default && current.ParentName is { } parentName)
        {
            _scope.Cancellation.ThrowIfCancellationRequested();
            if (!_index.TryFindCommon(current.FamilyName, parentName, out OdfStyle? parent))
            {
                ReportMissingParent(current, parentName);
                missing = true;
                break;
            }

            int seen = IndexOfReference(styles, parent);
            if (seen >= 0)
            {
                ReportCycle(styles, seen);
                cycle = true;
                break;
            }

            styles.Add(parent);
            _limits.RequireStyleChainDepth(_scope.Diagnostics, styles.Count, style.Location);
            current = parent;
        }

        OdfStyle? defaultStyle = null;
        if (style.Kind != OdfStyleKind.Default && _index.TryFindDefault(style.FamilyName, out OdfStyle? found))
        {
            defaultStyle = found;
        }

        return new OdfStyleChain(styles, defaultStyle, missing, cycle);
    }

    private static int IndexOfReference(List<OdfStyle> styles, OdfStyle style)
    {
        for (int i = 0; i < styles.Count; i++)
        {
            if (ReferenceEquals(styles[i], style))
            {
                return i;
            }
        }

        return -1;
    }

    private void ReportMissingParent(OdfStyle child, string parentName)
    {
        // One report per missing name and family however many styles name it; the occurrences are counted by the reporter.
        string key = "missing-parent:" + child.FamilyName + ":" + parentName;
        _scope.Diagnostics.Report(DiagnosticDescriptors.UnresolvedOrDuplicateReference, child.Location, deduplicationKey: key);
    }

    private void ReportCycle(List<OdfStyle> styles, int start)
    {
        // The members of the cycle are styles[start..]; the style that is first in the document stands for it, so that one cycle is reported once
        // whichever of its members, or whichever style that leads into it, the resolution started from.
        OdfStyle first = styles[start];
        for (int i = start + 1; i < styles.Count; i++)
        {
            if (styles[i].Order < first.Order)
            {
                first = styles[i];
            }
        }

        string key = "style-cycle:" + first.FamilyName + ":" + first.Order.ToString(CultureInfo.InvariantCulture);
        _scope.Diagnostics.Report(DiagnosticDescriptors.StyleInheritanceCycle, first.Location, deduplicationKey: key);
    }

    private readonly record struct PropertyKey(OdfStyle Style, OdfPropertyGroup Group, string NamespaceUri, string LocalName, bool IncludeDefault);
}
