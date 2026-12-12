// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Text.Fonts;

/// <summary>The name of a face that a typeface matched (chapter 12 section 6.5 step 1); the matcher tries them in this order.</summary>
internal enum FontNameMatch
{
    /// <summary>Name ID 1, the family of the GDI (the faces differ in bold and italic only).</summary>
    GdiFamily = 0,

    /// <summary>Name ID 16, the typographic family (the faces differ in weight, width and slope).</summary>
    TypographicFamily = 1,

    /// <summary>Name ID 21, the WWS family.</summary>
    WwsFamily = 2,

    /// <summary>Name ID 4 (the full name) or name ID 6 (the PostScript name): the name picks one face.</summary>
    FullOrPostScriptName = 3,
}

/// <summary>One face that a typeface matched, with what the caller has to synthesize because the face lacks it.</summary>
/// <param name="Entry">The face.</param>
/// <param name="Name">The name that matched.</param>
/// <param name="SyntheticBold">Whether the request is bold and the face is not (<see cref="FontMatcher"/> explains the test for each kind of match).</param>
/// <param name="SyntheticItalic">Whether the request is italic and the face is upright.</param>
/// <param name="Vertical">Whether the typeface had a leading <c>@</c> that selected the family with vertical-font semantics (FR-LYT-063).</param>
internal readonly record struct FontMatch(FontIndexEntry Entry, FontNameMatch Name, bool SyntheticBold, bool SyntheticItalic, bool Vertical);

/// <summary>
/// Family and style matching (chapter 12 section 6.5, FR-LYT-063 and FR-LYT-064): finds the faces of an index that a typeface names and
/// puts them in the order in which a request for a style prefers them.
/// </summary>
/// <remarks>
/// <para>
/// <b>Names.</b> A typeface matches a name of a face when the two are equal ignoring case (invariant, ordinal) and leading and trailing
/// white space, in any language of the <c>name</c> table. The names are tried in tiers: name ID 1 (the GDI family), else name ID 16
/// (the typographic family), else name ID 21 (the WWS family), else name ID 4 (the full name) or 6 (the PostScript name); the first
/// tier with a face is the candidate set. A leading <c>@</c> is dropped and marks the match as vertical; when nothing is named like the
/// rest, the typeface is tried as written, so that a family whose name starts with <c>@</c> stays reachable.
/// </para>
/// <para>
/// <b>Styles.</b> Within the GDI family the faces differ in two flags only, and the order is: the face whose bold and italic flags equal
/// the request; for bold italic, the face that has one of the flags, the one whose weight is closer to 700 first; the regular face;
/// then the rest by the number of flags that differ. In every other tier the order is that of CSS Fonts Level 4 section 5.2 for the
/// weight 700 or 400, the style italic or normal and the normal width: the width first (narrower faces before wider ones), then the
/// style (italic: italic, oblique, normal; normal: normal, oblique, italic), then the weight (400 to 500: upwards to 500, then
/// downwards, then above 500; above 500: upwards, then downwards). Faces that are equal in that order stay in the order of the index
/// (document fonts, memory fonts, files of the caller, system fonts, each in ordinal path order and then face index, step 5).
/// </para>
/// <para>
/// <b>Synthesis.</b> For the GDI family the face lacks bold or italic when its flag is not set. For the other tiers a bold request
/// needs synthesis when the face has a weight below 600, and an italic request when the face is upright (an oblique face is slanted
/// already). Variable faces (step 4) are not told apart yet: they are matched and synthesized like static ones.
/// </para>
/// <para>The matcher is immutable and thread-safe.</para>
/// </remarks>
internal sealed class FontMatcher
{
    private const int BoldThreshold = 600;
    private const char VerticalPrefix = '@';

    private readonly FontIndexEntry[] _entries;
    private readonly Dictionary<string, List<int>> _gdiFamilies;
    private readonly Dictionary<string, List<int>> _typographicFamilies;
    private readonly Dictionary<string, List<int>> _wwsFamilies;
    private readonly Dictionary<string, List<int>> _faceNames;

    /// <summary>Initializes a matcher over the faces of an index.</summary>
    /// <param name="entries">The faces in tie-breaking order (<see cref="FontIndex.Entries"/>).</param>
    /// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
    internal FontMatcher(IReadOnlyList<FontIndexEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        _entries = new FontIndexEntry[entries.Count];
        _gdiFamilies = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        _typographicFamilies = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        _wwsFamilies = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        _faceNames = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
        for (int position = 0; position < _entries.Length; position++)
        {
            FontIndexEntry entry = entries[position];
            _entries[position] = entry;
            AddNames(_gdiFamilies, position, entry, 1, entry.FamilyName);
            AddNames(_typographicFamilies, position, entry, 16, entry.TypographicFamilyName);
            AddNames(_wwsFamilies, position, entry, 21, null);
            AddNames(_faceNames, position, entry, 4, entry.FullName);
            AddNames(_faceNames, position, entry, 6, entry.PostScriptName);
        }
    }

    /// <summary>
    /// Finds the faces that a typeface names, best first. The first face is the one that the request is resolved to; the others are the
    /// ones to try when it cannot be opened any more.
    /// </summary>
    /// <param name="typeface">The typeface name; a leading <c>@</c> selects the family with vertical-font semantics.</param>
    /// <param name="bold">Whether the request is bold (weight 700, else 400).</param>
    /// <param name="italic">Whether the request is italic.</param>
    /// <returns>The faces of the first name tier that has any, in the order of preference; empty when no name matches.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="typeface"/> is <see langword="null"/>.</exception>
    internal IReadOnlyList<FontMatch> Match(string typeface, bool bold, bool italic)
    {
        ArgumentNullException.ThrowIfNull(typeface);
        string name = typeface.Trim();
        if (name.Length > 1 && name[0] == VerticalPrefix)
        {
            string family = name[1..].Trim();
            if (family.Length > 0 && Find(family, bold, italic, vertical: true) is { Count: > 0 } vertical)
            {
                return vertical;
            }
        }

        return name.Length == 0 ? [] : Find(name, bold, italic, vertical: false);
    }

    private static void AddNames(Dictionary<string, List<int>> names, int position, FontIndexEntry entry, int nameId, string? effective)
    {
        Add(names, position, effective);
        foreach (FontName record in entry.Names)
        {
            if (record.NameId == nameId)
            {
                Add(names, position, record.Value);
            }
        }
    }

    private static void Add(Dictionary<string, List<int>> names, int position, string? value)
    {
        if (value is null)
        {
            return;
        }

        string key = value.Trim();
        if (key.Length == 0)
        {
            return;
        }

        if (!names.TryGetValue(key, out List<int>? positions))
        {
            positions = [];
            names.Add(key, positions);
        }

        // The faces are added in order of position, so a face that has the name twice (two languages) is the last one of the list.
        if (positions.Count == 0 || positions[^1] != position)
        {
            positions.Add(position);
        }
    }

    private static int GdiClass(FontIndexEntry entry, bool bold, bool italic)
    {
        if (entry.IsBold == bold && entry.IsItalic == italic)
        {
            return 0;
        }

        if (bold && italic && (entry.IsBold || entry.IsItalic))
        {
            return 1;
        }

        return !entry.IsBold && !entry.IsItalic ? 2 : 3;
    }

    private static int GdiKey(FontIndexEntry entry, bool bold, bool italic, int rank)
    {
        return rank switch
        {
            1 => Math.Abs(entry.Weight - FontFaceIdentity.BoldWeight),
            3 => (entry.IsBold == bold ? 0 : 1) + (entry.IsItalic == italic ? 0 : 1),
            _ => 0,
        };
    }

    private static int StyleRank(FontFaceStyle slope, bool italic)
    {
        // CSS Fonts 4 section 5.2: italic asks for italic, then oblique, then normal; normal asks for normal, then oblique, then italic.
        return slope switch
        {
            FontFaceStyle.Italic => italic ? 0 : 2,
            FontFaceStyle.Oblique => 1,
            _ => italic ? 2 : 0,
        };
    }

    private static (int Direction, int Distance) StretchRank(FontFaceStretch stretch)
    {
        // The desired width is normal, which is not above 100 percent: narrower faces first, nearest first, then wider ones.
        int difference = (int)stretch - (int)FontFaceStretch.Normal;
        return difference <= 0 ? (0, -difference) : (1, difference);
    }

    private static (int Group, int Value) WeightRank(int desired, int weight)
    {
        if (desired is >= 400 and <= 500)
        {
            if (weight >= desired && weight <= 500)
            {
                return (0, weight);
            }

            return weight < desired ? (1, -weight) : (2, weight);
        }

        if (desired < 400)
        {
            return weight <= desired ? (0, -weight) : (1, weight);
        }

        return weight >= desired ? (0, weight) : (1, -weight);
    }

    private List<FontMatch> Find(string name, bool bold, bool italic, bool vertical)
    {
        if (_gdiFamilies.TryGetValue(name, out List<int>? gdi))
        {
            return Order(gdi, FontNameMatch.GdiFamily, bold, italic, vertical);
        }

        if (_typographicFamilies.TryGetValue(name, out List<int>? typographic))
        {
            return Order(typographic, FontNameMatch.TypographicFamily, bold, italic, vertical);
        }

        if (_wwsFamilies.TryGetValue(name, out List<int>? wws))
        {
            return Order(wws, FontNameMatch.WwsFamily, bold, italic, vertical);
        }

        if (_faceNames.TryGetValue(name, out List<int>? faces))
        {
            return Order(faces, FontNameMatch.FullOrPostScriptName, bold, italic, vertical);
        }

        return [];
    }

    private List<FontMatch> Order(List<int> positions, FontNameMatch name, bool bold, bool italic, bool vertical)
    {
        int desiredWeight = bold ? FontFaceIdentity.BoldWeight : FontFaceIdentity.RegularWeight;
        int count = positions.Count;
        var keys = new (int, int, int, int, int)[count];
        var matches = new FontMatch[count];
        for (int i = 0; i < count; i++)
        {
            int position = positions[i];
            FontIndexEntry entry = _entries[position];
            bool gdi = name == FontNameMatch.GdiFamily;
            if (gdi)
            {
                int rank = GdiClass(entry, bold, italic);
                keys[i] = (rank, GdiKey(entry, bold, italic, rank), 0, 0, position);
            }
            else
            {
                (int direction, int distance) = StretchRank(entry.Stretch);
                (int group, int value) = WeightRank(desiredWeight, entry.Weight);
                keys[i] = ((direction * 1_000) + distance, StyleRank(entry.Slope, italic), group, value, position);
            }

            matches[i] = new FontMatch(
                entry,
                name,
                SyntheticBold: bold && (gdi ? !entry.IsBold : entry.Weight < BoldThreshold),
                SyntheticItalic: italic && (gdi ? !entry.IsItalic : entry.Slope == FontFaceStyle.Normal),
                vertical);
        }

        // The position is the last element of every key, so the keys are all different and the order is the same on every run.
        Array.Sort(keys, matches);
        return [.. matches];
    }
}
