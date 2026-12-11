// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;

namespace PowerSharp.Packaging.Mce;

/// <summary>
/// The namespaces whose content the reader of a format understands, which decide what the markup-compatibility reader keeps, what it
/// ignores and which <c>mc:Choice</c> it selects (spec 06 sections 3.4, 6.7 and 6.8, FR-PKG-260 to FR-PKG-263).
/// </summary>
/// <remarks>
/// <para>
/// A set is immutable: <see cref="With"/> and <see cref="Without"/> return a new set and leave the receiver as it is. Namespace names
/// are compared as they are written (ordinal, case-sensitive), so the Transitional and the Strict name of a vocabulary are two names;
/// <see cref="Default"/> holds both.
/// </para>
/// <para>
/// <see cref="Default"/> is generated from the table in spec 06 section 6.8 (eng/data/understood-namespaces.json,
/// tools/CodeGen/UnderstoodNamespaces.cs): it holds the namespaces whose owning chapters implement their content in the milestone that
/// the table names, and no later one, so that content of an extension that is not modelled yet reaches the preservation path
/// (FR-PKG-261). The MCE namespace and the XML namespace are understood in every set, including the empty one, because the reader
/// cannot work without them (spec 06 section 6.7); <see cref="Without"/> cannot take them away.
/// </para>
/// </remarks>
public sealed partial class UnderstoodNamespaces
{
    private readonly FrozenSet<string> _namespaces;

    private UnderstoodNamespaces(FrozenSet<string> namespaces)
    {
        _namespaces = namespaces;
    }

    /// <summary>Gets the default set: the Transitional and Strict namespaces of every vocabulary and extension that PowerSharp models (FR-PKG-260).</summary>
    public static UnderstoodNamespaces Default { get; } = CreateDefault();

    /// <summary>Gets the names in the set, without the two that every set understands.</summary>
    internal IReadOnlyCollection<string> Namespaces => _namespaces;

    /// <summary>Tells whether a namespace is understood.</summary>
    /// <param name="namespaceUri">The namespace name; the empty string is no namespace and is not understood.</param>
    /// <returns><see langword="true"/> for the MCE namespace, the XML namespace and every name in the set.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUri"/> is <see langword="null"/>.</exception>
    public bool IsUnderstood(string namespaceUri)
    {
        ArgumentNullException.ThrowIfNull(namespaceUri);
        return IsAlwaysUnderstood(namespaceUri) || _namespaces.Contains(namespaceUri);
    }

    /// <summary>Creates a set that understands the namespaces of this set and the given ones.</summary>
    /// <param name="namespaceUris">The namespace names to add; one that the set understands already changes nothing, the MCE and the XML namespace included.</param>
    /// <returns>The new set, or this set when it understands every given name already.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUris"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">One of the names is empty.</exception>
    public UnderstoodNamespaces With(params string[] namespaceUris)
    {
        ValidateNames(namespaceUris);
        HashSet<string> names = new(_namespaces, StringComparer.Ordinal);
        foreach (string uri in namespaceUris)
        {
            if (!IsAlwaysUnderstood(uri))
            {
                names.Add(uri);
            }
        }

        return names.Count == _namespaces.Count ? this : Create(names);
    }

    /// <summary>Creates a set that understands the namespaces of this set except the given ones.</summary>
    /// <param name="namespaceUris">The namespace names to remove; one that the set does not hold changes nothing, and neither does the MCE or the XML namespace, which every set understands.</param>
    /// <returns>The new set, or this set when none of the names is in it.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="namespaceUris"/> or one of its items is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">One of the names is empty.</exception>
    public UnderstoodNamespaces Without(params string[] namespaceUris)
    {
        ValidateNames(namespaceUris);
        HashSet<string> names = new(_namespaces, StringComparer.Ordinal);
        foreach (string uri in namespaceUris)
        {
            names.Remove(uri);
        }

        return names.Count == _namespaces.Count ? this : Create(names);
    }

    // The MCE namespace and the XML namespace belong to no set: the reader cannot work without them (spec 06 section 6.7).
    private static bool IsAlwaysUnderstood(string namespaceUri)
    {
        return MceNamespace.IsMce(namespaceUri) || string.Equals(namespaceUri, MceNamespace.XmlUri, StringComparison.Ordinal);
    }

    private static UnderstoodNamespaces CreateDefault()
    {
        Entry[] entries = CreateDefaultEntries();
        HashSet<string> names = new(entries.Length, StringComparer.Ordinal);
        foreach (Entry entry in entries)
        {
            names.Add(entry.NamespaceUri);
        }

        return Create(names);
    }

    private static UnderstoodNamespaces Create(HashSet<string> names)
    {
        return new UnderstoodNamespaces(names.ToFrozenSet(StringComparer.Ordinal));
    }

    private static void ValidateNames(string[] namespaceUris)
    {
        ArgumentNullException.ThrowIfNull(namespaceUris);
        foreach (string uri in namespaceUris)
        {
            ArgumentNullException.ThrowIfNull(uri, nameof(namespaceUris));
            if (uri.Length == 0)
            {
                throw new ArgumentException("A namespace name is not empty; content without a namespace cannot be understood.", nameof(namespaceUris));
            }
        }
    }

    /// <summary>One row of the table of spec 06 section 6.8, for one conformance class: the prefix, the name, the owning chapters and the milestone from which the content is understood (FR-PKG-263).</summary>
    /// <param name="Prefix">The conventional prefix.</param>
    /// <param name="NamespaceUri">The namespace name.</param>
    /// <param name="IsStrict"><see langword="true"/> for the Strict name of a vocabulary (spec 06 section 6.9).</param>
    /// <param name="Owners">The numbers of the chapters that implement the content.</param>
    /// <param name="Milestone">The milestone from which the owning chapters implement the content (<c>M1</c>).</param>
    internal readonly record struct Entry(string Prefix, string NamespaceUri, bool IsStrict, int[] Owners, string Milestone);
}
