// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formats.Pptx.Charts.Extensions;
using PowerSharp.Formats.Pptx.Preservation;

namespace PowerSharp.Formats.Pptx.Charts;

/// <summary>Reads one child of an extension into the model.</summary>
/// <param name="content">The reader, on the start tag of the child.</param>
/// <param name="owner">The element that has the extension list.</param>
/// <param name="kept">Takes what the model does not show.</param>
/// <param name="name">The name of the child with its prefix.</param>
/// <returns><see langword="false"/> when the child is not read and has to be kept.</returns>
internal delegate bool ChartExtensionReader(ChartReadContext content, ChartElement owner, KeptChartContent kept, string name);

/// <summary>What the writer of an extension writes for.</summary>
/// <param name="Writer">The writer of the part.</param>
/// <param name="Owner">The element that has the extension list, or <see langword="null"/> for a reference that is new or edited.</param>
/// <param name="Formula">The formula of a reference that stands in its extension, or <see langword="null"/>.</param>
/// <param name="FilteredSeries">The series that an extension of a chart group holds, or <see langword="null"/>.</param>
/// <param name="Preserved">The extensions of the list that are kept as they are.</param>
internal sealed record ChartExtensionTarget(ChartXmlWriter Writer, ChartElement? Owner, string? Formula, ChartSeries? FilteredSeries, IReadOnlyList<PreservedPayload> Preserved);

/// <summary>One row of the registry: an extension with the elements that can have it and its mapping.</summary>
/// <param name="Uri">The URI in the spelling that is written.</param>
/// <param name="Prefix">The prefix of its elements, which its <c>c:ext</c> declares (SR-CHM-085).</param>
/// <param name="NamespaceUri">The namespace of its elements.</param>
/// <param name="Hosts">The local names of the elements that can have it.</param>
/// <param name="Schema">The order of its children.</param>
/// <param name="Read">Reads a child.</param>
/// <param name="Write">Adds the children to write.</param>
/// <param name="IsRepeatable">Whether a list can have several, each for one series.</param>
internal sealed record ChartExtension(
    string Uri,
    string Prefix,
    string NamespaceUri,
    ImmutableArray<string> Hosts,
    ChartSchema Schema,
    ChartExtensionReader Read,
    Action<ChartChildren, ChartExtensionTarget> Write,
    bool IsRepeatable = false);

/// <summary>The extensions of chart parts that have a mapping (spec 16 table 5.9, SR-CHM-080). Every other extension is preserved as it is, in its place in the list.</summary>
internal static class ChartExtensionRegistry
{
    private static readonly FrozenDictionary<string, ImmutableArray<ChartExtension>> s_byHost = All
        .SelectMany(static extension => extension.Hosts.Select(host => (Host: host, Extension: extension)))
        .GroupBy(static entry => entry.Host, StringComparer.Ordinal)
        .ToFrozenDictionary(static hosts => hosts.Key, static hosts => hosts.Select(static entry => entry.Extension).ToImmutableArray(), StringComparer.Ordinal);

    /// <summary>Gets the extensions in the order of the table.</summary>
    public static ImmutableArray<ChartExtension> All =>
    [
        C14Extensions.InvertedFill,
        C15SeriesExtensions.Series,
        C15FilteredSeries.Groups,
        C15SeriesExtensions.References,
        C15LabelExtensions.Labels,
        C16Extensions.UniqueId,
        C16Extensions.DataDisplay,
    ];

    /// <summary>Gets the extensions that an element can have.</summary>
    /// <param name="host">The local name of the element.</param>
    /// <returns>The extensions in the order of the table.</returns>
    public static ImmutableArray<ChartExtension> GetExtensions(string host)
    {
        return s_byHost.GetValueOrDefault(host, []);
    }

    /// <summary>Finds the mapping of an extension.</summary>
    /// <param name="host">The local name of the element that has the list.</param>
    /// <param name="uri">The URI of the extension.</param>
    /// <returns>The row, or <see langword="null"/> when the extension is to be preserved.</returns>
    public static ChartExtension? Find(string host, string? uri)
    {
        foreach (ChartExtension extension in GetExtensions(host))
        {
            if (ChartExtensionUris.AreSame(extension.Uri, uri))
            {
                return extension;
            }
        }

        return null;
    }

    /// <summary>Gets the name under which an element keeps the rest of an extension.</summary>
    /// <param name="uri">The URI of the row.</param>
    /// <param name="occurrence">How many extensions with the URI come before it in the list.</param>
    /// <returns>The name.</returns>
    public static string GetKey(string uri, int occurrence)
    {
        return string.Create(CultureInfo.InvariantCulture, $"ext:{uri}:{occurrence}");
    }

    /// <summary>Gets what an element keeps of its extensions with a URI, in the order of the list.</summary>
    /// <param name="node">The element.</param>
    /// <param name="uri">The URI of the row.</param>
    /// <returns>The extensions.</returns>
    public static IEnumerable<KeptChartContent> GetKept(ChartElement node, string uri)
    {
        ArgumentNullException.ThrowIfNull(node);
        for (int occurrence = 0; node.KeptChildren.TryGetValue(GetKey(uri, occurrence), out KeptChartContent? kept); occurrence++)
        {
            yield return kept;
        }
    }
}
