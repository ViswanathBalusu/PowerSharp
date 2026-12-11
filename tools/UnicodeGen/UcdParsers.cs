// Parsers for the Unicode Character Database files that tools/UnicodeGen reads (T12.07.01, FR-LYT-100).
//
// Everything here is pure: text in, property maps out. No file or network access, so the test project
// (tests/PowerSharp.Tools.Tests) links this file as a source file and feeds it fixture excerpts.
//
//   UnicodeData.txt        15 semicolon fields per line, with "<..., First>" / "<..., Last>" range pairs (UAX #44 section 5.7.1)
//   "code point(s) ; value # comment"   the common format of Scripts, LineBreak, EastAsianWidth, the break properties, ...
//   "code point(s) ; Property [; value]" the multi-property files PropList, DerivedCoreProperties, emoji-data, ...
//   "# @missing: range ; value"          default values (UAX #44 section 4.2.7); they apply to every code point
//                                        that no data line assigns, later @missing lines win over earlier ones
//
// Parsing is strict: a malformed line is an error that names the line, never a skipped line. Parsing is culture
// independent and the result does not depend on the order of the lines of a file other than the documented
// "later @missing wins" rule.
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.RegularExpressions;

namespace PowerSharp.UnicodeGen;

/// <summary>A line of a UCD file cannot be read.</summary>
internal sealed class UcdFormatException : FormatException
{
    /// <summary>Initializes a new instance of the <see cref="UcdFormatException"/> class.</summary>
    /// <param name="lineNumber">1-based line number.</param>
    /// <param name="message">What is wrong.</param>
    public UcdFormatException(int lineNumber, string message)
        : base(string.Create(CultureInfo.InvariantCulture, $"line {lineNumber}: {message}"))
    {
        LineNumber = lineNumber;
    }

    /// <summary>Gets the 1-based line number.</summary>
    public int LineNumber { get; }
}

/// <summary>An inclusive range of code points.</summary>
/// <param name="First">First code point.</param>
/// <param name="Last">Last code point.</param>
internal readonly record struct CodePointRange(int First, int Last)
{
    /// <summary>The highest code point.</summary>
    public const int MaxCodePoint = 0x10FFFF;

    /// <summary>The number of code points of the whole code space.</summary>
    public const long CodeSpaceSize = 0x110000;

    /// <summary>Gets the number of code points in the range.</summary>
    public int Count => Last - First + 1;

    /// <summary>Parses "0041" or "0041..005A": 4 to 6 hexadecimal digits, at most U+10FFFF, first not above last.</summary>
    /// <param name="text">The text.</param>
    /// <param name="range">The range on success.</param>
    /// <returns><see langword="true"/> when the text is a code point or a code point range.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out CodePointRange range)
    {
        range = default;
        int separator = text.IndexOf("..", StringComparison.Ordinal);
        if (separator < 0)
        {
            if (!TryParseCodePoint(text, out int single))
            {
                return false;
            }

            range = new CodePointRange(single, single);
            return true;
        }

        if (!TryParseCodePoint(text[..separator], out int first) || !TryParseCodePoint(text[(separator + 2)..], out int last) || first > last)
        {
            return false;
        }

        range = new CodePointRange(first, last);
        return true;
    }

    /// <summary>Parses one code point written as 4 to 6 hexadecimal digits.</summary>
    /// <param name="text">The text.</param>
    /// <param name="codePoint">The code point on success.</param>
    /// <returns><see langword="true"/> when the text is a code point of the code space.</returns>
    public static bool TryParseCodePoint(ReadOnlySpan<char> text, out int codePoint)
    {
        codePoint = 0;
        if (text.Length is < 4 or > 6)
        {
            return false;
        }

        return int.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out codePoint) && codePoint <= MaxCodePoint;
    }
}

/// <summary>One range of a <see cref="RangeMap{T}"/>.</summary>
/// <typeparam name="T">Value type.</typeparam>
/// <param name="First">First code point.</param>
/// <param name="Last">Last code point.</param>
/// <param name="Value">The value of every code point of the range.</param>
internal readonly record struct RangeEntry<T>(int First, int Last, T Value);

/// <summary>
/// A property map: sorted, non-overlapping code point ranges that carry a value. Code points outside every
/// range have no value (the caller applies the property's default).
/// </summary>
/// <typeparam name="T">Value type.</typeparam>
internal sealed class RangeMap<T>
    where T : IEquatable<T>
{
    private List<RangeEntry<T>> _entries = [];

    /// <summary>Gets the ranges in code point order.</summary>
    public IReadOnlyList<RangeEntry<T>> Entries => _entries;

    /// <summary>Gets the number of ranges.</summary>
    public int RangeCount => _entries.Count;

    /// <summary>Gets the number of code points that have a value.</summary>
    public long CodePointCount
    {
        get
        {
            long total = 0;
            foreach (RangeEntry<T> entry in _entries)
            {
                total += (long)entry.Last - entry.First + 1;
            }

            return total;
        }
    }

    /// <summary>Looks up the value of a code point.</summary>
    /// <param name="codePoint">The code point.</param>
    /// <param name="value">The value when found.</param>
    /// <returns><see langword="true"/> when a range covers the code point.</returns>
    public bool TryGetValue(int codePoint, [MaybeNullWhen(false)] out T value)
    {
        int index = FindFirstEndingAtOrAfter(codePoint);
        if (index < _entries.Count && _entries[index].First <= codePoint)
        {
            value = _entries[index].Value;
            return true;
        }

        value = default;
        return false;
    }

    /// <summary>Tells whether any range intersects the given range.</summary>
    /// <param name="first">First code point.</param>
    /// <param name="last">Last code point.</param>
    /// <returns><see langword="true"/> when at least one code point already has a value.</returns>
    public bool Overlaps(int first, int last)
    {
        int index = FindFirstEndingAtOrAfter(first);
        return index < _entries.Count && _entries[index].First <= last;
    }

    /// <summary>Gives every code point of the range the value, replacing values that are already there.</summary>
    /// <param name="first">First code point.</param>
    /// <param name="last">Last code point.</param>
    /// <param name="value">The value.</param>
    public void Assign(int first, int last, T value)
    {
        CheckRange(first, last);
        if (_entries.Count == 0 || first > _entries[^1].Last)
        {
            _entries.Add(new RangeEntry<T>(first, last, value));
            return;
        }

        int low = FindFirstEndingAtOrAfter(first);
        int high = low;
        while (high < _entries.Count && _entries[high].First <= last)
        {
            high++;
        }

        List<RangeEntry<T>> replacement = new(3);
        if (low < high && _entries[low].First < first)
        {
            replacement.Add(new RangeEntry<T>(_entries[low].First, first - 1, _entries[low].Value));
        }

        replacement.Add(new RangeEntry<T>(first, last, value));
        if (low < high && _entries[high - 1].Last > last)
        {
            replacement.Add(new RangeEntry<T>(last + 1, _entries[high - 1].Last, _entries[high - 1].Value));
        }

        _entries.RemoveRange(low, high - low);
        _entries.InsertRange(low, replacement);
    }

    /// <summary>Gives the value to every code point of the range that has none yet and keeps the others.</summary>
    /// <param name="first">First code point.</param>
    /// <param name="last">Last code point.</param>
    /// <param name="value">The value.</param>
    public void FillGaps(int first, int last, T value)
    {
        CheckRange(first, last);
        List<RangeEntry<T>> result = new(_entries.Count + 8);
        int index = FindFirstEndingAtOrAfter(first);
        for (int i = 0; i < index; i++)
        {
            result.Add(_entries[i]);
        }

        int cursor = first;
        for (; index < _entries.Count && _entries[index].First <= last; index++)
        {
            RangeEntry<T> entry = _entries[index];
            if (entry.First > cursor)
            {
                result.Add(new RangeEntry<T>(cursor, entry.First - 1, value));
            }

            result.Add(entry);
            cursor = entry.Last + 1;
        }

        if (cursor <= last)
        {
            result.Add(new RangeEntry<T>(cursor, last, value));
        }

        for (; index < _entries.Count; index++)
        {
            result.Add(_entries[index]);
        }

        _entries = result;
    }

    /// <summary>Merges neighbouring ranges that carry the same value.</summary>
    public void Compact()
    {
        List<RangeEntry<T>> merged = new(_entries.Count);
        foreach (RangeEntry<T> entry in _entries)
        {
            if (merged.Count > 0 && merged[^1].Last + 1 == entry.First && EqualityComparer<T>.Default.Equals(merged[^1].Value, entry.Value))
            {
                merged[^1] = merged[^1] with { Last = entry.Last };
            }
            else
            {
                merged.Add(entry);
            }
        }

        _entries = merged;
    }

    /// <summary>Creates a map with the same ranges and converted values; neighbours that become equal are merged.</summary>
    /// <typeparam name="TOut">New value type.</typeparam>
    /// <param name="selector">The conversion.</param>
    /// <returns>The new map.</returns>
    public RangeMap<TOut> Select<TOut>(Func<T, TOut> selector)
        where TOut : IEquatable<TOut>
    {
        ArgumentNullException.ThrowIfNull(selector);
        RangeMap<TOut> result = new();
        foreach (RangeEntry<T> entry in _entries)
        {
            result.Assign(entry.First, entry.Last, selector(entry.Value));
        }

        result.Compact();
        return result;
    }

    private static void CheckRange(int first, int last)
    {
        if (first < 0 || last > CodePointRange.MaxCodePoint || first > last)
        {
            throw new ArgumentOutOfRangeException(nameof(first), string.Create(CultureInfo.InvariantCulture, $"Invalid code point range {first:X4}..{last:X4}."));
        }
    }

    private int FindFirstEndingAtOrAfter(int codePoint)
    {
        int low = 0;
        int high = _entries.Count;
        while (low < high)
        {
            int middle = low + ((high - low) / 2);
            if (_entries[middle].Last < codePoint)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return low;
    }
}

/// <summary>What the first comment lines of a UCD file say about the file.</summary>
/// <param name="FileName">The name from the first comment line without version and extension (for example "Scripts"), or <see langword="null"/>.</param>
/// <param name="Version">The version in the file name line (for example "17.0.0"), or <see langword="null"/> when the line has none.</param>
/// <param name="CopyrightYear">The year of the copyright line, or <see langword="null"/>.</param>
internal sealed record UcdHeader(string? FileName, string? Version, int? CopyrightYear);

/// <summary>A data line split at semicolons, comment removed, fields trimmed.</summary>
/// <param name="LineNumber">1-based line number.</param>
/// <param name="Fields">The fields, the first one being the code point or code point range (or sequence).</param>
internal sealed record UcdRawRecord(int LineNumber, IReadOnlyList<string> Fields);

/// <summary>An <c># @missing: range ; value</c> line.</summary>
/// <param name="LineNumber">1-based line number.</param>
/// <param name="Range">The range the default applies to.</param>
/// <param name="Values">The fields after the range: a value, or a property name and a value.</param>
internal sealed record UcdMissingLine(int LineNumber, CodePointRange Range, IReadOnlyList<string> Values);

/// <summary>A UCD file split into data lines and @missing lines.</summary>
/// <param name="Header">Header information.</param>
/// <param name="Records">Data lines in file order.</param>
/// <param name="Missing">@missing lines in file order.</param>
internal sealed record UcdDocument(UcdHeader Header, IReadOnlyList<UcdRawRecord> Records, IReadOnlyList<UcdMissingLine> Missing);

/// <summary>Splits UCD text into lines, comments, @missing lines and fields.</summary>
internal static class UcdReader
{
    private const int HeaderCommentLines = 24;
    private const string MissingPrefix = "@missing:";

    private static readonly Regex s_fileNameLine = new(@"^(?<name>[A-Za-z0-9_\-]+?)(?:-(?<version>\d+\.\d+\.\d+))?\.txt\b", RegexOptions.CultureInvariant);
    private static readonly Regex s_copyright = new(@"(?:©|\(c\)|Copyright)\s*(?:\(c\)\s*)?(?<year>\d{4})", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

    /// <summary>Reads the text of a UCD file in the semicolon-separated format.</summary>
    /// <param name="text">File content. A byte order mark and CR LF line ends are accepted.</param>
    /// <returns>The document.</returns>
    /// <exception cref="UcdFormatException">An @missing line has no valid range.</exception>
    public static UcdDocument Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<UcdRawRecord> records = [];
        List<UcdMissingLine> missing = [];
        List<string> headerLines = [];
        int lineNumber = 0;
        foreach (string rawLine in text.Split('\n'))
        {
            lineNumber++;
            string line = rawLine.TrimEnd('\r');
            if (lineNumber == 1)
            {
                line = line.TrimStart('﻿');
            }

            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                continue;
            }

            if (trimmed[0] == '#')
            {
                string body = trimmed.TrimStart('#').Trim();
                if (body.StartsWith(MissingPrefix, StringComparison.Ordinal))
                {
                    missing.Add(ReadMissing(lineNumber, body[MissingPrefix.Length..]));
                }
                else if (records.Count == 0 && headerLines.Count < HeaderCommentLines)
                {
                    headerLines.Add(body);
                }

                continue;
            }

            int comment = trimmed.IndexOf('#', StringComparison.Ordinal);
            string data = comment >= 0 ? trimmed[..comment] : trimmed;
            if (data.Trim().Length == 0)
            {
                continue;
            }

            records.Add(new UcdRawRecord(lineNumber, SplitFields(data)));
        }

        return new UcdDocument(ReadHeader(headerLines), records, missing);
    }

    /// <summary>Splits a data line at semicolons and trims the fields.</summary>
    /// <param name="data">The line without comment.</param>
    /// <returns>The fields.</returns>
    public static string[] SplitFields(string data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string[] fields = data.Split(';');
        for (int i = 0; i < fields.Length; i++)
        {
            fields[i] = fields[i].Trim();
        }

        return fields;
    }

    private static UcdMissingLine ReadMissing(int lineNumber, string remainder)
    {
        string[] fields = SplitFields(remainder);
        if (fields.Length < 2 || !CodePointRange.TryParse(fields[0], out CodePointRange range))
        {
            throw new UcdFormatException(lineNumber, "an @missing line needs a code point range and a value");
        }

        return new UcdMissingLine(lineNumber, range, fields[1..]);
    }

    private static UcdHeader ReadHeader(List<string> headerLines)
    {
        string? name = null;
        string? version = null;
        if (headerLines.Count > 0)
        {
            Match match = s_fileNameLine.Match(headerLines[0]);
            if (match.Success)
            {
                name = match.Groups["name"].Value;
                version = match.Groups["version"].Success ? match.Groups["version"].Value : null;
            }
        }

        int? year = null;
        foreach (string line in headerLines)
        {
            Match match = s_copyright.Match(line);
            if (match.Success)
            {
                year = int.Parse(match.Groups["year"].Value, NumberStyles.None, CultureInfo.InvariantCulture);
                break;
            }
        }

        return new UcdHeader(name, version, year);
    }
}

/// <summary>A canonical or compatibility decomposition of UnicodeData.txt.</summary>
/// <param name="Tag">The compatibility tag without angle brackets (for example "compat"), or <see langword="null"/> for a canonical decomposition.</param>
/// <param name="CodePoints">The decomposition mapping.</param>
internal sealed record UnicodeDecomposition(string? Tag, IReadOnlyList<int> CodePoints);

/// <summary>One entry of UnicodeData.txt; a First/Last pair is one entry that covers the whole range.</summary>
/// <param name="Range">The code point or range.</param>
/// <param name="Name">The character name, or the range name such as "&lt;CJK Ideograph Extension A&gt;".</param>
/// <param name="GeneralCategory">General_Category value (short name).</param>
/// <param name="CombiningClass">Canonical_Combining_Class (0 to 254).</param>
/// <param name="BidiClass">Bidi_Class value (short name).</param>
/// <param name="BidiMirrored">Bidi_Mirrored.</param>
internal sealed record UnicodeDataEntry(CodePointRange Range, string Name, string GeneralCategory, int CombiningClass, string BidiClass, bool BidiMirrored);

/// <summary>The content of UnicodeData.txt as entries, property maps and mapping tables.</summary>
internal sealed class UnicodeDataTable
{
    /// <summary>Gets the entries in code point order.</summary>
    public required IReadOnlyList<UnicodeDataEntry> Entries { get; init; }

    /// <summary>Gets General_Category; code points that UnicodeData.txt omits are Cn (unassigned) per UAX #44.</summary>
    public required RangeMap<string> GeneralCategory { get; init; }

    /// <summary>Gets Canonical_Combining_Class; code points that UnicodeData.txt omits have class 0.</summary>
    public required RangeMap<int> CombiningClass { get; init; }

    /// <summary>Gets the Bidi_Class column for the listed code points only (the Derived file carries the defaults for the others).</summary>
    public required RangeMap<string> BidiClass { get; init; }

    /// <summary>Gets Bidi_Mirrored = Y for the listed code points.</summary>
    public required RangeMap<string> BidiMirrored { get; init; }

    /// <summary>Gets the decomposition mappings by code point.</summary>
    public required SortedDictionary<int, UnicodeDecomposition> Decompositions { get; init; }

    /// <summary>Gets the simple uppercase mappings.</summary>
    public required SortedDictionary<int, int> SimpleUppercase { get; init; }

    /// <summary>Gets the simple lowercase mappings.</summary>
    public required SortedDictionary<int, int> SimpleLowercase { get; init; }

    /// <summary>Gets the simple titlecase mappings.</summary>
    public required SortedDictionary<int, int> SimpleTitlecase { get; init; }
}

/// <summary>A Bidi_Paired_Bracket pair of BidiBrackets.txt.</summary>
/// <param name="Pair">The Bidi_Paired_Bracket code point.</param>
/// <param name="Type">The Bidi_Paired_Bracket_Type: 'o' open, 'c' close.</param>
internal sealed record BidiBracket(int Pair, char Type);

/// <summary>A line of SpecialCasing.txt.</summary>
/// <param name="CodePoint">The code point.</param>
/// <param name="Lower">Full lowercase mapping.</param>
/// <param name="Title">Full titlecase mapping.</param>
/// <param name="Upper">Full uppercase mapping.</param>
/// <param name="Condition">The condition list (for example "Final_Sigma" or "tr"), or <see langword="null"/> for an unconditional mapping.</param>
internal sealed record SpecialCasingEntry(int CodePoint, IReadOnlyList<int> Lower, IReadOnlyList<int> Title, IReadOnlyList<int> Upper, string? Condition);

/// <summary>A line of CaseFolding.txt.</summary>
/// <param name="CodePoint">The code point.</param>
/// <param name="Status">The status: 'C' common, 'F' full, 'S' simple, 'T' Turkic.</param>
/// <param name="Mapping">The folded code points.</param>
internal sealed record CaseFoldingEntry(int CodePoint, char Status, IReadOnlyList<int> Mapping);

/// <summary>A line of an emoji sequence file.</summary>
/// <param name="CodePoints">The sequence.</param>
/// <param name="Type">The type field (for example "RGI_Emoji_ZWJ_Sequence").</param>
/// <param name="Description">The description field.</param>
internal sealed record EmojiSequence(IReadOnlyList<int> CodePoints, string Type, string Description);

/// <summary>One row of PropertyValueAliases.txt.</summary>
/// <param name="Property">The short property name (for example "sc").</param>
/// <param name="Names">The fields after the property: short name, long name and further aliases (for "ccc": the number first).</param>
internal sealed record PropertyValueAlias(string Property, IReadOnlyList<string> Names);

/// <summary>The rows of PropertyValueAliases.txt.</summary>
internal sealed class PropertyValueAliases
{
    private readonly SortedDictionary<string, List<PropertyValueAlias>> _byProperty = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, string>> _loose = new(StringComparer.Ordinal);

    /// <summary>Gets the number of rows.</summary>
    public int Count => _byProperty.Values.Sum(rows => rows.Count);

    /// <summary>Gets the short property names that have rows.</summary>
    public IEnumerable<string> Properties => _byProperty.Keys;

    /// <summary>Gets the rows of a property.</summary>
    /// <param name="property">Short property name.</param>
    /// <returns>The rows in file order, empty when the property is unknown.</returns>
    public IReadOnlyList<PropertyValueAlias> Rows(string property)
    {
        return _byProperty.TryGetValue(property, out List<PropertyValueAlias>? rows) ? rows : [];
    }

    /// <summary>Finds the row of a value by any of its names (ordinal, ignoring case).</summary>
    /// <param name="property">Short property name.</param>
    /// <param name="name">Any name of the value.</param>
    /// <returns>The row, or <see langword="null"/>.</returns>
    public PropertyValueAlias? Find(string property, string name)
    {
        return Rows(property).FirstOrDefault(row => row.Names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)));
    }

    /// <summary>Resolves a value name to the long name of its row, comparing like UAX #44 loose matching (ignoring case, spaces, underscores and hyphens).</summary>
    /// <param name="property">Short property name.</param>
    /// <param name="name">Any name of the value, for example "AL" or "Arabic_Letter".</param>
    /// <param name="longName">The long name (the second name of the row) on success.</param>
    /// <returns><see langword="true"/> when the property has a value with that name.</returns>
    public bool TryGetLongName(string property, string name, [MaybeNullWhen(false)] out string longName)
    {
        ArgumentNullException.ThrowIfNull(property);
        ArgumentNullException.ThrowIfNull(name);
        if (!_loose.TryGetValue(property, out Dictionary<string, string>? table))
        {
            table = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (PropertyValueAlias row in Rows(property))
            {
                foreach (string alias in row.Names)
                {
                    // The first row that uses a name wins: some rows share a short name with another row's long name.
                    table.TryAdd(Loose(alias), row.Names[1]);
                }
            }

            _loose.Add(property, table);
        }

        return table.TryGetValue(Loose(name), out longName);
    }

    /// <summary>Adds a row.</summary>
    /// <param name="row">The row.</param>
    public void Add(PropertyValueAlias row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (!_byProperty.TryGetValue(row.Property, out List<PropertyValueAlias>? rows))
        {
            rows = [];
            _byProperty.Add(row.Property, rows);
        }

        rows.Add(row);
        _loose.Remove(row.Property);
    }

    private static string Loose(string name)
    {
        return name.Replace("_", string.Empty, StringComparison.Ordinal).Replace(" ", string.Empty, StringComparison.Ordinal).Replace("-", string.Empty, StringComparison.Ordinal).ToUpperInvariant();
    }
}

/// <summary>Parsers of the individual file formats.</summary>
internal static class UcdParsers
{
    /// <summary>The value of a binary property for the code points that have it (the long name of "Y" in PropertyValueAliases.txt).</summary>
    public const string Yes = "Yes";

    private const int UnicodeDataFieldCount = 15;
    private const string FirstSuffix = ", First>";
    private const string LastSuffix = ", Last>";
    private const string Unassigned = "Cn";

    /// <summary>Parses UnicodeData.txt.</summary>
    /// <param name="text">File content.</param>
    /// <returns>The table.</returns>
    /// <exception cref="UcdFormatException">A line is malformed, lines are not in ascending order or a First line has no matching Last line.</exception>
    public static UnicodeDataTable ParseUnicodeData(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<UnicodeDataEntry> entries = [];
        SortedDictionary<int, UnicodeDecomposition> decompositions = [];
        SortedDictionary<int, int> upper = [];
        SortedDictionary<int, int> lower = [];
        SortedDictionary<int, int> title = [];

        int lineNumber = 0;
        int previousLast = -1;
        UnicodeDataEntry? pendingFirst = null;
        int pendingFirstLine = 0;
        foreach (string rawLine in text.Split('\n'))
        {
            lineNumber++;
            string line = rawLine.TrimEnd('\r');
            if (lineNumber == 1)
            {
                line = line.TrimStart('﻿');
            }

            if (line.Trim().Length == 0)
            {
                continue;
            }

            string[] fields = UcdReader.SplitFields(line);
            if (fields.Length != UnicodeDataFieldCount)
            {
                throw new UcdFormatException(lineNumber, string.Create(CultureInfo.InvariantCulture, $"UnicodeData.txt lines have {UnicodeDataFieldCount} fields, found {fields.Length}"));
            }

            if (!CodePointRange.TryParseCodePoint(fields[0], out int codePoint))
            {
                throw new UcdFormatException(lineNumber, $"'{fields[0]}' is not a code point");
            }

            string name = fields[1];
            if (!int.TryParse(fields[3], NumberStyles.None, CultureInfo.InvariantCulture, out int combiningClass) || combiningClass > 254)
            {
                throw new UcdFormatException(lineNumber, $"'{fields[3]}' is not a canonical combining class");
            }

            if (fields[2].Length != 2 || fields[4].Length == 0 || fields[9] is not ("Y" or "N"))
            {
                throw new UcdFormatException(lineNumber, "General_Category, Bidi_Class or Bidi_Mirrored is malformed");
            }

            bool isFirst = name.EndsWith(FirstSuffix, StringComparison.Ordinal);
            bool isLast = name.EndsWith(LastSuffix, StringComparison.Ordinal);
            if (pendingFirst is not null)
            {
                if (!isLast || name[..^LastSuffix.Length] != pendingFirst.Name[..^FirstSuffix.Length])
                {
                    throw new UcdFormatException(pendingFirstLine, "a '<..., First>' line must be followed by the matching '<..., Last>' line");
                }

                if (codePoint < pendingFirst.Range.First)
                {
                    throw new UcdFormatException(lineNumber, "the Last line of a range is below its First line");
                }

                entries[^1] = pendingFirst with { Range = new CodePointRange(pendingFirst.Range.First, codePoint), Name = name[..^LastSuffix.Length] + ">" };
                previousLast = codePoint;
                pendingFirst = null;
                continue;
            }

            if (isLast)
            {
                throw new UcdFormatException(lineNumber, "a '<..., Last>' line without a '<..., First>' line before it");
            }

            if (codePoint <= previousLast)
            {
                throw new UcdFormatException(lineNumber, $"code points must ascend, U+{codePoint:X4} follows U+{previousLast:X4}");
            }

            UnicodeDataEntry entry = new(new CodePointRange(codePoint, codePoint), isFirst ? name[..^FirstSuffix.Length] + ">" : name, fields[2], combiningClass, fields[4], fields[9] == "Y");
            if (isFirst)
            {
                pendingFirst = entry with { Name = name };
                pendingFirstLine = lineNumber;
                entries.Add(entry);
                previousLast = codePoint;
                if (fields[5].Length > 0 || fields[12].Length > 0 || fields[13].Length > 0 || fields[14].Length > 0)
                {
                    throw new UcdFormatException(lineNumber, "a range entry cannot have decomposition or case mappings");
                }

                continue;
            }

            entries.Add(entry);
            previousLast = codePoint;
            if (fields[5].Length > 0)
            {
                decompositions.Add(codePoint, ParseDecomposition(fields[5], lineNumber));
            }

            AddCaseMapping(upper, codePoint, fields[12], lineNumber);
            AddCaseMapping(lower, codePoint, fields[13], lineNumber);
            AddCaseMapping(title, codePoint, fields[14], lineNumber);
        }

        if (pendingFirst is not null)
        {
            throw new UcdFormatException(pendingFirstLine, "a '<..., First>' line at the end of the file has no '<..., Last>' line");
        }

        RangeMap<string> generalCategory = new();
        RangeMap<int> combiningClass0 = new();
        RangeMap<string> bidiClass = new();
        RangeMap<string> mirrored = new();
        foreach (UnicodeDataEntry entry in entries)
        {
            generalCategory.Assign(entry.Range.First, entry.Range.Last, entry.GeneralCategory);
            combiningClass0.Assign(entry.Range.First, entry.Range.Last, entry.CombiningClass);
            bidiClass.Assign(entry.Range.First, entry.Range.Last, entry.BidiClass);
            if (entry.BidiMirrored)
            {
                mirrored.Assign(entry.Range.First, entry.Range.Last, Yes);
            }
        }

        generalCategory.FillGaps(0, CodePointRange.MaxCodePoint, Unassigned);
        combiningClass0.FillGaps(0, CodePointRange.MaxCodePoint, 0);
        generalCategory.Compact();
        combiningClass0.Compact();
        bidiClass.Compact();
        mirrored.Compact();
        return new UnicodeDataTable
        {
            Entries = entries,
            GeneralCategory = generalCategory,
            CombiningClass = combiningClass0,
            BidiClass = bidiClass,
            BidiMirrored = mirrored,
            Decompositions = decompositions,
            SimpleUppercase = upper,
            SimpleLowercase = lower,
            SimpleTitlecase = title,
        };
    }

    /// <summary>Parses a file of "code point(s) ; value" lines (Scripts, LineBreak, Blocks, ...).</summary>
    /// <param name="document">The document.</param>
    /// <returns>The map; @missing defaults fill the code points that no data line covers.</returns>
    /// <exception cref="UcdFormatException">A line is malformed or assigns a code point twice.</exception>
    public static RangeMap<string> ParseValueMap(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        RangeMap<string> map = new();
        RangeMap<bool> seen = new();
        foreach (UcdRawRecord record in document.Records)
        {
            RequireFields(record, 2, 2);
            AssignOnce(map, seen, record, RangeOf(record), record.Fields[1]);
        }

        for (int i = document.Missing.Count - 1; i >= 0; i--)
        {
            UcdMissingLine missing = document.Missing[i];
            map.FillGaps(missing.Range.First, missing.Range.Last, missing.Values[^1]);
        }

        map.Compact();
        return map;
    }

    /// <summary>Parses <see cref="ParseValueMap(UcdDocument)"/> from text.</summary>
    /// <param name="text">File content.</param>
    /// <returns>The map.</returns>
    public static RangeMap<string> ParseValueMap(string text)
    {
        return ParseValueMap(UcdReader.Read(text));
    }

    /// <summary>
    /// Parses a file that holds several properties: "code point(s) ; Property" is a binary property (value <see cref="Yes"/>),
    /// "code point(s) ; Property ; value" an enumerated one (PropList, DerivedCoreProperties, DerivedNormalizationProps, emoji-data).
    /// </summary>
    /// <param name="document">The document.</param>
    /// <returns>One map per property, by property name in ordinal order.</returns>
    /// <exception cref="UcdFormatException">A line is malformed, assigns a code point of a property twice, or an @missing line names no property.</exception>
    public static SortedDictionary<string, RangeMap<string>> ParseNamedProperties(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        SortedDictionary<string, RangeMap<string>> maps = new(StringComparer.Ordinal);
        Dictionary<string, RangeMap<bool>> seen = new(StringComparer.Ordinal);
        foreach (UcdRawRecord record in document.Records)
        {
            RequireFields(record, 2, 3, allowEmptyLast: record.Fields.Count == 3);
            string property = record.Fields[1];
            if (property.Length == 0)
            {
                throw new UcdFormatException(record.LineNumber, "the property name is empty");
            }

            if (!maps.TryGetValue(property, out RangeMap<string>? map))
            {
                map = new RangeMap<string>();
                maps.Add(property, map);
                seen.Add(property, new RangeMap<bool>());
            }

            AssignOnce(map, seen[property], record, RangeOf(record), record.Fields.Count == 3 ? record.Fields[2] : Yes);
        }

        for (int i = document.Missing.Count - 1; i >= 0; i--)
        {
            UcdMissingLine missing = document.Missing[i];
            if (missing.Values.Count != 2)
            {
                throw new UcdFormatException(missing.LineNumber, "an @missing line of a multi-property file needs a property name and a value");
            }

            if (!maps.TryGetValue(missing.Values[0], out RangeMap<string>? map))
            {
                map = new RangeMap<string>();
                maps.Add(missing.Values[0], map);
            }

            map.FillGaps(missing.Range.First, missing.Range.Last, missing.Values[1]);
        }

        foreach (RangeMap<string> map in maps.Values)
        {
            map.Compact();
        }

        return maps;
    }

    /// <summary>Parses <see cref="ParseNamedProperties(UcdDocument)"/> from text.</summary>
    /// <param name="text">File content.</param>
    /// <returns>The maps.</returns>
    public static SortedDictionary<string, RangeMap<string>> ParseNamedProperties(string text)
    {
        return ParseNamedProperties(UcdReader.Read(text));
    }

    /// <summary>Parses BidiMirroring.txt ("0028; 0029 # comment").</summary>
    /// <param name="document">The document.</param>
    /// <returns>Bidi_Mirroring_Glyph by code point.</returns>
    /// <exception cref="UcdFormatException">A line is malformed or repeats a code point.</exception>
    public static SortedDictionary<int, int> ParseBidiMirroring(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        SortedDictionary<int, int> result = [];
        foreach (UcdRawRecord record in document.Records)
        {
            RequireFields(record, 2, 2);
            int codePoint = SingleCodePoint(record, record.Fields[0]);
            if (!result.TryAdd(codePoint, SingleCodePoint(record, record.Fields[1])))
            {
                throw new UcdFormatException(record.LineNumber, string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} is listed twice"));
            }
        }

        return result;
    }

    /// <summary>Parses BidiBrackets.txt ("0028; 0029; o # comment").</summary>
    /// <param name="document">The document.</param>
    /// <returns>The bracket pairs by code point.</returns>
    /// <exception cref="UcdFormatException">A line is malformed or repeats a code point.</exception>
    public static SortedDictionary<int, BidiBracket> ParseBidiBrackets(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        SortedDictionary<int, BidiBracket> result = [];
        foreach (UcdRawRecord record in document.Records)
        {
            RequireFields(record, 3, 3);
            int codePoint = SingleCodePoint(record, record.Fields[0]);
            int pair = SingleCodePoint(record, record.Fields[1]);
            if (record.Fields[2] is not ("o" or "c"))
            {
                throw new UcdFormatException(record.LineNumber, $"'{record.Fields[2]}' is not a Bidi_Paired_Bracket_Type ('o' or 'c')");
            }

            if (!result.TryAdd(codePoint, new BidiBracket(pair, record.Fields[2][0])))
            {
                throw new UcdFormatException(record.LineNumber, string.Create(CultureInfo.InvariantCulture, $"U+{codePoint:X4} is listed twice"));
            }
        }

        return result;
    }

    /// <summary>Parses SpecialCasing.txt ("code; lower; title; upper; [condition;] # comment"); an empty mapping field is the empty sequence.</summary>
    /// <param name="document">The document.</param>
    /// <returns>The entries in file order.</returns>
    /// <exception cref="UcdFormatException">A line is malformed.</exception>
    public static List<SpecialCasingEntry> ParseSpecialCasing(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        List<SpecialCasingEntry> result = [];
        foreach (UcdRawRecord record in document.Records)
        {
            // Lines end with a semicolon before the comment, so the last field is empty.
            IReadOnlyList<string> fields = record.Fields.Count > 0 && record.Fields[^1].Length == 0 ? [.. record.Fields.Take(record.Fields.Count - 1)] : record.Fields;
            if (fields.Count is < 4 or > 5)
            {
                throw new UcdFormatException(record.LineNumber, string.Create(CultureInfo.InvariantCulture, $"SpecialCasing.txt lines have 4 or 5 fields, found {fields.Count}"));
            }

            result.Add(new SpecialCasingEntry(
                SingleCodePoint(record, fields[0]),
                ParseSequence(record.LineNumber, fields[1], allowEmpty: true),
                ParseSequence(record.LineNumber, fields[2], allowEmpty: true),
                ParseSequence(record.LineNumber, fields[3], allowEmpty: true),
                fields.Count == 5 && fields[4].Length > 0 ? fields[4] : null));
        }

        return result;
    }

    /// <summary>Parses CaseFolding.txt ("code; status; mapping; # name").</summary>
    /// <param name="document">The document.</param>
    /// <returns>The entries in file order.</returns>
    /// <exception cref="UcdFormatException">A line is malformed.</exception>
    public static List<CaseFoldingEntry> ParseCaseFolding(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        List<CaseFoldingEntry> result = [];
        foreach (UcdRawRecord record in document.Records)
        {
            // Lines end with a semicolon before the comment, so the last field is empty.
            IReadOnlyList<string> fields = record.Fields.Count > 0 && record.Fields[^1].Length == 0 ? [.. record.Fields.Take(record.Fields.Count - 1)] : record.Fields;
            if (fields.Count != 3 || fields[1].Length != 1 || !"CFST".Contains(fields[1][0]))
            {
                throw new UcdFormatException(record.LineNumber, "CaseFolding.txt lines are 'code; C, F, S or T; mapping;'");
            }

            result.Add(new CaseFoldingEntry(SingleCodePoint(record, fields[0]), fields[1][0], ParseSequence(record.LineNumber, fields[2], allowEmpty: false)));
        }

        return result;
    }

    /// <summary>Parses an emoji sequence file such as emoji-zwj-sequences.txt ("1F468 200D 1F469 ; RGI_Emoji_ZWJ_Sequence ; description # comment").</summary>
    /// <param name="document">The document.</param>
    /// <returns>The sequences in file order. A range in the first field (as in emoji-sequences.txt) yields one single-code-point sequence per code point.</returns>
    /// <exception cref="UcdFormatException">A line is malformed.</exception>
    public static List<EmojiSequence> ParseEmojiSequences(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        List<EmojiSequence> result = [];
        foreach (UcdRawRecord record in document.Records)
        {
            if (record.Fields.Count < 2 || record.Fields[1].Length == 0)
            {
                throw new UcdFormatException(record.LineNumber, "an emoji sequence line needs a sequence and a type");
            }

            string description = record.Fields.Count > 2 ? string.Join("; ", record.Fields.Skip(2)) : string.Empty;
            if (record.Fields[0].Contains("..", StringComparison.Ordinal))
            {
                CodePointRange range = RangeOf(record);
                for (int codePoint = range.First; codePoint <= range.Last; codePoint++)
                {
                    result.Add(new EmojiSequence([codePoint], record.Fields[1], description));
                }
            }
            else
            {
                result.Add(new EmojiSequence(ParseSequence(record.LineNumber, record.Fields[0], allowEmpty: false), record.Fields[1], description));
            }
        }

        return result;
    }

    /// <summary>Parses PropertyValueAliases.txt ("sc ; Latn ; Latin").</summary>
    /// <param name="document">The document.</param>
    /// <returns>The aliases.</returns>
    /// <exception cref="UcdFormatException">A line has fewer than three fields.</exception>
    public static PropertyValueAliases ParsePropertyValueAliases(UcdDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        PropertyValueAliases aliases = new();
        foreach (UcdRawRecord record in document.Records)
        {
            if (record.Fields.Count < 3 || record.Fields.Any(f => f.Length == 0))
            {
                throw new UcdFormatException(record.LineNumber, "a property value alias line needs a property and at least two names");
            }

            aliases.Add(new PropertyValueAlias(record.Fields[0], [.. record.Fields.Skip(1)]));
        }

        return aliases;
    }

    /// <summary>Parses a space-separated list of code points ("0053 0053").</summary>
    /// <param name="lineNumber">Line number for error messages.</param>
    /// <param name="field">The field.</param>
    /// <param name="allowEmpty">Whether an empty field is the empty sequence.</param>
    /// <returns>The code points.</returns>
    /// <exception cref="UcdFormatException">An item is not a code point, or the field is empty and <paramref name="allowEmpty"/> is false.</exception>
    public static int[] ParseSequence(int lineNumber, string field, bool allowEmpty)
    {
        ArgumentNullException.ThrowIfNull(field);
        string[] items = field.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (items.Length == 0 && !allowEmpty)
        {
            throw new UcdFormatException(lineNumber, "a code point sequence is empty");
        }

        int[] result = new int[items.Length];
        for (int i = 0; i < items.Length; i++)
        {
            if (!CodePointRange.TryParseCodePoint(items[i], out result[i]))
            {
                throw new UcdFormatException(lineNumber, $"'{items[i]}' is not a code point");
            }
        }

        return result;
    }

    private static UnicodeDecomposition ParseDecomposition(string field, int lineNumber)
    {
        string? tag = null;
        string mapping = field;
        if (field[0] == '<')
        {
            int end = field.IndexOf('>', StringComparison.Ordinal);
            if (end < 2)
            {
                throw new UcdFormatException(lineNumber, $"'{field}' is not a decomposition mapping");
            }

            tag = field[1..end];
            mapping = field[(end + 1)..];
        }

        return new UnicodeDecomposition(tag, ParseSequence(lineNumber, mapping, allowEmpty: false));
    }

    private static void AddCaseMapping(SortedDictionary<int, int> target, int codePoint, string field, int lineNumber)
    {
        if (field.Length == 0)
        {
            return;
        }

        if (!CodePointRange.TryParseCodePoint(field, out int mapped))
        {
            throw new UcdFormatException(lineNumber, $"'{field}' is not a case mapping");
        }

        target.Add(codePoint, mapped);
    }

    private static void RequireFields(UcdRawRecord record, int minimum, int maximum, bool allowEmptyLast = false)
    {
        if (record.Fields.Count < minimum || record.Fields.Count > maximum)
        {
            string expected = minimum == maximum ? minimum.ToString(CultureInfo.InvariantCulture) : string.Create(CultureInfo.InvariantCulture, $"{minimum} to {maximum}");
            throw new UcdFormatException(record.LineNumber, string.Create(CultureInfo.InvariantCulture, $"expected {expected} fields, found {record.Fields.Count}"));
        }

        for (int i = 1; i < record.Fields.Count; i++)
        {
            if (record.Fields[i].Length == 0 && !(allowEmptyLast && i == record.Fields.Count - 1))
            {
                throw new UcdFormatException(record.LineNumber, "a field is empty");
            }
        }
    }

    private static CodePointRange RangeOf(UcdRawRecord record)
    {
        if (!CodePointRange.TryParse(record.Fields[0], out CodePointRange range))
        {
            throw new UcdFormatException(record.LineNumber, $"'{record.Fields[0]}' is not a code point or code point range");
        }

        return range;
    }

    private static int SingleCodePoint(UcdRawRecord record, string field)
    {
        if (!CodePointRange.TryParseCodePoint(field, out int codePoint))
        {
            throw new UcdFormatException(record.LineNumber, $"'{field}' is not a code point");
        }

        return codePoint;
    }

    private static void AssignOnce(RangeMap<string> map, RangeMap<bool> seen, UcdRawRecord record, CodePointRange range, string value)
    {
        if (seen.Overlaps(range.First, range.Last))
        {
            throw new UcdFormatException(record.LineNumber, string.Create(CultureInfo.InvariantCulture, $"{range.First:X4}..{range.Last:X4} overlaps an earlier line"));
        }

        seen.Assign(range.First, range.Last, true);
        map.Assign(range.First, range.Last, value);
    }
}
