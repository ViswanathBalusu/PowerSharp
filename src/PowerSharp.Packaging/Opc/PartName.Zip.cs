// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Runtime.InteropServices;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

// The mapping between ZIP item names and part names (ECMA-376-2:2021 annex C and FR-PKG-102, FR-PKG-104 to FR-PKG-106, FR-PKG-034, FR-PKG-035).
public readonly partial record struct PartName
{
    /// <summary>
    /// Maps the name of a ZIP item to a part name (FR-PKG-104): the slash is prefixed and every non-ASCII character is percent-encoded as
    /// UTF-8 (<see cref="TryParse(ReadOnlySpan{char}, out PartName, out PartNameError)"/> does that for any text). The names that
    /// FR-PKG-035 forbids are rejected with the reason that <see cref="PartNameError"/> gives: a NUL or another control character, a backslash,
    /// an empty segment (which includes a leading slash and a doubled slash) and a <c>.</c> or <c>..</c> segment fail like the same
    /// names do in <see cref="TryParse(ReadOnlySpan{char}, out PartName, out PartNameError)"/>; a drive letter (<c>C:/a.xml</c> or <c>C:a.xml</c>)
    /// is reported as <see cref="PartNameError.InvalidCharacter"/>. The item <c>[Content_Types].xml</c> is not a part (its brackets are not
    /// allowed in a part name) and a folder item (a name that ends with a slash) is not a part either (<see cref="PartNameError.TrailingSlash"/>);
    /// a caller that reads a package sets both aside first (FR-PKG-105). The length is checked before the name is read, so a hostile name costs at
    /// most one string of 1,024 characters.
    /// </summary>
    /// <param name="itemName">The decoded name of the item, such as <c>ppt/slides/slide1.xml</c>, or <see langword="null"/>, which is reported as <see cref="PartNameError.Empty"/>.</param>
    /// <param name="name">The part name in canonical form, or <c>default</c> when the item name does not map to a part.</param>
    /// <param name="error">The first rule that the name breaks, or <see cref="PartNameError.None"/>.</param>
    /// <returns><see langword="true"/> when the item name maps to a part.</returns>
    public static bool TryFromZipItemName(string? itemName, out PartName name, out PartNameError error)
    {
        name = default;
        if (string.IsNullOrEmpty(itemName))
        {
            error = PartNameError.Empty;
            return false;
        }

        // With the slash in front the text would be longer than the limit, which the canonical form can only make longer.
        if (itemName.Length >= MaxLength)
        {
            error = PartNameError.TooLong;
            return false;
        }

        // "C:/a.xml" would be the valid part name "/C:/a.xml", but an item named like that can reach a drive when it is extracted (FR-PKG-035).
        if (itemName.Length >= 2 && char.IsAsciiLetter(itemName[0]) && itemName[1] == ':')
        {
            error = PartNameError.InvalidCharacter;
            return false;
        }

        Span<char> text = stackalloc char[MaxLength];
        text[0] = '/';
        itemName.CopyTo(text[1..]);
        return TryParse(text[..(itemName.Length + 1)], out name, out error);
    }

    /// <summary>
    /// Gets the name of the ZIP item that stores the part: the canonical form without the leading slash (FR-PKG-102), for example
    /// <c>ppt/slides/slide1.xml</c>. It is the empty string for <c>default</c>. The text is ASCII only, so it needs no encoding choice.
    /// </summary>
    /// <returns>The item name.</returns>
    public string ToZipItemName()
    {
        return _value is null ? string.Empty : _value[1..];
    }
}

/// <summary>
/// What a ZIP item of a package is (FR-PKG-104 to FR-PKG-106, FR-PKG-034, FR-PKG-035).
/// </summary>
internal enum ZipItemKind
{
    /// <summary>The item maps to a part and is the first item with that name: it is used.</summary>
    Part,

    /// <summary>The item is the content-types stream <c>[Content_Types].xml</c>, which is not a part (FR-PKG-105); the first such item is the stream.</summary>
    ContentTypes,

    /// <summary>The name ends with a slash: a folder item, ignored without a diagnostic (FR-PKG-105).</summary>
    Folder,

    /// <summary>The name does not map to a part (FR-PKG-035, FR-PKG-104, FR-PKG-110): the item is ignored and PS0613 is reported.</summary>
    InvalidName,

    /// <summary>An earlier item maps to an equivalent part name, or is the content-types stream, so the earlier one is used (FR-PKG-034): the item is ignored and PS0612 is reported.</summary>
    DuplicateName,

    /// <summary>
    /// A used part name equals this name followed by a slash and more segments, or this name continues a used part name that way (FR-PKG-106):
    /// the later item in package order is ignored and PS0621 is reported.
    /// </summary>
    PrefixConflict,

    /// <summary>
    /// The name is <c>&lt;part&gt;/[n].piece</c> or <c>&lt;part&gt;/[n].last.piece</c>: a piece of an interleaved part (FR-PKG-189). It is no part by itself and is
    /// ignored without PS0613; the piece 0 of an interleaved part that is complete is the item that has the verdict <see cref="Part"/> instead.
    /// </summary>
    PieceItem,
}

/// <summary>
/// The verdict of <see cref="ZipPartMapper"/> for one item.
/// </summary>
/// <param name="Kind">What the item is.</param>
/// <param name="Name">The part name when <paramref name="Kind"/> is <see cref="ZipItemKind.Part"/>; for the kinds that name a part that is ignored (<see cref="ZipItemKind.DuplicateName"/> of a part and <see cref="ZipItemKind.PrefixConflict"/>) the name that was found; <c>default</c> otherwise.</param>
/// <param name="Error">Why the name is not a part name when <paramref name="Kind"/> is <see cref="ZipItemKind.InvalidName"/>; <see cref="PartNameError.None"/> otherwise.</param>
internal readonly record struct ZipItemMapping(ZipItemKind Kind, PartName Name, PartNameError Error)
{
    /// <summary>Gets a value indicating whether the item is a part that is used.</summary>
    public bool IsPart => Kind == ZipItemKind.Part;
}

/// <summary>The result of <see cref="ZipPartMapper.MapAll"/>: the verdicts and the interleaved parts that were reassembled.</summary>
/// <param name="Items">One verdict per entry, in directory order.</param>
/// <param name="Interleaved">The interleaved parts that are complete (FR-PKG-189) by the index of the entry of their piece 0, whose item has the verdict <see cref="ZipItemKind.Part"/>.</param>
internal readonly record struct ZipPartMapping(ImmutableArray<ZipItemMapping> Items, IReadOnlyDictionary<int, InterleavedPart> Interleaved);

/// <summary>
/// Maps the items of a ZIP archive to part names and applies the rules for the items that are not parts or that clash (step 5 of the read
/// pipeline of spec 06 section 6.1; FR-PKG-034, FR-PKG-035, FR-PKG-104 to FR-PKG-106, FR-PKG-110).
/// </summary>
/// <remarks>
/// <para>
/// The items are judged in central directory order and each item keeps the verdict of the first rule that applies: a name that ends with a slash
/// is a folder; <c>[Content_Types].xml</c> (ASCII case-insensitive, as part names are) is the content-types stream; a name that does not map to
/// a part is invalid (PS0613); a part name that an earlier used item already has is a duplicate (PS0612, the first is used); and a part name
/// that is the folder of a used part, or that lies in the folder of a used part, is a prefix conflict (PS0621, the later item is ignored).
/// Only used parts count, so an item that was ignored never makes a later item conflict. Equivalence is that of <see cref="PartName"/>.
/// A second <c>[Content_Types].xml</c> item is reported as a duplicate (PS0612), as an ambiguous package structure of the kind that
/// differs between consumers (spec 06 open question 10).
/// </para>
/// <para>
/// The work is linear in the total length of the names: a tree of the segments of the used parts answers both conflict questions in one walk
/// down the segments of a name, so hostile names cannot make the check quadratic. The length of a name is limited before the name is read
/// (1,024 characters).
/// </para>
/// </remarks>
internal static class ZipPartMapper
{
    /// <summary>The name of the item that holds the content types of the package (FR-PKG-105).</summary>
    public const string ContentTypesItemName = "[Content_Types].xml";

    /// <summary>
    /// Maps every item of a central directory and reports the items that are ignored (PS0613, PS0612, PS0621), each at the offset of its
    /// central directory header and with its sanitized name.
    /// </summary>
    /// <param name="entries">The entries of the central directory, in directory order.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <returns>One verdict per entry, in the same order.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static ImmutableArray<ZipItemMapping> Map(ImmutableArray<ZipEntryInfo> entries, OperationScope scope)
    {
        return MapAll(entries, validity: null, scope).Items;
    }

    /// <summary>
    /// Maps every item like <see cref="Map"/> and also reassembles interleaved parts (FR-PKG-189): the pieces <c>&lt;part&gt;/[n].piece</c> and
    /// <c>&lt;part&gt;/[n].last.piece</c> are no invalid names; a part whose pieces 0 to n are all present, readable and ended by exactly one last
    /// piece is a part that takes the place of its piece 0, and any other group of pieces is ignored with PS0637. The pieces are resolved after all
    /// plain items, so a plain item wins a clash of names (PS0612, PS0621).
    /// </summary>
    /// <param name="entries">The entries of the central directory, in directory order.</param>
    /// <param name="validity">The verdicts for the entries, so that a piece that cannot be read makes its part incomplete, or <see langword="null"/> when every entry can be read.</param>
    /// <param name="scope">The operation scope: diagnostics and cancellation.</param>
    /// <returns>The verdicts and the interleaved parts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public static ZipPartMapping MapAll(ImmutableArray<ZipEntryInfo> entries, ZipEntryValidity? validity, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);

        var mappings = new ZipItemMapping[entries.Length];
        var tree = new PartTree();
        var pieces = new List<PieceItem>();
        bool sawContentTypes = false;
        CancellationCheckpoint checkpoint = scope.Budget.CreateCheckpoint();
        for (int i = 0; i < mappings.Length; i++)
        {
            checkpoint.Tick();
            ZipEntryInfo entry = entries[i];
            ZipItemMapping mapping;
            if (!entry.IsDirectory && InterleavedParts.TryParse(entry.Name, i, out PieceItem piece))
            {
                pieces.Add(piece);
                mapping = new ZipItemMapping(ZipItemKind.PieceItem, piece.Part, PartNameError.None);
            }
            else
            {
                mapping = Classify(entry.Name, tree, ref sawContentTypes);
            }

            mappings[i] = mapping;
            DiagnosticDescriptor? descriptor = mapping.Kind switch
            {
                ZipItemKind.InvalidName => DiagnosticDescriptors.InvalidPartName,
                ZipItemKind.DuplicateName => DiagnosticDescriptors.DuplicatePartName,
                ZipItemKind.PrefixConflict => DiagnosticDescriptors.PartNamePrefixConflict,
                _ => null,
            };

            if (descriptor is not null)
            {
                // The name is document text: it is sanitized and bounded for the diagnostic.
                scope.Diagnostics.Report(descriptor, new DiagnosticLocation(PartName: MessageText.Sanitize(entry.Name), ByteOffset: entry.CentralHeaderOffset));
            }
        }

        Dictionary<int, InterleavedPart> interleaved = InterleavedParts.Resolve(pieces, entries, validity, mappings, tree, scope);
        return new ZipPartMapping(ImmutableCollectionsMarshal.AsImmutableArray(mappings), interleaved);
    }

    /// <summary>
    /// Tells whether an item name is the content-types stream: <c>[Content_Types].xml</c>, compared without regard to the case of ASCII letters.
    /// </summary>
    /// <param name="itemName">The decoded item name.</param>
    /// <returns><see langword="true"/> for the content-types stream.</returns>
    public static bool IsContentTypesItem(string? itemName)
    {
        if (itemName is null || itemName.Length != ContentTypesItemName.Length)
        {
            return false;
        }

        for (int i = 0; i < itemName.Length; i++)
        {
            if (Fold(itemName[i]) != Fold(ContentTypesItemName[i]))
            {
                return false;
            }
        }

        return true;
    }

    private static ZipItemMapping Classify(string itemName, PartTree tree, ref bool sawContentTypes)
    {
        if (itemName.Length > 0 && itemName[^1] == '/')
        {
            return new ZipItemMapping(ZipItemKind.Folder, default, PartNameError.None);
        }

        if (IsContentTypesItem(itemName))
        {
            ZipItemKind kind = sawContentTypes ? ZipItemKind.DuplicateName : ZipItemKind.ContentTypes;
            sawContentTypes = true;
            return new ZipItemMapping(kind, default, PartNameError.None);
        }

        if (!PartName.TryFromZipItemName(itemName, out PartName name, out PartNameError error))
        {
            return new ZipItemMapping(ZipItemKind.InvalidName, default, error);
        }

        ZipItemKind verdict = tree.Classify(name.Value);
        if (verdict == ZipItemKind.Part)
        {
            tree.Add(name.Value);
        }

        return new ZipItemMapping(verdict, name, PartNameError.None);
    }

    private static char Fold(char c)
    {
        return c is >= 'A' and <= 'Z' ? (char)(c + ('a' - 'A')) : c;
    }

    /// <summary>
    /// The tree of the segments of the used part names. A node is a folder level; it is marked when a used part ends there, and has children when
    /// a used part lies below it.
    /// </summary>
    internal sealed class PartTree
    {
        private readonly Dictionary<NodeKey, int> _children = new(NodeKeyComparer.Instance);
        private readonly List<bool> _isPart = [false];
        private readonly List<bool> _hasChildren = [false];

        /// <summary>Decides what a part name is relative to the used parts: <see cref="ZipItemKind.Part"/> when it clashes with none.</summary>
        /// <param name="canonical">The canonical form of the name, which starts with a slash and is ASCII only.</param>
        /// <returns>The verdict: <see cref="ZipItemKind.Part"/>, <see cref="ZipItemKind.DuplicateName"/> or <see cref="ZipItemKind.PrefixConflict"/>.</returns>
        public ZipItemKind Classify(string canonical)
        {
            int node = 0;
            int start = 1;
            while (start <= canonical.Length)
            {
                int end = canonical.IndexOf('/', start);
                bool last = end < 0;
                if (last)
                {
                    end = canonical.Length;
                }

                if (!_children.TryGetValue(new NodeKey(node, canonical.Substring(start, end - start)), out node))
                {
                    // Nothing is below this level, so the rest of the name is new.
                    return ZipItemKind.Part;
                }

                if (last)
                {
                    return _isPart[node] ? ZipItemKind.DuplicateName : _hasChildren[node] ? ZipItemKind.PrefixConflict : ZipItemKind.Part;
                }

                if (_isPart[node])
                {
                    // A used part is the folder of this name.
                    return ZipItemKind.PrefixConflict;
                }

                start = end + 1;
            }

            return ZipItemKind.Part;
        }

        /// <summary>Records a part name that <see cref="Classify(string)"/> accepted.</summary>
        /// <param name="canonical">The canonical form of the name.</param>
        public void Add(string canonical)
        {
            int node = 0;
            int start = 1;
            while (start <= canonical.Length)
            {
                int end = canonical.IndexOf('/', start);
                if (end < 0)
                {
                    end = canonical.Length;
                }

                var key = new NodeKey(node, canonical.Substring(start, end - start));
                if (!_children.TryGetValue(key, out int child))
                {
                    child = _isPart.Count;
                    _children.Add(key, child);
                    _isPart.Add(false);
                    _hasChildren.Add(false);
                    _hasChildren[node] = true;
                }

                node = child;
                start = end + 1;
            }

            _isPart[node] = true;
        }
    }

    private readonly record struct NodeKey(int Parent, string Segment);

    /// <summary>Compares tree nodes by parent and segment, the segments without regard to the case of ASCII letters (the canonical form is ASCII only).</summary>
    private sealed class NodeKeyComparer : IEqualityComparer<NodeKey>
    {
        public static readonly NodeKeyComparer Instance = new();

        public bool Equals(NodeKey x, NodeKey y)
        {
            return x.Parent == y.Parent && string.Equals(x.Segment, y.Segment, StringComparison.OrdinalIgnoreCase);
        }

        public int GetHashCode(NodeKey obj)
        {
            return HashCode.Combine(obj.Parent, StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Segment));
        }
    }
}
