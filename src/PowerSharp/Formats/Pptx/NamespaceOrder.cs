// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Xml;
using PowerSharp.Packaging.Xml;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The namespace declarations of the root element of one part, in the fixed order of spec 21 section 6.8 (FR-PPTX-061): the root element's own
/// namespace first, then <c>a</c> and <c>r</c>, then the other known prefixes in the order <c>mc</c>, <c>p14</c>, <c>p15</c>, <c>p188</c>, <c>a14</c>, <c>a16</c>,
/// <c>adec</c>, <c>ahyp</c>, <c>asvg</c>, <c>thm15</c>, <c>m</c>, <c>c</c>, <c>dgm</c>, <c>pic</c>, then every other namespace in the order in which it was first used.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only what is used.</b> The set holds the namespaces that the writer of the part will use and the namespaces that preserved payloads need (FR-PPTX-061):
/// the part writer calls <see cref="Use"/> or <see cref="UseKnown"/> for each before it starts the root element with
/// <see cref="PptxXmlWriter.StartRoot(string, NamespaceOrder, PptxAttributeOrder?)"/>, and a namespace that nothing uses is never declared. A prefix is declared once, whatever the number of calls.
/// </para>
/// <para>
/// <b>Preserved payloads keep their prefixes.</b> A payload that was read with its own prefix is registered with <see cref="Use"/> under that prefix.
/// A prefix of the fixed list counts as known only when it is bound to its usual namespace (<see cref="PptxNames.KnownNamespaces"/>); the same prefix bound to another
/// namespace by a payload is an "other" namespace and takes its place in first-seen order. When a prefix is already bound to another namespace in the
/// set, <see cref="Use"/> returns <see langword="false"/>: the payload must then declare the prefix itself on its own element, which keeps its meaning.
/// </para>
/// <para>
/// The result does not depend on the order of the calls for the known prefixes, and depends on it only for the "other" namespaces, as FR-PPTX-061 says. Writing is
/// done by the deterministic <see cref="NamespaceDeclarations"/> of chapter 06.
/// </para>
/// </remarks>
internal sealed class NamespaceOrder
{
    private const int RootRank = 0;
    private const int OtherRankBase = 1000;

    // The prefixes that follow the root's own prefix, "a" and "r" (spec 21 section 6.8), in their fixed order.
    private static readonly string[] s_knownAfterRelationships =
    [
        "mc", "p14", "p15", "p188", "a14", "a16", "adec", "ahyp", "asvg", "thm15", "m", "c", "dgm", "pic",
    ];

    private static readonly FrozenDictionary<string, int> s_knownRank = CreateKnownRank();
    private static readonly FrozenDictionary<string, string> s_knownNamespaces = CreateKnownNamespaces();

    private readonly NamespaceDeclarations _bindings = new();
    private readonly List<string> _firstSeen = [];

    /// <summary>Initializes the set of a root element.</summary>
    /// <param name="rootPrefix">The prefix of the root element; empty for a root in the default namespace.</param>
    /// <param name="rootNamespace">The namespace of the root element, which is declared first.</param>
    /// <exception cref="ArgumentNullException"><paramref name="rootPrefix"/> or <paramref name="rootNamespace"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="rootPrefix"/> is not a valid prefix or <paramref name="rootNamespace"/> is empty.</exception>
    public NamespaceOrder(string rootPrefix, string rootNamespace)
    {
        ArgumentNullException.ThrowIfNull(rootPrefix);
        ArgumentException.ThrowIfNullOrEmpty(rootNamespace);
        _ = _bindings.Add(rootPrefix, rootNamespace);
        _firstSeen.Add(rootPrefix);
        RootPrefix = rootPrefix;
        RootNamespace = rootNamespace;
    }

    /// <summary>Gets the fixed order of the known prefixes that follow <c>a</c> and <c>r</c> (spec 21 section 6.8).</summary>
    public static IReadOnlyList<string> FixedOrder => s_knownAfterRelationships;

    /// <summary>Gets the prefix of the root element.</summary>
    public string RootPrefix { get; }

    /// <summary>Gets the namespace of the root element.</summary>
    public string RootNamespace { get; }

    /// <summary>Gets the number of declarations, the root's own included.</summary>
    public int Count => _bindings.Count;

    /// <summary>Registers a namespace that the part or a preserved payload uses.</summary>
    /// <param name="prefix">The prefix, which a preserved payload keeps.</param>
    /// <param name="namespaceUri">The namespace name.</param>
    /// <returns>
    /// <see langword="true"/> when the root declares the prefix for this namespace (it does now, or already did); <see langword="false"/> when the prefix is bound to
    /// another namespace in this set, so that the user of the prefix must declare it where it is used.
    /// </returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is not a valid prefix, or <paramref name="namespaceUri"/> is empty.</exception>
    public bool Use(string prefix, string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentNullException.ThrowIfNull(namespaceUri);
        if (_bindings.TryGetNamespace(prefix, out string? existing))
        {
            return string.Equals(existing, namespaceUri, StringComparison.Ordinal);
        }

        if (_bindings.Add(prefix, namespaceUri))
        {
            _firstSeen.Add(prefix);
        }

        return true;
    }

    /// <summary>Registers a known prefix with its usual namespace (<see cref="PptxNames.KnownNamespaces"/>).</summary>
    /// <param name="prefix">One of the conventional prefixes, such as <c>a</c>, <c>r</c>, <c>p14</c> or <c>mc</c>.</param>
    /// <returns>As <see cref="Use"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="prefix"/> is not a known prefix.</exception>
    public bool UseKnown(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        if (!s_knownNamespaces.TryGetValue(prefix, out string? namespaceUri))
        {
            throw new ArgumentException("The prefix is not one of the known prefixes of the PPTX writer.", nameof(prefix));
        }

        return Use(prefix, namespaceUri);
    }

    /// <summary>Tells whether a prefix is declared by the set.</summary>
    /// <param name="prefix">The prefix.</param>
    /// <returns><see langword="true"/> when the prefix has a declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <see langword="null"/>.</exception>
    public bool Contains(string prefix)
    {
        return _bindings.TryGetNamespace(prefix, out _);
    }

    /// <summary>Gets the declarations in the order they are written.</summary>
    /// <returns>The prefix and namespace pairs.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> GetOrdered()
    {
        return CreateOrdered().GetOrdered();
    }

    /// <summary>Writes the declarations as attributes of the element that <paramref name="writer"/> has just started.</summary>
    /// <param name="writer">The writer, positioned in the start tag of the root element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteTo(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        CreateOrdered().WriteTo(writer);
    }

    /// <summary>
    /// Returns the declarations as a new <see cref="NamespaceDeclarations"/> whose order of prefixes is the order of this set, for a writer of chapter 06 that adds
    /// declarations of its own and writes them all (<see cref="Packaging.Mce.MceWriter.WriteRootDeclarations"/>); a prefix it adds comes after those of this set.
    /// </summary>
    /// <returns>The declarations; later changes to this set do not change it.</returns>
    public NamespaceDeclarations ToDeclarations()
    {
        return CreateOrdered();
    }

    // The order is computed from the rank of each prefix; NamespaceDeclarations then writes exactly that order.
    private NamespaceDeclarations CreateOrdered()
    {
        var ranked = new List<(int Rank, string Prefix)>(_firstSeen.Count);
        for (int i = 0; i < _firstSeen.Count; i++)
        {
            string prefix = _firstSeen[i];
            ranked.Add((RankOf(prefix, i), prefix));
        }

        ranked.Sort(static (left, right) => left.Rank.CompareTo(right.Rank));
        string[] order = new string[ranked.Count];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = ranked[i].Prefix;
        }

        var declarations = new NamespaceDeclarations(order);
        for (int i = 0; i < _firstSeen.Count; i++)
        {
            _ = _bindings.TryGetNamespace(_firstSeen[i], out string? namespaceUri);
            _ = declarations.Add(_firstSeen[i], namespaceUri!);
        }

        return declarations;
    }

    private int RankOf(string prefix, int firstSeen)
    {
        if (string.Equals(prefix, RootPrefix, StringComparison.Ordinal))
        {
            return RootRank;
        }

        // A known prefix counts as known only with its usual namespace; a payload may bind it to another one.
        if (s_knownRank.TryGetValue(prefix, out int rank)
            && _bindings.TryGetNamespace(prefix, out string? namespaceUri)
            && s_knownNamespaces.TryGetValue(prefix, out string? usual)
            && string.Equals(namespaceUri, usual, StringComparison.Ordinal))
        {
            return rank;
        }

        return OtherRankBase + firstSeen;
    }

    private static FrozenDictionary<string, int> CreateKnownRank()
    {
        // After the root (rank 0): a, r, then the fixed list.
        var rank = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["a"] = 1,
            ["r"] = 2,
        };
        for (int i = 0; i < s_knownAfterRelationships.Length; i++)
        {
            rank[s_knownAfterRelationships[i]] = 3 + i;
        }

        return rank.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<string, string> CreateKnownNamespaces()
    {
        var map = new Dictionary<string, string>(PptxNames.KnownNamespaces.Length, StringComparer.Ordinal);
        foreach ((string prefix, string namespaceUri) in PptxNames.KnownNamespaces)
        {
            // The xml prefix is bound by XML itself and is never declared.
            if (!string.Equals(prefix, "xml", StringComparison.Ordinal))
            {
                map.Add(prefix, namespaceUri);
            }
        }

        return map.ToFrozenDictionary(StringComparer.Ordinal);
    }
}
