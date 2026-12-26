// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

namespace PowerSharp.Formats;

/// <summary>
/// Where imported content came from, as the provenance tags of a slide or shape record it (spec 31 FR-IMP-007, FR-IMP-504): the kind of
/// the source, the SHA-256 of its bytes, the page, range or chart that was read, and the version of the importer.
/// </summary>
/// <remarks>
/// <para>
/// The value holds no file path, file name, user name or URI. The source is named by its SHA-256 only; the page is a number; the
/// range, the chart and the importer version are short texts that the constructor refuses when they could carry a path or a URI
/// (FR-IMP-504). The members cannot be changed after construction, so every value that exists has passed those checks.
/// </para>
/// </remarks>
public sealed record ImportProvenance
{
    /// <summary>The longest range or chart text that a provenance can hold, in UTF-16 code units.</summary>
    public const int MaxTextLength = 255;

    /// <summary>The longest importer version that a provenance can hold, in UTF-16 code units.</summary>
    internal const int MaxVersionLength = 64;

    /// <summary>The length of a SHA-256 as hexadecimal digits.</summary>
    internal const int Sha256Length = 64;

    /// <summary>Initializes a provenance.</summary>
    /// <param name="kind">The kind of the source.</param>
    /// <param name="sourceSha256">The SHA-256 of the source bytes as 64 hexadecimal digits; upper-case digits are kept as lower case.</param>
    /// <param name="importerVersion">The version of the importer that created the content: letters, digits and <c>. - + _</c>, at most 64 characters.</param>
    /// <param name="page">The one-based page of a PDF source that the content came from, or <see langword="null"/> when it is not a page.</param>
    /// <param name="range">The range of a workbook source, such as <c>Sheet1!A1:D10</c>, or <see langword="null"/>.</param>
    /// <param name="chart">The name or number of the chart of a workbook source, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind, or <paramref name="page"/> is less than one.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="sourceSha256"/> or <paramref name="importerVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="sourceSha256"/> is not 64 hexadecimal digits, <paramref name="importerVersion"/> is empty, too long or has other characters
    /// than those listed, or <paramref name="range"/> or <paramref name="chart"/> is empty, longer than <see cref="MaxTextLength"/>, has a control
    /// character, a slash or backslash, or the text <c>://</c> (a path or URI would not be allowed, FR-IMP-504).
    /// </exception>
    public ImportProvenance(
        ImportSourceKind kind,
        string sourceSha256,
        string importerVersion,
        int? page = null,
        string? range = null,
        string? chart = null)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of the source is not one of the import source kinds.");
        }

        ArgumentNullException.ThrowIfNull(sourceSha256);
        ArgumentNullException.ThrowIfNull(importerVersion);
        if (!TryNormalizeSha256(sourceSha256, out string? hash))
        {
            throw new ArgumentException(
                "The source must be named by its SHA-256, 64 hexadecimal digits; a file name or a path is never stored (FR-IMP-504).",
                nameof(sourceSha256));
        }

        if (!IsValidVersion(importerVersion))
        {
            throw new ArgumentException(
                "The importer version must have 1 to 64 letters, digits or the characters '.', '-', '+' and '_'.",
                nameof(importerVersion));
        }

        if (page is < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(page), page, "A page number is one-based.");
        }

        if (range is not null && !IsValidText(range))
        {
            throw new ArgumentException(
                "The range must have 1 to 255 characters and no control character, slash, backslash or '://'; a path or URI is never stored (FR-IMP-504).",
                nameof(range));
        }

        if (chart is not null && !IsValidText(chart))
        {
            throw new ArgumentException(
                "The chart must have 1 to 255 characters and no control character, slash, backslash or '://'; a path or URI is never stored (FR-IMP-504).",
                nameof(chart));
        }

        Kind = kind;
        SourceSha256 = hash;
        ImporterVersion = importerVersion;
        Page = page;
        Range = range;
        Chart = chart;
    }

    /// <summary>Gets the kind of the source.</summary>
    public ImportSourceKind Kind { get; }

    /// <summary>Gets the SHA-256 of the source bytes as 64 lower-case hexadecimal digits.</summary>
    public string SourceSha256 { get; }

    /// <summary>Gets the version of the importer that created the content.</summary>
    public string ImporterVersion { get; }

    /// <summary>Gets the one-based page of the source that the content came from, or <see langword="null"/>.</summary>
    public int? Page { get; }

    /// <summary>Gets the range of the source that the content came from, or <see langword="null"/>.</summary>
    public string? Range { get; }

    /// <summary>Gets the name or number of the chart that the content came from, or <see langword="null"/>.</summary>
    public string? Chart { get; }

    /// <summary>Makes a provenance for content that was read from <paramref name="source"/>.</summary>
    /// <param name="kind">The kind of the source.</param>
    /// <param name="source">The source; only its SHA-256 is used.</param>
    /// <param name="importerVersion">The version of the importer.</param>
    /// <param name="page">The one-based page, or <see langword="null"/>.</param>
    /// <param name="range">The range, or <see langword="null"/>.</param>
    /// <param name="chart">The chart, or <see langword="null"/>.</param>
    /// <returns>The provenance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="importerVersion"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a defined kind, or <paramref name="page"/> is less than one.</exception>
    /// <exception cref="ArgumentException">The version, range or chart is not valid; see the constructor.</exception>
    public static ImportProvenance FromSource(
        ImportSourceKind kind,
        ImportSource source,
        string importerVersion,
        int? page = null,
        string? range = null,
        string? chart = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new ImportProvenance(kind, source.Sha256, importerVersion, page, range, chart);
    }

    internal static bool TryNormalizeSha256(string text, [NotNullWhen(true)] out string? hash)
    {
        hash = null;
        if (text.Length != Sha256Length)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!char.IsAsciiHexDigit(c))
            {
                return false;
            }
        }

        hash = text.ToLowerInvariant();
        return true;
    }

    internal static bool IsValidVersion(string text)
    {
        if (text.Length is 0 or > MaxVersionLength)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool IsValidText(string text)
    {
        if (text.Length is 0 or > MaxTextLength)
        {
            return false;
        }

        foreach (char c in text)
        {
            if (char.IsControl(c) || c is '/' or '\\')
            {
                return false;
            }
        }

        return !text.Contains("://", StringComparison.Ordinal);
    }
}

/// <summary>
/// Writes, reads and removes the provenance tags <c>PowerSharp.Import.*</c> of a slide or a shape (spec 31 FR-IMP-007, FR-IMP-504): the
/// record that tells refresh, lint and agents where imported content came from.
/// </summary>
/// <remarks>
/// <para>
/// The tags live in the <see cref="CustomData.Tags"/> of the owner, so they travel through <c>p:custDataLst</c> and the tags part
/// (SR-IMP-021). The helpers take the <see cref="CustomData"/> of the owner, which every page kind has as <c>SlideBase.CustomData</c> and
/// which shapes get with chapter 09. The names are <c>PowerSharp.Import.Kind</c> (<c>pdf</c>, <c>html</c>, <c>workbook</c> or <c>csv</c>,
/// the tokens of <see cref="ImportSourceKind"/> in the import report), <c>.Source</c> (the SHA-256 as 64 lower-case digits), <c>.Page</c>,
/// <c>.Range</c>, <c>.Chart</c> and <c>.ImporterVersion</c>; <c>.Page</c>, <c>.Range</c> and <c>.Chart</c> are written only when they have a value.
/// A value never holds a path, a file name, a user name or a URI: the source is identified by its hash alone (FR-IMP-504).
/// </para>
/// <para>
/// Nothing is written when provenance is off (FR-IMP-007): <see cref="Write"/> takes the <c>RecordProvenance</c> option of the import and
/// returns without touching the owner when it is <see langword="false"/>. The helpers do not read the clock or the machine, so the same
/// import writes the same tags.
/// </para>
/// </remarks>
public static class ProvenanceTags
{
    /// <summary>The prefix of every provenance tag name, <c>PowerSharp.Import.</c>.</summary>
    public const string NamePrefix = "PowerSharp.Import.";

    // The names are static readonly, not const: the compliance scan refuses a public const whose name has a version word (FR-CMP-006),
    // and one rule for all six keeps them alike.

    /// <summary>The name of the tag that holds the kind of the source.</summary>
    public static readonly string KindName = NamePrefix + "Kind";

    /// <summary>The name of the tag that holds the SHA-256 of the source bytes.</summary>
    public static readonly string SourceName = NamePrefix + "Source";

    /// <summary>The name of the tag that holds the page number.</summary>
    public static readonly string PageName = NamePrefix + "Page";

    /// <summary>The name of the tag that holds the range.</summary>
    public static readonly string RangeName = NamePrefix + "Range";

    /// <summary>The name of the tag that holds the chart.</summary>
    public static readonly string ChartName = NamePrefix + "Chart";

    /// <summary>The name of the tag that holds the importer version.</summary>
    public static readonly string ImporterVersionName = NamePrefix + "ImporterVersion";

    // The families that stand for fonts that the source did not have, on a slide of an import. The lint rule PSL3106 reads it.
    internal static readonly string SubstitutedFontsName = NamePrefix + "SubstitutedFonts";

    private const char FontSeparator = ';';

    /// <summary>
    /// Writes the provenance tags of <paramref name="provenance"/>, when provenance is on. Tags of an earlier import that
    /// <paramref name="provenance"/> does not set, such as a page, are removed, so that the tags always describe one import; tags that
    /// already have the value are left alone and record no change.
    /// </summary>
    /// <param name="data">The customer data of the slide or shape.</param>
    /// <param name="provenance">The provenance to record.</param>
    /// <param name="recordProvenance">The <c>RecordProvenance</c> option of the import; <see langword="false"/> writes nothing.</param>
    /// <returns><see langword="true"/> when the tags were written; <see langword="false"/> when <paramref name="recordProvenance"/> is off.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> or <paramref name="provenance"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">
    /// The owner already holds the most tags it may; the tags written before the limit was reached stay.
    /// </exception>
    public static bool Write(CustomData data, ImportProvenance provenance, bool recordProvenance)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(provenance);
        if (!recordProvenance)
        {
            return false;
        }

        TagCollection tags = data.Tags;
        string? page = provenance.Page?.ToString(CultureInfo.InvariantCulture);

        // Stale tags of an earlier import go first, so that a limit failure cannot leave them beside the new ones.
        RemoveUnless(tags, PageName, page is not null);
        RemoveUnless(tags, RangeName, provenance.Range is not null);
        RemoveUnless(tags, ChartName, provenance.Chart is not null);

        tags[KindName] = KindToken(provenance.Kind);
        tags[SourceName] = provenance.SourceSha256;
        if (page is not null)
        {
            tags[PageName] = page;
        }

        if (provenance.Range is not null)
        {
            tags[RangeName] = provenance.Range;
        }

        if (provenance.Chart is not null)
        {
            tags[ChartName] = provenance.Chart;
        }

        tags[ImporterVersionName] = provenance.ImporterVersion;
        return true;
    }

    /// <summary>
    /// Reads the provenance tags of an owner. A file may hold tags that somebody else wrote, so the values are checked as the
    /// <see cref="ImportProvenance"/> constructor does: a tag that is missing or not valid in <c>Kind</c>, <c>Source</c> or
    /// <c>ImporterVersion</c> means the owner has no provenance, and a <c>Page</c>, <c>Range</c> or <c>Chart</c> that is not valid is read as absent.
    /// </summary>
    /// <param name="data">The customer data of the slide or shape.</param>
    /// <param name="provenance">The provenance, or <see langword="null"/> when the owner has none.</param>
    /// <returns><see langword="true"/> when the owner has a valid provenance.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    public static bool TryRead(CustomData data, [NotNullWhen(true)] out ImportProvenance? provenance)
    {
        ArgumentNullException.ThrowIfNull(data);
        provenance = null;
        TagCollection tags = data.Tags;
        if (!tags.TryGetValue(KindName, out string? kindText)
            || !TryParseKind(kindText, out ImportSourceKind kind)
            || !tags.TryGetValue(SourceName, out string? source)
            || !ImportProvenance.TryNormalizeSha256(source, out string? hash)
            || !tags.TryGetValue(ImporterVersionName, out string? version)
            || !ImportProvenance.IsValidVersion(version))
        {
            return false;
        }

        int? page = null;
        if (tags.TryGetValue(PageName, out string? pageText)
            && int.TryParse(pageText, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number >= 1)
        {
            page = number;
        }

        string? range = ValidTextOrNull(tags, RangeName);
        string? chart = ValidTextOrNull(tags, ChartName);
        provenance = new ImportProvenance(kind, hash, version, page, range, chart);
        return true;
    }

    /// <summary>Tells whether the owner has any tag whose name starts with <see cref="NamePrefix"/>, valid or not.</summary>
    /// <param name="data">The customer data of the slide or shape.</param>
    /// <returns><see langword="true"/> when there is one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    public static bool HasAny(CustomData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        foreach (Tag tag in data.Tags)
        {
            if (IsProvenanceName(tag.Name))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Removes every tag whose name starts with <see cref="NamePrefix"/>, compared ignoring case; other tags keep their order.</summary>
    /// <param name="data">The customer data of the slide or shape.</param>
    /// <returns>The number of tags that were removed; zero when the owner had none, which records no change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    public static int Remove(CustomData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        TagCollection tags = data.Tags;
        int removed = 0;
        for (int i = tags.Count - 1; i >= 0; i--)
        {
            if (IsProvenanceName(tags[i].Name))
            {
                tags.RemoveAt(i);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>Records on a slide which families stand for other fonts in its text.</summary>
    /// <param name="data">The customer data of the slide.</param>
    /// <param name="families">The families, in the order in which they are written.</param>
    internal static void WriteSubstitutedFonts(CustomData data, IEnumerable<string> families)
    {
        string text = string.Join(FontSeparator, families.Where(static family => family.Length > 0 && !family.Contains(FontSeparator, StringComparison.Ordinal)));
        if (ImportProvenance.IsValidText(text))
        {
            data.Tags[SubstitutedFontsName] = text;
        }
    }

    /// <summary>Reads what <see cref="WriteSubstitutedFonts"/> wrote.</summary>
    /// <param name="data">The customer data of the slide.</param>
    /// <returns>The families, compared ignoring case; empty when there are none.</returns>
    internal static HashSet<string> ReadSubstitutedFonts(CustomData data)
    {
        return data.Tags.TryGetValue(SubstitutedFontsName, out string? text)
            ? new HashSet<string>(text.Split(FontSeparator, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase)
            : [];
    }

    private static bool IsProvenanceName(string name)
    {
        return name.StartsWith(NamePrefix, StringComparison.OrdinalIgnoreCase);
    }

    private static void RemoveUnless(TagCollection tags, string name, bool keep)
    {
        if (!keep)
        {
            _ = tags.Remove(name);
        }
    }

    private static string? ValidTextOrNull(TagCollection tags, string name)
    {
        return tags.TryGetValue(name, out string? text) && ImportProvenance.IsValidText(text) ? text : null;
    }

    internal static string KindToken(ImportSourceKind kind)
    {
        return kind switch
        {
            ImportSourceKind.Pdf => "pdf",
            ImportSourceKind.Html => "html",
            ImportSourceKind.Workbook => "workbook",
            ImportSourceKind.Csv => "csv",
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind of the source is not one of the import source kinds."),
        };
    }

    private static bool TryParseKind(string token, out ImportSourceKind kind)
    {
        switch (token)
        {
            case "pdf":
                kind = ImportSourceKind.Pdf;
                return true;
            case "html":
                kind = ImportSourceKind.Html;
                return true;
            case "workbook":
                kind = ImportSourceKind.Workbook;
                return true;
            case "csv":
                kind = ImportSourceKind.Csv;
                return true;
            default:
                kind = default;
                return false;
        }
    }
}
