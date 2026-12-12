// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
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

    /// <summary>Gets a value that tells whether no key would be written, so that no information dictionary is needed.</summary>
    public bool IsEmpty =>
        string.IsNullOrEmpty(Title) && string.IsNullOrEmpty(Author) && string.IsNullOrEmpty(Subject) && string.IsNullOrEmpty(Keywords)
        && string.IsNullOrEmpty(Creator) && string.IsNullOrEmpty(Producer) && CreationDate is null && ModificationDate is null;
}

/// <summary>
/// Resolves and writes the document information dictionary of a PDF 1.x file (ISO 32000-2 section 14.3.3, spec 27 FR-PDF-270, FR-PDF-275,
/// FR-PDF-276, SR-PDF-004): <c>/Title</c>, <c>/Author</c>, <c>/Subject</c>, <c>/Keywords</c>, <c>/Creator</c>, <c>/Producer</c>,
/// <c>/CreationDate</c> and <c>/ModDate</c>, in that order, each only when it has a value.
/// </summary>
/// <remarks>
/// <para>
/// ISO 32000-2 deprecates every key of the dictionary except the two dates; PDF 2.0 files carry the rest in XMP, and the key filter for
/// PDF 2.0 and PDF/A-4 belongs to T27.14.04. This writer writes whatever <see cref="PdfInformation"/> holds, with the date spelling that
/// the caller names.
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

    /// <summary>Writes the information dictionary as object <paramref name="objectNumber"/>.</summary>
    /// <param name="objects">The object layer; the object must be allocated and not written, and no object may be open.</param>
    /// <param name="objectNumber">The allocated number of the dictionary.</param>
    /// <param name="information">The values to write; the keys that have no value are left out.</param>
    /// <param name="dateForm">The spelling of the time-zone offset: <see cref="PdfDateForm.Pdf1"/> for PDF 1.x, <see cref="PdfDateForm.Pdf2"/> for PDF 2.0.</param>
    /// <param name="packer">The packer through which non-stream objects go when the file has object streams, or <see langword="null"/> to write a top-level object.</param>
    /// <exception cref="ArgumentNullException"><paramref name="objects"/> or <paramref name="information"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="dateForm"/> is not a defined value.</exception>
    public static void Write(PdfObjectWriter objects, int objectNumber, PdfInformation information, PdfDateForm dateForm, ObjectStreamPacker? packer = null)
    {
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(information);
        if (!Enum.IsDefined(dateForm))
        {
            throw new ArgumentOutOfRangeException(nameof(dateForm), dateForm, "The date form is not defined.");
        }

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
