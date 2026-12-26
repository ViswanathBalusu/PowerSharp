// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Packaging.Opc;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// One part that <see cref="PartNameAllocator.Normalize"/> names: its kind, the name it has now and the position that fixes its place in its
/// family (spec 21 section 6.4).
/// </summary>
/// <param name="Kind">The kind of the part.</param>
/// <param name="Current">The name the part has now. A part of a family with a fixed name, a preserved name or a name chosen by its owner chapter keeps it.</param>
/// <param name="Position">
/// The primary sort key inside the family of the part, ascending. It is the position of the slide for slides, notes slides and legacy comments, the
/// position of the master for layouts and masters, and the zero-based ordinal of the first reference in document order for every other family (themes
/// as section 6.4 orders them, media, charts and so on).
/// </param>
/// <param name="SubPosition">The secondary sort key: the position of a layout in its master; zero for every other kind.</param>
/// <param name="SlideId">The slide identifier (<c>p:sldId/@id</c>) of the slide that owns a modern comment part; required for <see cref="PartKind.ModernComments"/>, zero for every other kind.</param>
internal readonly record struct PartNamingEntry(PartKind Kind, PartName Current, int Position = 0, int SubPosition = 0, uint SlideId = 0);

/// <summary>
/// Allocates and renumbers the names of the parts of a PPTX-family package (spec 21 section 6.4, FR-PPTX-063): the two behaviours of the save
/// option <c>PartNaming</c>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Preserve.</b> An instance is told the names of the loaded parts with <see cref="Reserve"/>; each new part then takes the smallest positive
/// number that is free in its family, case-insensitively, through <see cref="Allocate"/>, in the order in which the caller asks (the write order of
/// section 6.7). A family is a name stem: <c>/ppt/slides/slide{n}</c>, <c>/ppt/media/image{n}</c> and so on, taken from the name patterns of the part
/// table (<see cref="PptxPartTable"/>). Audio, video and the Microsoft media relationship share the stem <c>/ppt/media/media{n}</c>, and a number of a
/// stem with a media extension is taken whatever the extension, so <c>image1.png</c> and <c>image1.jpeg</c> never both exist. A loaded name that
/// has a leading zero (<c>slide01.xml</c>) is a different name from the one that is generated and takes no number.
/// </para>
/// <para>
/// <b>Normalize.</b> <see cref="Normalize"/> numbers every generated family from one in the order that the entries give (slides by position, layouts
/// by master and layout position, notes slides by the position of their slide, and for the other families the order of first reference). The names of
/// the parts that are not renumbered (fixed, preserved and owner-defined names) are reserved first, so a renumbered part never takes the name of a
/// part that keeps its own: that number is skipped.
/// </para>
/// <para>
/// <b>Modern comments</b> are named <c>modernComment_{sldId}_{n:X8}.xml</c>, with n the zero-based index of the part in the family of all modern comment
/// parts of the package (the chapter does not say whether the family is the package or one slide; a slide has one modern comment part, so the
/// package is the only reading in which the index means anything). Under Preserve the index is the smallest free zero-based index; a loaded name
/// whose last field is any eight hexadecimal digits occupies that value.
/// </para>
/// <para>
/// Results depend only on the sequence of calls, never on hash order or the clock, so a repeated run gives the same names (NFR-ARC-001).
/// </para>
/// </remarks>
internal sealed class PartNameAllocator
{
    private const string ModernPrefix = "/ppt/comments/modernComment_";
    private const string ModernSuffix = ".xml";
    private const string ExtensionToken = ".{ext}";
    private const string NumberToken = "{n}";

    // The extension of a media part whose extension is not known: PowerPoint writes .bin for such parts.
    private const string UnknownExtension = "bin";
    private const int MaxExtensionLength = 32;

    // The longest run of digits that is read as a number: nine digits always fit an int, and a longer one is no name this allocator generates.
    private const int MaxDigits = 9;

    private static readonly Lazy<Family[]> s_families = new(BuildFamilies);
    private static readonly Lazy<Family?[]> s_familyOfKind = new(BuildFamilyOfKind);

    private readonly HashSet<PartName> _names = [];
    private readonly FamilyState[] _states = CreateStates();
    private readonly HashSet<uint> _modernUsed = [];
    private uint _modernHint;

    /// <summary>Tells whether a name is taken: it was reserved or allocated.</summary>
    /// <param name="name">The name; names that differ only in the case of ASCII letters are the same name.</param>
    /// <returns><see langword="true"/> when the name is taken.</returns>
    public bool Contains(PartName name)
    {
        return _names.Contains(name);
    }

    /// <summary>
    /// Records the name of a part that exists, so that no new part takes it and its number is not free in its family. The name of a loaded part
    /// keeps its case.
    /// </summary>
    /// <param name="name">The name of the part.</param>
    /// <returns><see langword="true"/> when the name was free; <see langword="false"/> when a name equal to it ignoring case was taken already (the package layer reports such a package as PS2105).</returns>
    public bool Reserve(PartName name)
    {
        if (name == default || !_names.Add(name))
        {
            return false;
        }

        string value = name.Value;
        Family[] families = s_families.Value;
        for (int i = 0; i < families.Length; i++)
        {
            if (TryMatch(families[i], value, out int number))
            {
                _states[i].Used.Add(number);
            }
        }

        if (TryMatchModern(value, out uint index))
        {
            _modernUsed.Add(index);
        }

        return true;
    }

    /// <summary>
    /// Gives a new part the smallest free number of its family (section 6.4, <c>Preserve</c>) and records the name as taken.
    /// </summary>
    /// <param name="kind">The kind of the part: a kind whose names are numbered, or one with a fixed name that is still free.</param>
    /// <param name="extension">The extension of a media part (<see cref="PartKind.Image"/>, <see cref="PartKind.Audio"/>, <see cref="PartKind.Video"/>, <see cref="PartKind.MediaFile"/>) without the dot, ASCII letters and digits only; <see langword="null"/> or empty gives <c>bin</c>. It is ignored for the other kinds.</param>
    /// <returns>The new name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a part kind.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> has no generated name (its name is kept as read or chosen by its owner chapter), is a modern comment (use <see cref="AllocateModernComment"/>), or <paramref name="extension"/> is not valid.</exception>
    /// <exception cref="InvalidOperationException">The kind has a fixed name and the name is taken already.</exception>
    public PartName Allocate(PartKind kind, string? extension = null)
    {
        PptxPartRow row = GetRow(kind);
        switch (row.Naming)
        {
            case PartNamingFamily.Fixed:
                var fixedName = PartName.Parse(row.NamePattern!);
                if (!Reserve(fixedName))
                {
                    throw new InvalidOperationException("The part " + fixedName.Value + " exists already.");
                }

                return fixedName;

            case PartNamingFamily.Numbered:
                break;

            case PartNamingFamily.ModernComment:
                throw new ArgumentException("A modern comment part is named from the identifier of its slide: use AllocateModernComment.", nameof(kind));

            default:
                throw new ArgumentException("The name of a " + row.DisplayName + " part is kept as read or chosen by its owner chapter, not generated.", nameof(kind));
        }

        Family family = s_familyOfKind.Value[(int)kind]!;
        string? suffix = family.HasExtension ? "." + NormalizeExtension(extension, nameof(extension)) : family.Suffix;
        return AllocateNumbered(family, _states[family.Index], suffix);
    }

    /// <summary>
    /// Gives a new part of a kind with a fixed name that name, or, when a part that the save has no use for or does not know as this kind has it already (as in a damaged file), the
    /// name with the smallest free number from two on: <c>/ppt/viewProps2.xml</c>. The kind of a part comes from its relationship and content type, never from its name.
    /// </summary>
    /// <param name="kind">The kind of the part, which has a fixed name.</param>
    /// <returns>The new name, which is recorded as taken.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a part kind.</exception>
    /// <exception cref="ArgumentException"><paramref name="kind"/> has no fixed name.</exception>
    public PartName AllocateFixedOrNumbered(PartKind kind)
    {
        PptxPartRow row = GetRow(kind);
        if (row.Naming != PartNamingFamily.Fixed)
        {
            throw new ArgumentException("A " + row.DisplayName + " part has no fixed name.", nameof(kind));
        }

        string pattern = row.NamePattern!;
        var name = PartName.Parse(pattern);
        int dot = pattern.LastIndexOf('.');
        for (int number = 2; !Reserve(name); number++)
        {
            name = PartName.Parse(pattern[..dot] + number.ToString(CultureInfo.InvariantCulture) + pattern[dot..]);
        }

        return name;
    }

    /// <summary>Gives the new parts of one object the smallest number that is free in the families of all of them (SR-SMA-004), and records the names as taken.</summary>
    /// <param name="kinds">The kinds of the parts, whose names are numbered and have no extension of their own.</param>
    /// <returns>The names in the order of <paramref name="kinds"/>.</returns>
    public ImmutableArray<PartName> AllocateTogether(ReadOnlySpan<PartKind> kinds)
    {
        var names = new PartName[kinds.Length];
        for (int number = 1; ; number++)
        {
            bool isFree = true;
            for (int i = 0; i < kinds.Length && isFree; i++)
            {
                Family family = s_familyOfKind.Value[(int)kinds[i]]!;
                names[i] = PartName.Parse(family.Prefix + number.ToString(CultureInfo.InvariantCulture) + family.Suffix);
                isFree = !_states[family.Index].Used.Contains(number) && !_names.Contains(names[i]);
            }

            if (isFree)
            {
                foreach (PartName name in names)
                {
                    _ = Reserve(name);
                }

                return ImmutableCollectionsMarshal.AsImmutableArray(names);
            }
        }
    }

    /// <summary>
    /// Gives a new modern comment part the smallest free zero-based index of the family and records the name as taken
    /// (<c>/ppt/comments/modernComment_{sldId}_{n:X8}.xml</c>).
    /// </summary>
    /// <param name="slideId">The identifier of the slide that owns the part (<c>p:sldId/@id</c>), not zero.</param>
    /// <returns>The new name.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="slideId"/> is zero.</exception>
    public PartName AllocateModernComment(uint slideId)
    {
        ArgumentOutOfRangeException.ThrowIfZero(slideId);
        uint index = _modernHint;
        while (true)
        {
            if (!_modernUsed.Contains(index))
            {
                PartName name = BuildModern(slideId, index);
                if (!_names.Contains(name))
                {
                    _modernUsed.Add(index);
                    _names.Add(name);
                    _modernHint = index + 1;
                    return name;
                }
            }

            index++;
        }
    }

    /// <summary>
    /// Names every part of a package afresh (section 6.4, <c>Normalize</c>): slides by position, layouts by master order then layout order, masters
    /// by order, notes slides by the position of their slide, themes and every other numbered family by first reference, legacy comments by slide
    /// order and modern comments by the zero-based index of the part in slide order. The caller supplies the positions (see
    /// <see cref="PartNamingEntry"/>); this method numbers each family from one in the order of its entries, ties broken by the order of
    /// <paramref name="entries"/>.
    /// </summary>
    /// <param name="entries">The parts of the package. A part whose kind has a fixed name, a preserved name or a name chosen by its owner chapter keeps its name.</param>
    /// <returns>The new name of each entry, at the index of the entry; for a part that keeps its name, that name.</returns>
    /// <exception cref="ArgumentOutOfRangeException">An entry has a kind that is not a part kind.</exception>
    /// <exception cref="ArgumentException">An entry holds no part name, or a modern comment has no slide identifier.</exception>
    public static ImmutableArray<PartName> Normalize(IReadOnlyList<PartNamingEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var allocator = new PartNameAllocator();
        var result = new PartName[entries.Count];
        var renumbered = new List<int>();
        for (int i = 0; i < entries.Count; i++)
        {
            PartNamingEntry entry = entries[i];
            PptxPartRow row = GetRow(entry.Kind);
            if (entry.Current == default)
            {
                throw new ArgumentException("An entry holds no part name.", nameof(entries));
            }

            if (row.Naming == PartNamingFamily.Numbered)
            {
                renumbered.Add(i);
            }
            else if (row.Naming == PartNamingFamily.ModernComment)
            {
                if (entry.SlideId == 0)
                {
                    throw new ArgumentException("A modern comment entry needs the identifier of its slide.", nameof(entries));
                }

                renumbered.Add(i);
            }
            else
            {
                result[i] = entry.Current;
                allocator.Reserve(entry.Current);
            }
        }

        // Family by family, in the order of the entries' keys; the index of the entry is the last key, so the order does not depend on the sort.
        renumbered.Sort((left, right) => CompareEntries(entries, left, right));
        foreach (int index in renumbered)
        {
            PartNamingEntry entry = entries[index];
            result[index] = entry.Kind == PartKind.ModernComments
                ? allocator.AllocateModernComment(entry.SlideId)
                : allocator.Allocate(entry.Kind, ExtensionOf(entry.Current));
        }

        return ImmutableCollectionsMarshal.AsImmutableArray(result);
    }

    // The extension a renumbered media part keeps; an extension that is not plain ASCII letters and digits (a percent escape, a tilde) gives "bin".
    private static string? ExtensionOf(PartName name)
    {
        string extension = name.Extension;
        if (extension.Length > MaxExtensionLength)
        {
            return null;
        }

        foreach (char c in extension)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return null;
            }
        }

        return extension;
    }

    private static int CompareEntries(IReadOnlyList<PartNamingEntry> entries, int left, int right)
    {
        PartNamingEntry a = entries[left];
        PartNamingEntry b = entries[right];
        int result = FamilyIndexOf(a.Kind).CompareTo(FamilyIndexOf(b.Kind));
        if (result == 0)
        {
            result = a.Position.CompareTo(b.Position);
        }

        if (result == 0)
        {
            result = a.SubPosition.CompareTo(b.SubPosition);
        }

        return result != 0 ? result : left.CompareTo(right);
    }

    private static int FamilyIndexOf(PartKind kind)
    {
        return kind == PartKind.ModernComments ? s_families.Value.Length : s_familyOfKind.Value[(int)kind]!.Index;
    }

    private static PptxPartRow GetRow(PartKind kind)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a part kind.");
        }

        return PptxPartTable.Get(kind);
    }

    private PartName AllocateNumbered(Family family, FamilyState state, string? suffix)
    {
        int number = state.Hint;
        while (true)
        {
            if (!state.Used.Contains(number))
            {
                var name = PartName.Parse(family.Prefix + number.ToString(CultureInfo.InvariantCulture) + suffix);
                if (!_names.Contains(name))
                {
                    state.Used.Add(number);
                    state.Hint = number + 1;
                    _names.Add(name);
                    return name;
                }
            }

            number++;
        }
    }

    private static PartName BuildModern(uint slideId, uint index)
    {
        return PartName.Parse(string.Create(CultureInfo.InvariantCulture, $"{ModernPrefix}{slideId}_{index:X8}{ModernSuffix}"));
    }

    private static string NormalizeExtension(string? extension, string parameterName)
    {
        if (string.IsNullOrEmpty(extension))
        {
            return UnknownExtension;
        }

        if (extension.Length > MaxExtensionLength)
        {
            throw new ArgumentException("The extension is longer than " + MaxExtensionLength.ToString(CultureInfo.InvariantCulture) + " characters.", parameterName);
        }

        foreach (char c in extension)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                throw new ArgumentException("The extension holds a character that is not an ASCII letter or digit.", parameterName);
            }
        }

        return extension.ToLowerInvariant();
    }

    // A name belongs to a family when it is the stem, a number without leading zeros of up to nine digits and the suffix; for a family of media
    // files the suffix is a dot and any extension.
    private static bool TryMatch(Family family, string value, out int number)
    {
        number = 0;
        if (!value.StartsWith(family.Prefix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        int start = family.Prefix.Length;
        int end = start;
        while (end < value.Length && char.IsAsciiDigit(value[end]))
        {
            end++;
        }

        int digits = end - start;
        if (digits == 0 || digits > MaxDigits || value[start] == '0')
        {
            return false;
        }

        ReadOnlySpan<char> rest = value.AsSpan(end);
        bool matches = family.HasExtension
            ? rest.Length > 1 && rest[0] == '.' && rest.IndexOf('/') < 0
            : rest.Equals(family.Suffix, StringComparison.OrdinalIgnoreCase);
        if (!matches)
        {
            return false;
        }

        number = int.Parse(value.AsSpan(start, digits), NumberStyles.None, CultureInfo.InvariantCulture);
        return true;
    }

    // modernComment_{sldId}_{n:X8}.xml: the identifier is decimal digits, the index is exactly eight hexadecimal digits of either case.
    private static bool TryMatchModern(string value, out uint index)
    {
        index = 0;
        if (!value.StartsWith(ModernPrefix, StringComparison.OrdinalIgnoreCase) || !value.EndsWith(ModernSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        ReadOnlySpan<char> middle = value.AsSpan(ModernPrefix.Length, value.Length - ModernPrefix.Length - ModernSuffix.Length);
        int underscore = middle.IndexOf('_');
        if (underscore < 1 || middle.Length - underscore - 1 != 8)
        {
            return false;
        }

        for (int i = 0; i < underscore; i++)
        {
            if (!char.IsAsciiDigit(middle[i]))
            {
                return false;
            }
        }

        return uint.TryParse(middle[(underscore + 1)..], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out index);
    }

    private static FamilyState[] CreateStates()
    {
        var states = new FamilyState[s_families.Value.Length];
        for (int i = 0; i < states.Length; i++)
        {
            states[i] = new FamilyState();
        }

        return states;
    }

    // One family for each distinct stem of the part table's patterns, in the order of the table: the audio, video and Microsoft media rows share one.
    private static Family[] BuildFamilies()
    {
        var families = new List<Family>();
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            if (row.Naming != PartNamingFamily.Numbered)
            {
                continue;
            }

            Family family = ParsePattern(row, families.Count);
            if (families.FindIndex(existing => string.Equals(existing.Prefix, family.Prefix, StringComparison.OrdinalIgnoreCase)) < 0)
            {
                families.Add(family);
            }
        }

        return [.. families];
    }

    private static Family?[] BuildFamilyOfKind()
    {
        var byKind = new Family?[Enum.GetValues<PartKind>().Length];
        foreach (PptxPartRow row in PptxPartTable.Rows)
        {
            if (row.Naming != PartNamingFamily.Numbered)
            {
                continue;
            }

            Family parsed = ParsePattern(row, 0);
            byKind[(int)row.Kind] = Array.Find(s_families.Value, family => string.Equals(family.Prefix, parsed.Prefix, StringComparison.OrdinalIgnoreCase));
        }

        return byKind;
    }

    private static Family ParsePattern(PptxPartRow row, int index)
    {
        string pattern = row.NamePattern!;
        int token = pattern.IndexOf(NumberToken, StringComparison.Ordinal);
        string prefix = pattern[..token];
        string suffix = pattern[(token + NumberToken.Length)..];
        return new Family(index, prefix, suffix, string.Equals(suffix, ExtensionToken, StringComparison.Ordinal));
    }

    private sealed record Family(int Index, string Prefix, string Suffix, bool HasExtension);

    private sealed class FamilyState
    {
        public HashSet<int> Used { get; } = [];

        public int Hint { get; set; } = 1;
    }
}
