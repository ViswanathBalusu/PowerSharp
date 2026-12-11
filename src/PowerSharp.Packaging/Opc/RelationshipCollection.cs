// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Xml;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// The relationships of one source: the relationships part of a part, or the package relationships (ECMA-376-2:2021 clause 9.3, FR-PKG-150
/// to FR-PKG-163). The collection keeps its relationships in order, which is the order of the file for a part that was read and the order of
/// adding for new ones, and the writer (<see cref="RelationshipsWriter"/>) writes that order.
/// </summary>
/// <remarks>
/// <para>
/// Identifiers are <c>xsd:ID</c> values that are unique within the collection, compared ordinally. <see cref="NextId"/> allocates
/// <c>rId&lt;n&gt;</c> identifiers deterministically (FR-PKG-159).
/// </para>
/// <para>
/// Internal targets resolve against <see cref="Source"/> (FR-PKG-153). The package relationships have no source part; their targets resolve
/// against the root of the package, so the target <c>ppt/presentation.xml</c> and the target <c>/ppt/presentation.xml</c> denote the same
/// part, and a target that is empty or only a fragment denotes nothing. The collection is not thread-safe.
/// </para>
/// </remarks>
public sealed class RelationshipCollection : IReadOnlyList<Relationship>
{
    // Any part in the root folder: resolving a relative reference against it resolves it against the package root, and the folder is all that
    // matters (see PartName.TryResolve).
    private static readonly PartName s_packageRoot = PartName.Parse("/x");

    private const string IdPrefix = "rId";

    // A suffix of up to this many digits is a number that fits a long; longer ones are not numbers for NextId.
    private const int MaxSuffixDigits = 18;

    private readonly List<Relationship> _items = [];
    private readonly Dictionary<string, Relationship> _byId = new(StringComparer.Ordinal);
    private long _maxSuffix;
    private bool _maxSuffixStale;

    /// <summary>Initializes a collection.</summary>
    /// <param name="source">The part that owns the relationships, or <see langword="null"/> for the package relationships.</param>
    public RelationshipCollection(PartName? source = null)
    {
        Source = source;
    }

    /// <summary>Gets the part that owns the relationships, or <see langword="null"/> for the package relationships.</summary>
    public PartName? Source { get; }

    /// <inheritdoc />
    public int Count => _items.Count;

    /// <inheritdoc />
    public Relationship this[int index] => _items[index];

    /// <summary>Gets the relationship with an identifier.</summary>
    /// <param name="id">The identifier, compared ordinally.</param>
    /// <returns>The relationship, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public Relationship? GetById(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _byId.GetValueOrDefault(id);
    }

    /// <summary>Gets the relationships of a type, in collection order. Types are compared ordinally, so case matters (FR-PKG-156).</summary>
    /// <param name="type">The relationship type.</param>
    /// <returns>The relationships of the type; the sequence reflects the collection as it is when it is enumerated.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public IEnumerable<Relationship> GetByType(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return EnumerateByType(type);
    }

    /// <summary>
    /// Adds a relationship with a target that is written as given. An internal target must resolve against <see cref="Source"/> to a valid part
    /// name (FR-PKG-153); write new ones as relative references from the source part's folder (SR-PKG-005), or use
    /// <see cref="AddInternal(string, PartName, string?)"/>, which does.
    /// </summary>
    /// <param name="type">The relationship type.</param>
    /// <param name="target">The target text: a reference to a part, or the URI of an external resource.</param>
    /// <param name="mode">Whether the target is a part of the package or external.</param>
    /// <param name="id">The identifier, or <see langword="null"/> to allocate one with <see cref="NextId"/>.</param>
    /// <returns>The added relationship.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="id"/> is not an <c>xsd:ID</c> or is in use; the mode is not defined; or an internal target does not resolve to a part name.
    /// </exception>
    public Relationship Add(string type, string target, TargetMode mode = TargetMode.Internal, string? id = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(target);
        if (mode is not (TargetMode.Internal or TargetMode.External))
        {
            throw new ArgumentException("The target mode is not a defined value.", nameof(mode));
        }

        id = CheckId(id);
        Relationship relationship;
        if (mode == TargetMode.External)
        {
            relationship = new Relationship(id, type, target, mode);
        }
        else if (TryResolveTarget(target, out PartName resolved, out string? fragment))
        {
            relationship = new Relationship(id, type, target, mode) { ResolvedTarget = resolved, Fragment = fragment };
        }
        else
        {
            throw new ArgumentException("The internal target does not resolve to a valid part name.", nameof(target));
        }

        Insert(relationship);
        return relationship;
    }

    /// <summary>
    /// Adds an internal relationship to a part, writing the target the way PowerPoint does (SR-PKG-005): a relative reference from the folder
    /// of <see cref="Source"/> (<c>slides/slide1.xml</c> from <c>/ppt/presentation.xml</c>, <c>../slideLayouts/slideLayout1.xml</c> from a
    /// slide), and for the package relationships the part name without its leading slash (<c>ppt/presentation.xml</c>).
    /// </summary>
    /// <param name="type">The relationship type.</param>
    /// <param name="target">The part to refer to.</param>
    /// <param name="id">The identifier, or <see langword="null"/> to allocate one with <see cref="NextId"/>.</param>
    /// <returns>The added relationship.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is <c>default</c>, or <paramref name="id"/> is not an <c>xsd:ID</c> or is in use.</exception>
    public Relationship AddInternal(string type, PartName target, string? id = null)
    {
        ArgumentNullException.ThrowIfNull(type);
        if (target == default)
        {
            throw new ArgumentException("The target is default, which is not a part name.", nameof(target));
        }

        id = CheckId(id);
        string reference = Source is { } source ? source.MakeRelative(target) : target.Value[1..];
        var relationship = new Relationship(id, type, reference, TargetMode.Internal) { ResolvedTarget = target };
        Insert(relationship);
        return relationship;
    }

    /// <summary>Removes the relationship with an identifier. Nothing that points to the target part changes, and the target part stays.</summary>
    /// <param name="id">The identifier, compared ordinally.</param>
    /// <returns><see langword="true"/> when a relationship was removed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public bool Remove(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!_byId.Remove(id, out Relationship? removed))
        {
            return false;
        }

        // The relationship is found by reference; there is exactly one with this identifier.
        int index = _items.FindIndex(item => ReferenceEquals(item, removed));
        _items.RemoveAt(index);
        if (TryReadSuffix(id, out long suffix) && suffix == _maxSuffix)
        {
            _maxSuffixStale = true;
        }

        return true;
    }

    /// <summary>
    /// Returns the identifier for a new relationship (FR-PKG-159): <c>rId&lt;n&gt;</c> where <c>n</c> is one more than the largest number
    /// among the identifiers that are <c>rId</c> followed by decimal digits only, and 1 when there is none, so <c>rId7</c> and <c>rIdFoo</c> give
    /// <c>rId8</c>. The result does not depend on the order of the relationships, is not reserved by the call (two calls without an
    /// <c>Add</c> between them return the same text), and never collides with an existing identifier.
    /// </summary>
    /// <returns>An identifier that is not in use.</returns>
    public string NextId()
    {
        if (_maxSuffixStale)
        {
            long max = 0;
            foreach (Relationship relationship in _items)
            {
                if (TryReadSuffix(relationship.Id, out long suffix) && suffix > max)
                {
                    max = suffix;
                }
            }

            _maxSuffix = max;
            _maxSuffixStale = false;
        }

        // The suffix has at most 18 digits, so the sum fits a long. An unusual identifier with a longer suffix could equal the candidate;
        // the loop keeps the promise of never colliding.
        long next = _maxSuffix + 1;
        string candidate = FormatId(next);
        while (_byId.ContainsKey(candidate))
        {
            next++;
            candidate = FormatId(next);
        }

        return candidate;
    }

    /// <inheritdoc />
    public IEnumerator<Relationship> GetEnumerator()
    {
        return _items.GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <summary>Tells whether a text is a valid relationship identifier: an <c>xsd:ID</c>, which is an <c>NCName</c> (FR-PKG-151).</summary>
    internal static bool IsValidId(string id)
    {
        if (id.Length == 0)
        {
            return false;
        }

        for (int i = 0; i < id.Length; i++)
        {
            char c = id[i];
            if (char.IsHighSurrogate(c) && i + 1 < id.Length && char.IsLowSurrogate(id[i + 1]))
            {
                // XML 1.0 (fifth edition) allows U+10000 to U+EFFFF in names, as first character and as later ones.
                if (char.ConvertToUtf32(c, id[i + 1]) > 0xEFFFF)
                {
                    return false;
                }

                i++;
            }
            else if (i == 0 ? !XmlConvert.IsStartNCNameChar(c) : !XmlConvert.IsNCNameChar(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Resolves an internal target against <see cref="Source"/> and separates its fragment (FR-PKG-108, FR-PKG-153, FR-PKG-162). The package
    /// relationships resolve against the package root, where an empty path has no part to denote.
    /// </summary>
    internal bool TryResolveTarget(string target, out PartName resolved, out string? fragment)
    {
        if (Source is { } source)
        {
            return source.TryResolve(target, out resolved, out fragment);
        }

        // The package is not a part, so a target without a path ("" or "#frag") would denote the package itself.
        if (target.Length == 0 || target[0] == '#')
        {
            resolved = default;
            fragment = null;
            return false;
        }

        return s_packageRoot.TryResolve(target, out resolved, out fragment);
    }

    /// <summary>Adds a relationship that the reader built: its identifier is valid and unused, and its target was resolved or kept as written.</summary>
    internal void AddRead(Relationship relationship)
    {
        Insert(relationship);
    }

    private IEnumerable<Relationship> EnumerateByType(string type)
    {
        for (int i = 0; i < _items.Count; i++)
        {
            Relationship relationship = _items[i];
            if (string.Equals(relationship.Type, type, StringComparison.Ordinal))
            {
                yield return relationship;
            }
        }
    }

    private string CheckId(string? id)
    {
        if (id is null)
        {
            return NextId();
        }

        if (!IsValidId(id))
        {
            throw new ArgumentException("The identifier is not an xsd:ID (an XML name without a colon).", nameof(id));
        }

        if (_byId.ContainsKey(id))
        {
            throw new ArgumentException("The identifier is already in use.", nameof(id));
        }

        return id;
    }

    private void Insert(Relationship relationship)
    {
        _byId.Add(relationship.Id, relationship);
        _items.Add(relationship);
        if (TryReadSuffix(relationship.Id, out long suffix) && suffix > _maxSuffix)
        {
            _maxSuffix = suffix;
        }
    }

    private static string FormatId(long number)
    {
        return string.Concat(IdPrefix, number.ToString(CultureInfo.InvariantCulture));
    }

    // "rId" followed by one to 18 ASCII digits; leading zeros are allowed and do not change the number.
    private static bool TryReadSuffix(string id, out long suffix)
    {
        suffix = 0;
        ReadOnlySpan<char> digits = id.AsSpan();
        if (!digits.StartsWith(IdPrefix, StringComparison.Ordinal))
        {
            return false;
        }

        digits = digits[IdPrefix.Length..];
        if (digits.Length is 0 or > MaxSuffixDigits)
        {
            return false;
        }

        long value = 0;
        foreach (char digit in digits)
        {
            if (digit is < '0' or > '9')
            {
                return false;
            }

            value = (value * 10) + (digit - '0');
        }

        suffix = value;
        return true;
    }
}
