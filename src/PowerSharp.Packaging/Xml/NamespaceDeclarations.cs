// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Xml;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// The namespace declarations of a part's root element, in the deterministic order of FR-PKG-447: first the prefixes that the owning
/// chapter orders, in its order, then the others alphabetically by prefix (ordinal), each prefix once.
/// </summary>
/// <remarks>
/// <para>
/// A writer adds the namespaces it uses, in any order, and calls <see cref="WriteTo"/> right after it starts the root element; the
/// output is the same whatever the order of the calls. The empty prefix is the default namespace; when it is not in the chapter's
/// order it is the first of the alphabetical ones. The <c>xml</c> prefix is bound by XML itself and is never written; <c>xmlns</c> cannot be
/// declared.
/// </para>
/// <para>
/// Adding a prefix again with the same namespace does nothing, so declarations are never duplicated; binding it to another namespace is
/// a programming error. The writers of <see cref="SafeXml.CreateWriter"/> also leave out a declaration that repeats one in scope.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed class NamespaceDeclarations
{
    private const string XmlPrefix = "xml";
    private const string XmlNamespace = "http://www.w3.org/XML/1998/namespace";
    private const string XmlnsPrefix = "xmlns";
    private const string XmlnsNamespace = "http://www.w3.org/2000/xmlns/";

    private readonly Dictionary<string, int> _rank = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _namespaces = new(StringComparer.Ordinal);

    /// <summary>Initializes an empty set whose prefixes are all ordered alphabetically.</summary>
    public NamespaceDeclarations()
    {
    }

    /// <summary>Initializes an empty set with the owning chapter's order of prefixes.</summary>
    /// <param name="prefixOrder">The prefixes in the chapter's order; a prefix that is listed twice keeps its first place.</param>
    /// <exception cref="ArgumentNullException"><paramref name="prefixOrder"/> or one of its items is <see langword="null"/>.</exception>
    public NamespaceDeclarations(IEnumerable<string> prefixOrder)
    {
        ArgumentNullException.ThrowIfNull(prefixOrder);
        foreach (string prefix in prefixOrder)
        {
            ArgumentNullException.ThrowIfNull(prefix, nameof(prefixOrder));
            _ = _rank.TryAdd(prefix, _rank.Count);
        }
    }

    /// <summary>Gets the number of declarations.</summary>
    public int Count => _namespaces.Count;

    /// <summary>Adds a declaration.</summary>
    /// <param name="prefix">The prefix; the empty string for the default namespace.</param>
    /// <param name="namespaceUri">The namespace name; not empty.</param>
    /// <returns><see langword="true"/> when the declaration was added; <see langword="false"/> when the same one was already there, or for the <c>xml</c> prefix.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="prefix"/> is not a valid prefix or is <c>xmlns</c>, <paramref name="namespaceUri"/> is empty, the <c>xml</c> prefix
    /// is given another namespace, or <paramref name="prefix"/> is already bound to another namespace.
    /// </exception>
    public bool Add(string prefix, string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        ArgumentException.ThrowIfNullOrEmpty(namespaceUri);
        if (prefix.Length > 0 && !IsNcName(prefix))
        {
            throw new ArgumentException("The prefix is not a valid XML name without a colon.", nameof(prefix));
        }

        if (prefix == XmlnsPrefix || namespaceUri == XmlnsNamespace)
        {
            throw new ArgumentException("The xmlns prefix and namespace cannot be declared.", nameof(prefix));
        }

        if (prefix == XmlPrefix || namespaceUri == XmlNamespace)
        {
            if (prefix != XmlPrefix || namespaceUri != XmlNamespace)
            {
                throw new ArgumentException("The xml prefix is bound only to the XML namespace.", nameof(prefix));
            }

            return false;
        }

        if (_namespaces.TryGetValue(prefix, out string? existing))
        {
            if (existing == namespaceUri)
            {
                return false;
            }

            throw new ArgumentException("The prefix is already bound to another namespace.", nameof(prefix));
        }

        _namespaces.Add(prefix, namespaceUri);
        return true;
    }

    /// <summary>Gets the namespace a prefix is bound to.</summary>
    /// <param name="prefix">The prefix; the empty string for the default namespace.</param>
    /// <param name="namespaceUri">The namespace name, or <see langword="null"/> when the prefix has no declaration.</param>
    /// <returns><see langword="true"/> when the prefix has a declaration.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="prefix"/> is <see langword="null"/>.</exception>
    public bool TryGetNamespace(string prefix, out string? namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        bool found = _namespaces.TryGetValue(prefix, out string? value);
        namespaceUri = value;
        return found;
    }

    /// <summary>Gets the declarations in the order they are written.</summary>
    /// <returns>The prefix and namespace pairs.</returns>
    public IReadOnlyList<KeyValuePair<string, string>> GetOrdered()
    {
        var ordered = new List<KeyValuePair<string, string>>(_namespaces);
        ordered.Sort(Compare);
        return ordered;
    }

    /// <summary>Writes the declarations as attributes of the element that <paramref name="writer"/> has just started.</summary>
    /// <param name="writer">The writer, positioned in the start tag of the root element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="writer"/> is <see langword="null"/>.</exception>
    public void WriteTo(XmlWriter writer)
    {
        ArgumentNullException.ThrowIfNull(writer);
        foreach (KeyValuePair<string, string> declaration in GetOrdered())
        {
            if (declaration.Key.Length == 0)
            {
                writer.WriteAttributeString(XmlnsPrefix, XmlnsNamespace, declaration.Value);
            }
            else
            {
                writer.WriteAttributeString(XmlnsPrefix, declaration.Key, XmlnsNamespace, declaration.Value);
            }
        }
    }

    private static bool IsNcName(string name)
    {
        if (!XmlConvert.IsStartNCNameChar(name[0]))
        {
            return false;
        }

        for (int i = 1; i < name.Length; i++)
        {
            if (!XmlConvert.IsNCNameChar(name[i]))
            {
                return false;
            }
        }

        return true;
    }

    private int Compare(KeyValuePair<string, string> left, KeyValuePair<string, string> right)
    {
        bool leftRanked = _rank.TryGetValue(left.Key, out int leftRank);
        bool rightRanked = _rank.TryGetValue(right.Key, out int rightRank);
        if (leftRanked && rightRanked)
        {
            return leftRank.CompareTo(rightRank);
        }

        if (leftRanked != rightRanked)
        {
            return leftRanked ? -1 : 1;
        }

        return string.CompareOrdinal(left.Key, right.Key);
    }
}
