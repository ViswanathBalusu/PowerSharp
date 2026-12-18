// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// The result of renumbering the relationships of one relationships part (<see cref="RelationshipIdAllocator.Normalize"/>): the relationships with
/// their new identifiers and the map from the old identifiers to the new ones, which the caller applies to the <c>r:id</c> attributes of the part
/// and to the references inside preserved payloads (spec 21 section 6.5, FR-PPTX-108).
/// </summary>
internal sealed class RelationshipRenumbering
{
    private readonly Dictionary<string, string> _newIds;

    internal RelationshipRenumbering(ImmutableArray<Relationship> relationships, Dictionary<string, string> newIds)
    {
        Relationships = relationships;
        _newIds = newIds;
    }

    /// <summary>Gets the relationships in the order in which they were numbered; the first has the identifier <c>rId1</c>.</summary>
    public ImmutableArray<Relationship> Relationships { get; }

    /// <summary>Gets the new identifier of a relationship.</summary>
    /// <param name="oldId">The identifier before the renumbering, compared ordinally.</param>
    /// <param name="newId">The new identifier, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the relationship was renumbered; <see langword="false"/> for an identifier that no relationship had.</returns>
    public bool TryGetNewId(string oldId, out string? newId)
    {
        ArgumentNullException.ThrowIfNull(oldId);
        return _newIds.TryGetValue(oldId, out newId);
    }
}

/// <summary>
/// Gives the relationships of one relationships part their identifiers (spec 21 section 6.5, FR-PPTX-064): the identifiers of the loaded
/// relationships are kept, a new relationship receives <c>rId</c> and one more than the largest numeric suffix in the part, and
/// <see cref="Normalize"/> renumbers a part from <c>rId1</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Numeric suffix.</b> An identifier has a numeric suffix when it is <c>rId</c> followed by decimal digits only: <c>rId7</c> and <c>rId007</c>
/// have the suffix 7, <c>rIdFoo</c>, <c>rel3</c> and <c>RID3</c> have none. The rule is that of <see cref="RelationshipCollection.NextId"/>
/// (FR-PKG-159), so the identifier that this class allocates for a collection is the one that the collection would allocate for itself. The
/// spec says "numeric suffix" without defining it; a suffix with more than 18 digits does not count for the largest, because the number would
/// not fit a 64-bit integer.
/// </para>
/// <para>
/// <b>Preserve.</b> Tell an instance every identifier that stays in the part with <see cref="Reserve"/>, in any order (a relationship that is
/// dropped because its referencing element was removed, FR-PPTX-070, is not reserved, and its number may be given to a new relationship when it is
/// the largest), then ask for new ones with <see cref="Allocate"/> in the element order of the part. Each allocation is reserved, so the
/// following one is one higher, and an allocation never equals a reserved identifier even when an unusual identifier happens to look like the
/// candidate.
/// </para>
/// <para>
/// <b>Normalize.</b> <see cref="Normalize"/> numbers the relationships it is given from <c>rId1</c> in the order it is given; the order is the
/// caller's (<see cref="OrderPresentationRelationships"/> gives the order that SR-PPTX-005 fixes for the presentation part, the order of the
/// referencing elements is used for the other parts). <see cref="NormalizePresentation"/> does both for the presentation part.
/// </para>
/// <para>The results depend only on the calls, never on hash order, the clock or the culture (NFR-ARC-001). An instance belongs to one thread.</para>
/// </remarks>
internal sealed class RelationshipIdAllocator
{
    private const string IdPrefix = "rId";

    // A suffix of up to this many digits fits a long; longer ones are not numbers for the purpose of the largest suffix.
    private const int MaxSuffixDigits = 18;

    // SR-PPTX-005: the order in which the presentation part relates, when writing new relationships. Kinds that the list does not name follow it.
    private static readonly PartKind[] s_presentationOrder =
    [
        PartKind.SlideMaster,
        PartKind.NotesMaster,
        PartKind.HandoutMaster,
        PartKind.Slide,
        PartKind.PresentationProperties,
        PartKind.ViewProperties,
        PartKind.Theme,
        PartKind.TableStyles,
        PartKind.CommentAuthors,
        PartKind.ModernAuthors,
        PartKind.CustomXmlItem,
        PartKind.Tags,
        PartKind.EmbeddedFont,
        PartKind.VbaProject,
    ];

    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);
    private long _maxSuffix;

    /// <summary>Gets the number of identifiers that were reserved or allocated.</summary>
    public int Count => _ids.Count;

    /// <summary>Tells whether an identifier is taken: it was reserved or allocated.</summary>
    /// <param name="id">The identifier, compared ordinally.</param>
    /// <returns><see langword="true"/> when the identifier is taken.</returns>
    public bool Contains(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        return _ids.Contains(id);
    }

    /// <summary>Records the identifier of a relationship that stays in the part, so that no new relationship takes it and its number counts for the largest.</summary>
    /// <param name="id">The identifier of the loaded relationship, kept as it is.</param>
    /// <returns><see langword="true"/> when the identifier was free; <see langword="false"/> when it was taken already (the package layer never reads two relationships with one identifier).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is <see langword="null"/>.</exception>
    public bool Reserve(string id)
    {
        ArgumentNullException.ThrowIfNull(id);
        if (!_ids.Add(id))
        {
            return false;
        }

        if (TryReadSuffix(id, out long suffix) && suffix > _maxSuffix)
        {
            _maxSuffix = suffix;
        }

        return true;
    }

    /// <summary>Gives a new relationship its identifier: <c>rId</c> and one more than the largest numeric suffix that is taken, and records it as taken.</summary>
    /// <returns>The identifier.</returns>
    public string Allocate()
    {
        long next = _maxSuffix + 1;
        string candidate = Format(next);

        // The largest suffix has at most 18 digits, so the sum fits a long. An identifier with a longer suffix could still equal the candidate.
        while (_ids.Contains(candidate))
        {
            next++;
            candidate = Format(next);
        }

        _ids.Add(candidate);
        _maxSuffix = next;
        return candidate;
    }

    /// <summary>
    /// Renumbers the relationships of a part from <c>rId1</c> in the order given (section 6.5, <c>Normalize</c>). Nothing but the identifier of a
    /// relationship changes.
    /// </summary>
    /// <param name="relationships">The relationships in the order in which they are numbered: for the presentation part the order of <see cref="OrderPresentationRelationships"/>, for every other part the order of the elements that refer to them, with the relationships that no element refers to last.</param>
    /// <returns>The renumbered relationships and the map from the old identifiers to the new ones.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An element is <see langword="null"/>, or two relationships have the same identifier.</exception>
    public static RelationshipRenumbering Normalize(IReadOnlyList<Relationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        ImmutableArray<Relationship>.Builder renumbered = ImmutableArray.CreateBuilder<Relationship>(relationships.Count);
        var map = new Dictionary<string, string>(relationships.Count, StringComparer.Ordinal);
        for (int i = 0; i < relationships.Count; i++)
        {
            Relationship relationship = relationships[i];
            if (relationship is null)
            {
                throw new ArgumentException("A relationship is null.", nameof(relationships));
            }

            string newId = Format(i + 1L);
            if (!map.TryAdd(relationship.Id, newId))
            {
                throw new ArgumentException("Two relationships have the identifier " + relationship.Id + ".", nameof(relationships));
            }

            renumbered.Add(relationship with { Id = newId });
        }

        return new RelationshipRenumbering(renumbered.MoveToImmutable(), map);
    }

    /// <summary>Orders the relationships of the presentation part as SR-PPTX-005 requires for new relationships.</summary>
    /// <param name="relationships">The relationships, in their present order.</param>
    /// <returns>
    /// The relationships grouped by what they relate: slide masters, notes master, handout master, slides, presentation properties, view
    /// properties, themes, table styles, comment authors, modern authors, custom XML items, tags, embedded fonts, the VBA project, and last every
    /// other relationship (unknown types and external targets). The order inside a group is the present order; the sort is stable.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>, or holds <see langword="null"/>.</exception>
    public static ImmutableArray<Relationship> OrderPresentationRelationships(IEnumerable<Relationship> relationships)
    {
        ArgumentNullException.ThrowIfNull(relationships);
        var ranked = new List<(int Rank, int Index, Relationship Relationship)>();
        foreach (Relationship relationship in relationships)
        {
            ArgumentNullException.ThrowIfNull(relationship);
            ranked.Add((RankOf(relationship), ranked.Count, relationship));
        }

        ranked.Sort(static (left, right) => left.Rank != right.Rank ? left.Rank.CompareTo(right.Rank) : left.Index.CompareTo(right.Index));
        ImmutableArray<Relationship>.Builder result = ImmutableArray.CreateBuilder<Relationship>(ranked.Count);
        foreach ((int _, int _, Relationship relationship) in ranked)
        {
            result.Add(relationship);
        }

        return result.MoveToImmutable();
    }

    /// <summary>Renumbers the relationships of the presentation part in the order of SR-PPTX-005 (<see cref="OrderPresentationRelationships"/>), from <c>rId1</c>.</summary>
    /// <param name="relationships">The relationships of the presentation part.</param>
    /// <returns>The renumbered relationships, in the new order, and the map from the old identifiers to the new ones.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relationships"/> is <see langword="null"/>, or holds <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">Two relationships have the same identifier.</exception>
    public static RelationshipRenumbering NormalizePresentation(IEnumerable<Relationship> relationships)
    {
        return Normalize(OrderPresentationRelationships(relationships));
    }

    /// <summary>
    /// Reads the numeric suffix of an identifier: <c>rId</c> followed by decimal digits only. An identifier without one, or with more than 18 digits,
    /// has none.
    /// </summary>
    /// <param name="id">The identifier.</param>
    /// <param name="suffix">The number.</param>
    /// <returns><see langword="true"/> when the identifier has a numeric suffix.</returns>
    internal static bool TryReadSuffix(string id, out long suffix)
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
            if (!char.IsAsciiDigit(digit))
            {
                return false;
            }

            value = (value * 10) + (digit - '0');
        }

        suffix = value;
        return true;
    }

    private static int RankOf(Relationship relationship)
    {
        if (relationship.TargetMode == TargetMode.Internal
            && PptxPartTable.TryGetByRelationshipType(relationship.Type, out PptxPartRow? row))
        {
            int index = Array.IndexOf(s_presentationOrder, row.Kind);
            if (index >= 0)
            {
                return index;
            }
        }

        return s_presentationOrder.Length;
    }

    private static string Format(long number)
    {
        return string.Concat(IdPrefix, number.ToString(CultureInfo.InvariantCulture));
    }
}
