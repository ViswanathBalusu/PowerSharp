// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Reflection;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Metadata;

/// <summary>
/// The metadata values that the export options set explicitly (spec 27 section 3.4, <c>PdfMetadataOptions</c>). A <see langword="null"/> value
/// means "take it from the document properties"; an empty string is an explicit choice to write nothing for that key.
/// </summary>
/// <remarks>This internal record stands in for the public options type until S27.03 adds it; its fields are the ones the information dictionary uses.</remarks>
internal sealed record PdfInfoOverrides
{
    /// <summary>Gets the title, or <see langword="null"/> to use the document's.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the author, or <see langword="null"/> to use the document's.</summary>
    public string? Author { get; init; }

    /// <summary>Gets the subject, or <see langword="null"/> to use the document's.</summary>
    public string? Subject { get; init; }

    /// <summary>Gets the keywords, or <see langword="null"/> to use the document's.</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the creating application, or <see langword="null"/> to use the application name of the extended properties.</summary>
    public string? Creator { get; init; }

    /// <summary>Gets the producing software, or <see langword="null"/> to use <see cref="InfoDictionaryWriter.DefaultProducer"/>.</summary>
    public string? Producer { get; init; }

    /// <summary>Gets the creation date, or <see langword="null"/> to use the document's.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Gets the modification date, or <see langword="null"/> to use the document's.</summary>
    public DateTimeOffset? Modified { get; init; }
}

/// <summary>
/// The core and extended document properties that feed the information dictionary (spec 27 SR-PDF-004; spec 07): <c>dc:title</c>,
/// <c>dc:creator</c>, <c>dc:subject</c>, <c>cp:keywords</c>, the application name, <c>dcterms:created</c> and <c>dcterms:modified</c>.
/// </summary>
internal sealed record PdfDocumentPropertyValues
{
    /// <summary>Gets <c>dc:title</c>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets <c>dc:creator</c>.</summary>
    public string? Creator { get; init; }

    /// <summary>Gets <c>dc:subject</c>.</summary>
    public string? Subject { get; init; }

    /// <summary>Gets <c>cp:keywords</c>.</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the application name of the extended properties.</summary>
    public string? Application { get; init; }

    /// <summary>Gets <c>dcterms:created</c>.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>Gets <c>dcterms:modified</c>.</summary>
    public DateTimeOffset? Modified { get; init; }
}

/// <summary>An additional key of the information dictionary, the form in which a custom document property is written (spec 27 FR-PDF-278).</summary>
/// <param name="Key">The key; not one of the standard keys (<see cref="InfoDictionaryWriter.IsStandardKey"/>), at most 127 UTF-8 bytes.</param>
/// <param name="Value">The value, written as a text string; not empty.</param>
internal sealed record PdfInfoEntry(string Key, string Value);

/// <summary>Which keys of the information dictionary a file may carry (spec 27 FR-PDF-271).</summary>
internal enum PdfInformationKeys
{
    /// <summary>PDF 1.x: every key that has a value, the standard keys and the additional ones.</summary>
    All = 0,

    /// <summary>PDF 2.0: only <c>/CreationDate</c> and <c>/ModDate</c>; ISO 32000-2 deprecates the other keys and XMP carries them.</summary>
    DatesOnly = 1,

    /// <summary>PDF/A-4: at most <c>/ModDate</c>.</summary>
    ModificationDateOnly = 2,
}

/// <summary>
/// The resolved content of the information dictionary: the value of each key, or <see langword="null"/> when the key is left out. Strings
/// are never empty and dates are exactly the ones the options or the properties supplied.
/// </summary>
internal sealed record PdfInformation
{
    /// <summary>Gets the <c>/Title</c>.</summary>
    public string? Title { get; init; }

    /// <summary>Gets the <c>/Author</c>.</summary>
    public string? Author { get; init; }

    /// <summary>Gets the <c>/Subject</c>.</summary>
    public string? Subject { get; init; }

    /// <summary>Gets the <c>/Keywords</c>.</summary>
    public string? Keywords { get; init; }

    /// <summary>Gets the <c>/Creator</c>.</summary>
    public string? Creator { get; init; }

    /// <summary>Gets the <c>/Producer</c>.</summary>
    public string? Producer { get; init; }

    /// <summary>Gets the <c>/CreationDate</c>.</summary>
    public DateTimeOffset? CreationDate { get; init; }

    /// <summary>Gets the <c>/ModDate</c>.</summary>
    public DateTimeOffset? ModificationDate { get; init; }

    /// <summary>Gets the additional keys, written after the standard ones in the order given (custom document properties, FR-PDF-278).</summary>
    public IReadOnlyList<PdfInfoEntry> CustomEntries { get; init; } = [];

    /// <summary>Gets a value that tells whether no key would be written, so that no information dictionary is needed.</summary>
    public bool IsEmpty =>
        string.IsNullOrEmpty(Title) && string.IsNullOrEmpty(Author) && string.IsNullOrEmpty(Subject) && string.IsNullOrEmpty(Keywords)
        && string.IsNullOrEmpty(Creator) && string.IsNullOrEmpty(Producer) && CreationDate is null && ModificationDate is null
        && CustomEntries.Count == 0;
}

/// <summary>
/// Resolves and writes the document information dictionary of a PDF 1.x file (ISO 32000-2 section 14.3.3, spec 27 FR-PDF-270, FR-PDF-275,
/// FR-PDF-276, SR-PDF-004): <c>/Title</c>, <c>/Author</c>, <c>/Subject</c>, <c>/Keywords</c>, <c>/Creator</c>, <c>/Producer</c>,
/// <c>/CreationDate</c> and <c>/ModDate</c>, in that order, each only when it has a value.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 deprecates every key of the dictionary except the two dates; PDF 2.0 files carry the rest in XMP. The keys that a file may
/// carry are chosen with <see cref="PdfInformationKeys"/> (<see cref="KeysFor"/>, <see cref="Restrict"/>, FR-PDF-271): everything for
/// PDF 1.x, only the dates for PDF 2.0 and at most <c>/ModDate</c> for PDF/A-4. Within that choice this writer writes whatever
/// <see cref="PdfInformation"/> holds, with the date spelling that the caller names.
/// </para>
/// <para>
/// A date is written only when the options or the document properties supplied it. Nothing here reads a clock, a time provider or the
/// file system (FR-PDF-275), so two exports of the same input are byte-identical. Strings are text strings (FR-PDF-032): literal when
/// printable ASCII, UTF-16BE with a byte-order mark otherwise.
/// </para>
/// </remarks>
internal static class InfoDictionaryWriter
{
    private static readonly string s_defaultProducer = BuildDefaultProducer();

    /// <summary>
    /// Gets the producer written when the options do not name one: <c>PowerSharp</c>, a space and the informational version of this
    /// assembly without build metadata (the part from the first <c>+</c>), for example <c>PowerSharp 1.2.3-rc.1</c> (FR-PDF-276).
    /// </summary>
    public static string DefaultProducer => s_defaultProducer;

    /// <summary>
    /// Merges the export options with the document properties by the mapping of SR-PDF-004: an option that is not <see langword="null"/>
    /// wins, even when it is empty (then the key is left out); otherwise the document property is used. The producer falls back to
    /// <see cref="DefaultProducer"/>; the creator falls back to the application name and is left out when that is absent.
    /// </summary>
    /// <param name="options">The options; <see langword="null"/> sets nothing.</param>
    /// <param name="properties">The document properties; <see langword="null"/> when the document has none.</param>
    /// <returns>The resolved values, with empty strings turned into <see langword="null"/>.</returns>
    public static PdfInformation Resolve(PdfInfoOverrides? options, PdfDocumentPropertyValues? properties)
    {
        return new PdfInformation
        {
            Title = NonEmpty(options?.Title ?? properties?.Title),
            Author = NonEmpty(options?.Author ?? properties?.Creator),
            Subject = NonEmpty(options?.Subject ?? properties?.Subject),
            Keywords = NonEmpty(options?.Keywords ?? properties?.Keywords),
            Creator = NonEmpty(options?.Creator ?? properties?.Application),
            Producer = NonEmpty(options?.Producer ?? s_defaultProducer),
            CreationDate = options?.Created ?? properties?.Created,
            ModificationDate = options?.Modified ?? properties?.Modified,
        };
    }

    /// <summary>Gets the keys that a file of a version and profile may carry in its information dictionary (FR-PDF-271).</summary>
    /// <param name="majorVersion">The major version of the file: 1 or 2.</param>
    /// <param name="pdfA4">Whether the file is PDF/A-4.</param>
    /// <returns><see cref="PdfInformationKeys.ModificationDateOnly"/> for PDF/A-4, <see cref="PdfInformationKeys.DatesOnly"/> for PDF 2.0 and <see cref="PdfInformationKeys.All"/> otherwise.</returns>
    public static PdfInformationKeys KeysFor(int majorVersion, bool pdfA4)
    {
        if (pdfA4)
        {
            return PdfInformationKeys.ModificationDateOnly;
        }

        return majorVersion >= 2 ? PdfInformationKeys.DatesOnly : PdfInformationKeys.All;
    }

    /// <summary>Keeps only the keys that a file may carry (FR-PDF-271); the values of the kept keys are unchanged.</summary>
    /// <param name="information">The resolved values.</param>
    /// <param name="keys">The keys to keep.</param>
    /// <returns><paramref name="information"/> itself for <see cref="PdfInformationKeys.All"/>; otherwise a copy with every other key left out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="information"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="keys"/> is not a defined value.</exception>
    public static PdfInformation Restrict(PdfInformation information, PdfInformationKeys keys)
    {
        ArgumentNullException.ThrowIfNull(information);
        return keys switch
        {
            PdfInformationKeys.All => information,
            PdfInformationKeys.DatesOnly => new PdfInformation { CreationDate = information.CreationDate, ModificationDate = information.ModificationDate },
            PdfInformationKeys.ModificationDateOnly => new PdfInformation { ModificationDate = information.ModificationDate },
            _ => throw new ArgumentOutOfRangeException(nameof(keys), keys, "The information keys are not a defined value."),
        };
    }

    /// <summary>Tells whether a key is one of the keys that the options and the document properties fill, or <c>/Trapped</c>, which the writer does not set (ISO 32000-2 Table 349).</summary>
    /// <param name="key">The key without the solidus.</param>
    /// <returns><see langword="true"/> for <c>Title</c>, <c>Author</c>, <c>Subject</c>, <c>Keywords</c>, <c>Creator</c>, <c>Producer</c>, <c>CreationDate</c>, <c>ModDate</c> and <c>Trapped</c>.</returns>
    public static bool IsStandardKey(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return key is "Title" or "Author" or "Subject" or "Keywords" or "Creator" or "Producer" or "CreationDate" or "ModDate" or "Trapped";
    }

    /// <summary>Writes the information dictionary as object <paramref name="objectNumber"/>.</summary>
    /// <param name="objects">The object layer; the object must be allocated and not written, and no object may be open.</param>
    /// <param name="objectNumber">The allocated number of the dictionary.</param>
    /// <param name="information">The values to write; the keys that have no value are left out.</param>
    /// <param name="dateForm">The spelling of the time-zone offset: <see cref="PdfDateForm.Pdf1"/> for PDF 1.x, <see cref="PdfDateForm.Pdf2"/> for PDF 2.0.</param>
    /// <param name="packer">The packer through which non-stream objects go when the file has object streams, or <see langword="null"/> to write a top-level object.</param>
    /// <param name="keys">The keys that the file may carry (<see cref="KeysFor"/>); every other key is left out, even when <paramref name="information"/> has a value for it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="information"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dateForm"/> or <paramref name="keys"/> is not a defined value.</exception>
    public static void Write(
        PdfObjectWriter objects,
        int objectNumber,
        PdfInformation information,
        PdfDateForm dateForm,
        ObjectStreamPacker? packer = null,
        PdfInformationKeys keys = PdfInformationKeys.All)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(information);
        if (!Enum.IsDefined(dateForm))
        {
            throw new ArgumentOutOfRangeException(nameof(dateForm), dateForm, "The date form is not defined.");
        }

        information = Restrict(information, keys);
        PdfValueWriter values = packer is null ? objects.BeginObject(objectNumber) : packer.BeginObject(objectNumber);
        values.BeginDictionary();
        WriteText(values, "Title"u8, information.Title);
        WriteText(values, "Author"u8, information.Author);
        WriteText(values, "Subject"u8, information.Subject);
        WriteText(values, "Keywords"u8, information.Keywords);
        WriteText(values, "Creator"u8, information.Creator);
        WriteText(values, "Producer"u8, information.Producer);
        WriteDate(values, "CreationDate"u8, information.CreationDate, dateForm);
        WriteDate(values, "ModDate"u8, information.ModificationDate, dateForm);
        foreach (PdfInfoEntry entry in information.CustomEntries)
        {
            WriteText(values, entry.Key, entry.Value);
        }

        values.EndDictionary();
        if (packer is null)
        {
            objects.EndObject();
        }
        else
        {
            packer.EndObject();
        }
    }

    private static void WriteText(PdfValueWriter values, ReadOnlySpan<byte> key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        values.WriteName(key);
        values.WriteTextString(value);
    }

    private static void WriteText(PdfValueWriter values, string key, string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return;
        }

        values.WriteName(key);
        values.WriteTextString(value);
    }

    private static void WriteDate(PdfValueWriter values, ReadOnlySpan<byte> key, DateTimeOffset? value, PdfDateForm form)
    {
        if (value is not { } date)
        {
            return;
        }

        values.WriteName(key);
        values.WriteDate(date, form);
    }

    private static string? NonEmpty(string? value)
    {
        return string.IsNullOrEmpty(value) ? null : value;
    }

    private static string BuildDefaultProducer()
    {
        string? version = typeof(InfoDictionaryWriter).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(version))
        {
            return "PowerSharp";
        }

        int metadata = version.IndexOf('+', StringComparison.Ordinal);
        string withoutMetadata = metadata >= 0 ? version[..metadata] : version;
        return withoutMetadata.Length == 0 ? "PowerSharp" : "PowerSharp " + withoutMetadata;
    }
}
