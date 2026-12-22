// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace PowerSharp.Formats;

/// <summary>
/// What kind of source an import read (spec 31 section 3.3.1, open question 15): the value that <see cref="ImportReport.Source"/>
/// carries, and the token that the report writes to JSON.
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter<ImportSourceKind>))]
public enum ImportSourceKind
{
    /// <summary>A PDF file. The JSON token is <c>pdf</c>.</summary>
    [JsonStringEnumMemberName("pdf")]
    Pdf = 0,

    /// <summary>An HTML document or fragment. The JSON token is <c>html</c>.</summary>
    [JsonStringEnumMemberName("html")]
    Html = 1,

    /// <summary>A workbook (XLSX, XLSM, XLTX or XLTM). The JSON token is <c>workbook</c>.</summary>
    [JsonStringEnumMemberName("workbook")]
    Workbook = 2,

    /// <summary>A delimited text file (CSV or TSV). The JSON token is <c>csv</c>.</summary>
    [JsonStringEnumMemberName("csv")]
    Csv = 3,
}

/// <summary>
/// The report that every import entry point returns (spec 31 section 3.3.1, FR-IMP-006): what was created per unit, which fonts were
/// substituted, and how often each diagnostic code was raised.
/// </summary>
/// <remarks>
/// <para>
/// The report is a value. The constructor and the <see langword="init"/> accessors copy the lists, so the report does not change when the
/// caller changes the list that it passed, and they order <see cref="DiagnosticCounts"/> by the ordinal order of the code text, so
/// that equal reports enumerate and serialize identically (FR-IMP-005). The order of <see cref="Units"/> and
/// <see cref="FontSubstitutions"/> is the order that the importer gave them, which is the painting order of the source.
/// </para>
/// <para>
/// The report names its source by kind only. It holds no file path, user name or URI (FR-IMP-504); the content hash of the source goes
/// into the provenance tags, not into the report. <see cref="ToJson"/> and <see cref="FromJson"/> use its source-generated JSON contract.
/// Record equality compares the lists by reference.
/// </para>
/// </remarks>
/// <param name="Source">The kind of the source.</param>
/// <param name="Units">One entry per page, range or chart that was imported, in import order.</param>
/// <param name="FontSubstitutions">The fonts that were replaced, one entry per font.</param>
/// <param name="DiagnosticCounts">The number of diagnostics per code, for example <c>PS3109</c>, over the whole import.</param>
public sealed record ImportReport(
    ImportSourceKind Source,
    IReadOnlyList<ImportedUnitReport> Units,
    IReadOnlyList<FontSubstitution> FontSubstitutions,
    IReadOnlyDictionary<string, int> DiagnosticCounts)
{
    private readonly IReadOnlyList<ImportedUnitReport> _units = CopyList(Units, nameof(Units));
    private readonly IReadOnlyList<FontSubstitution> _fontSubstitutions = CopyList(FontSubstitutions, nameof(FontSubstitutions));
    private readonly IReadOnlyDictionary<string, int> _diagnosticCounts = CopyCounts(DiagnosticCounts, nameof(DiagnosticCounts));
    private readonly IReadOnlyList<string> _overriddenPermissions = [];

    /// <summary>Gets one entry per page, range or chart that was imported, in import order.</summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>, or has a <see langword="null"/> element.</exception>
    public IReadOnlyList<ImportedUnitReport> Units
    {
        get => _units;
        init => _units = CopyList(value, nameof(Units));
    }

    /// <summary>Gets the fonts that were replaced, one entry per font.</summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>, or has a <see langword="null"/> element.</exception>
    public IReadOnlyList<FontSubstitution> FontSubstitutions
    {
        get => _fontSubstitutions;
        init => _fontSubstitutions = CopyList(value, nameof(FontSubstitutions));
    }

    /// <summary>
    /// Gets the number of diagnostics per code over the whole import, in ordinal order of the code. A code that was not raised has no
    /// entry.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>, or has a <see langword="null"/> key.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The value being set has a negative count.</exception>
    public IReadOnlyDictionary<string, int> DiagnosticCounts
    {
        get => _diagnosticCounts;
        init => _diagnosticCounts = CopyCounts(value, nameof(DiagnosticCounts));
    }

    /// <summary>
    /// Gets the permissions of the source that denied the import and that the caller overrode (FR-IMP-088): <c>copy</c> and <c>print</c>
    /// for a PDF file. Empty when nothing was overridden.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value being set is <see langword="null"/>, or has a <see langword="null"/> element.</exception>
    [JsonRequired]
    public IReadOnlyList<string> OverriddenPermissions
    {
        get => _overriddenPermissions;
        init => _overriddenPermissions = CopyList(value, nameof(OverriddenPermissions));
    }

    /// <summary>
    /// Writes the report as JSON with the source-generated contract (FR-IMP-006): camelCase keys in the order of the record, every key
    /// present, the source kind as its lower-case token, an element ref as its canonical string, the diagnostic counts ordered by code. The
    /// text has no insignificant white space and is the same for equal reports.
    /// </summary>
    /// <returns>The JSON text.</returns>
    public string ToJson()
    {
        return JsonSerializer.Serialize(this, ImportJsonContext.Default.ImportReport);
    }

    /// <summary>Reads a report that <see cref="ToJson"/> wrote.</summary>
    /// <param name="json">The JSON text.</param>
    /// <returns>The report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="json"/> is <see langword="null"/>.</exception>
    /// <exception cref="JsonException">The text is not a report: invalid JSON, a missing key, an unknown source kind, or a value that is not valid for its member.</exception>
    public static ImportReport FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            return JsonSerializer.Deserialize(json, ImportJsonContext.Default.ImportReport)
                ?? throw new JsonException("The JSON text is null, not an import report.");
        }
        catch (ArgumentException ex)
        {
            // A value that the constructor rejects, such as a negative count.
            throw new JsonException("The JSON text is not a valid import report: " + ex.Message, ex);
        }
    }
    private static ReadOnlyCollection<T> CopyList<T>(IReadOnlyList<T> source, string name)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(source, name);
        var copy = new T[source.Count];
        for (int i = 0; i < copy.Length; i++)
        {
            copy[i] = source[i] ?? throw new ArgumentNullException(name, "The list has a null element.");
        }

        return Array.AsReadOnly(copy);
    }

    private static ReadOnlyDictionary<string, int> CopyCounts(IReadOnlyDictionary<string, int> source, string name)
    {
        ArgumentNullException.ThrowIfNull(source, name);
        var sorted = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, int> pair in source)
        {
            ArgumentNullException.ThrowIfNull(pair.Key, name);
            ArgumentOutOfRangeException.ThrowIfNegative(pair.Value, name);
            sorted[pair.Key] = pair.Value;
        }

        return new ReadOnlyDictionary<string, int>(sorted);
    }
}
