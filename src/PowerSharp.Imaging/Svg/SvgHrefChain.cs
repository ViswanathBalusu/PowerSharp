// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The <c>href</c> chain of a gradient or pattern (spec 14 section 6.9.7, FR-IMG-511, FR-IMG-512): the element that a shape references,
/// followed by the element that its <c>href</c> names, and so on. Each attribute takes the first value along the chain, and the stops
/// or the content come from the first element that has any.
/// </summary>
/// <remarks>
/// <para>
/// The chain ends at an element without <c>href</c>, at one whose <c>href</c> names nothing, an element of another family (a gradient
/// refers to gradients, a pattern to patterns) or another document, and at a cycle (PS1411) or <c>MaxSvgDepth</c> elements (PS1416).
/// In every case the elements collected so far are used. The walk is iterative and visits each element once, so its cost is the length
/// of the chain, which <c>MaxSvgDepth</c> bounds.
/// </para>
/// </remarks>
internal static class SvgHrefChain
{
    /// <summary>Follows the <c>href</c> attributes from an element.</summary>
    /// <param name="document">The document.</param>
    /// <param name="start">The referenced <c>linearGradient</c>, <c>radialGradient</c> or <c>pattern</c>.</param>
    /// <param name="limits">The limits, whose depth bounds the chain.</param>
    /// <param name="reporter">The reporter that receives PS1411, PS1412 and PS1416.</param>
    /// <returns>The elements, starting with <paramref name="start"/>.</returns>
    internal static List<SvgElement> Resolve(SvgDocument document, SvgElement start, SvgLimits limits, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(start);
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(reporter);
        var chain = new List<SvgElement> { start };
        var seen = new HashSet<SvgElement>(ReferenceEqualityComparer.Instance) { start };
        SvgElement current = start;
        while (true)
        {
            string href = current.GetAttribute(SvgNames.Href)?.Trim() ?? string.Empty;
            if (href.Length == 0)
            {
                break;
            }

            if (href[0] != '#')
            {
                // Another document: external content comes only through the resolver, and paint servers have no resolver path.
                if (reporter.IsEnabled(DiagnosticDescriptors.ExternalImageResourceBlocked))
                {
                    reporter.Report(DiagnosticDescriptors.ExternalImageResourceBlocked, SvgPaintServers.Location, deduplicationKey: "href " + href);
                }

                break;
            }

            string id = href.Length > 1 && href.Contains('%', StringComparison.Ordinal) ? Uri.UnescapeDataString(href[1..]) : href[1..];
            if (id.Length == 0 || document.GetElementById(id) is not { } target || !IsSameFamily(start, target))
            {
                break;
            }

            if (!seen.Add(target))
            {
                SvgPaintServers.ReportCycle(reporter, "href " + id);
                break;
            }

            if (chain.Count >= limits.MaxDepth)
            {
                limits.Exceeded(SvgLimits.DepthId, limits.MaxDepth, (long)chain.Count + 1, SvgPaintServers.Location);
                break;
            }

            chain.Add(target);
            current = target;
        }

        return chain;
    }

    /// <summary>Gets the first value of an attribute along a chain.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="name">The attribute name.</param>
    /// <param name="onlyElementName">When not <see langword="null"/>, only elements of this name count, for attributes that a <c>linearGradient</c> and a <c>radialGradient</c> do not share.</param>
    /// <returns>The value of the first element that has the attribute, or <see langword="null"/>.</returns>
    internal static string? GetAttribute(List<SvgElement> chain, string name, string? onlyElementName = null)
    {
        ArgumentNullException.ThrowIfNull(chain);
        foreach (SvgElement element in chain)
        {
            if (onlyElementName is not null && !string.Equals(element.Name, onlyElementName, StringComparison.Ordinal))
            {
                continue;
            }

            if (element.TryGetAttribute(name, out string? value))
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Gets the first element of a chain that has a child element of a given name, or any child element.</summary>
    /// <param name="chain">The chain.</param>
    /// <param name="childName">The name of the child, or <see langword="null"/> for any child element.</param>
    /// <returns>The element, or <see langword="null"/> when none has such a child.</returns>
    internal static SvgElement? GetFirstWithChildren(List<SvgElement> chain, string? childName)
    {
        ArgumentNullException.ThrowIfNull(chain);
        foreach (SvgElement element in chain)
        {
            foreach (SvgElement child in element.ChildElements)
            {
                if (childName is null || string.Equals(child.Name, childName, StringComparison.Ordinal))
                {
                    return element;
                }
            }
        }

        return null;
    }

    private static bool IsSameFamily(SvgElement start, SvgElement target)
    {
        bool startIsGradient = start.Name is "linearGradient" or "radialGradient";
        return startIsGradient
            ? target.Name is "linearGradient" or "radialGradient"
            : string.Equals(start.Name, target.Name, StringComparison.Ordinal);
    }
}
