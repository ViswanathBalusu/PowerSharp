// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ole;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ppt.Document;

/// <summary>The counts of one run of <see cref="PropertySetMapper"/>.</summary>
/// <param name="Mapped">The number of properties that were mapped to core, extended or custom properties or to the hyperlink base.</param>
/// <param name="Preserved">The number of properties that were kept as preserved content because the model has no equivalent.</param>
/// <param name="Skipped">The number of properties that were skipped with PS2224 because their type or content did not fit their meaning.</param>
internal readonly record struct PropertySetMapResult(int Mapped, int Preserved, int Skipped)
{
    /// <summary>Adds two results.</summary>
    /// <param name="left">The first result.</param>
    /// <param name="right">The second result.</param>
    /// <returns>The sum.</returns>
    public static PropertySetMapResult operator +(PropertySetMapResult left, PropertySetMapResult right)
    {
        return new PropertySetMapResult(left.Mapped + right.Mapped, left.Preserved + right.Preserved, left.Skipped + right.Skipped);
    }
}

/// <summary>A property that the mapper kept as preserved content, decoded from the record that holds it (see <see cref="PropertySetMapper.TryDecodePreserved"/>).</summary>
/// <param name="FormatId">The format identifier of the section the property came from.</param>
/// <param name="PropertyId">The property identifier.</param>
/// <param name="CodePage">The code page of the section, which decodes the strings inside <paramref name="Raw"/>.</param>
/// <param name="Name">The name from the dictionary of the section, or <see langword="null"/> when the section has no name for it.</param>
/// <param name="Raw">The bytes of the typed value: the 2-byte type, 2 bytes of padding and the value.</param>
internal readonly record struct PreservedPropertyEntry(Guid FormatId, uint PropertyId, int CodePage, string? Name, byte[] Raw);

/// <summary>
/// Maps the property sets of a PowerPoint 97-2003 file to the document properties of the model (FR-PPT-257 to FR-PPT-261, SR-PPT-010): the
/// <c>\u0005SummaryInformation</c> section to core and extended properties, the document summary section to core and extended properties, and the
/// user-defined section to custom properties and the hyperlink base.
/// </summary>
/// <remarks>
/// <para>
/// <b>Summary information</b> (format identifier <c>F29F85E0-4FF9-1068-AB91-08002B27B3D9</c>): <c>PIDSI_TITLE</c> to <c>Title</c>,
/// <c>SUBJECT</c> to <c>Subject</c>, <c>AUTHOR</c> to <c>Creator</c>, <c>KEYWORDS</c> to <c>Keywords</c>, <c>COMMENTS</c> to
/// <c>Description</c>, <c>TEMPLATE</c> to <c>Template</c>, <c>LASTAUTHOR</c> to <c>LastModifiedBy</c>, <c>REVNUMBER</c> to <c>Revision</c>,
/// <c>EDITTIME</c> (a <c>FILETIME</c> that holds a duration of 100 ns intervals) to <c>TotalEditingTime</c>, <c>LASTPRINTED</c>,
/// <c>CREATE_DTM</c> and <c>LASTSAVE_DTM</c> to <c>LastPrinted</c>, <c>Created</c> and <c>Modified</c> (UTC, SR-PPT-010; a zero file time is
/// "not set" and maps to nothing), <c>WORDCOUNT</c> to <c>Words</c>, <c>APPNAME</c> to <c>Application</c> and <c>DOC_SECURITY</c> to
/// <c>DocSecurity</c>.
/// </para>
/// <para>
/// <b>Document summary information</b> (<c>D5CDD502-2E9C-101B-9397-08002B2CF9AE</c>): <c>CATEGORY</c> to <c>Category</c>, <c>PRESFORMAT</c> to
/// <c>PresentationFormat</c>, <c>PARCOUNT</c>, <c>SLIDECOUNT</c>, <c>NOTECOUNT</c>, <c>HIDDENCOUNT</c> and <c>MMCLIPCOUNT</c> to
/// <c>Paragraphs</c>, <c>Slides</c>, <c>Notes</c>, <c>HiddenSlides</c> and <c>MultimediaClips</c>, <c>SCALE</c> to <c>ScaleCrop</c>,
/// <c>HEADINGPAIR</c> to <c>HeadingPairs</c>, <c>DOCPARTS</c> to <c>TitlesOfParts</c>, <c>MANAGER</c> to <c>Manager</c>, <c>COMPANY</c> to
/// <c>Company</c>, <c>LINKSDIRTY</c> to <c>LinksUpToDate</c> (inverted), <c>SHAREDDOC</c> to <c>SharedDoc</c>, <c>HYPERLINKSCHANGED</c> to
/// <c>HyperlinksChanged</c>, <c>VERSION</c> (major in the high 16 bits, minor in the low 16) to <c>AppVersion</c> written
/// <c>major.minor</c> with four minor digits, <c>CONTENTTYPE</c>, <c>CONTENTSTATUS</c> and <c>LANGUAGE</c> to <c>ContentType</c>,
/// <c>ContentStatus</c> and <c>Language</c>, and <c>LINKBASE</c> to <c>HyperlinkBase</c>. Every other identifier, such as <c>BYTECOUNT</c>,
/// <c>LINECOUNT</c>, <c>CCHWITHSPACES</c>, <c>HLINKS</c> and <c>DIGSIG</c>, is preserved (FR-PPT-258); so are the <c>PAGECOUNT</c>,
/// <c>CHARCOUNT</c> and <c>THUMBNAIL</c> identifiers of the summary information, which FR-PPT-257 does not list.
/// </para>
/// <para>
/// <b>User-defined properties</b> (<c>D5CDD505-2E9C-101B-9397-08002B2CF9AE</c>): each property is named by the dictionary of the section.
/// <c>VT_LPSTR</c> and <c>VT_LPWSTR</c> become strings, <c>VT_I4</c> an integer, <c>VT_R8</c> a double, <c>VT_BOOL</c> a Boolean and
/// <c>VT_FILETIME</c> a date; every other type is preserved (FR-PPT-259). <c>_PID_LINKBASE</c> becomes the hyperlink base of the extended
/// properties (a string, or a blob that holds UTF-16LE or code-page text), and <c>_PID_HLINKS</c> is preserved. <c>MSIP_Label_*</c> properties
/// are ordinary string properties here: they land in the custom properties untouched, for the sensitivity-label reader of chapter 32. A property
/// without a name in the dictionary, or with an empty or over-long name, is skipped with PS2224; a second property whose name differs only in
/// case is kept as preserved content and reported as PS0714, as the model requires.
/// </para>
/// <para>
/// A property whose type does not fit its meaning (a title that is an integer) is skipped with PS2224. <b>Preserved content</b> is added to
/// the preserved content of the <see cref="DocumentProperties"/> as <c>PreservedPayload</c> records named <see cref="PreservedRecordName"/>
/// anchored at part level, whose bytes <see cref="EncodePreserved"/> writes and <see cref="TryDecodePreserved"/> reads: the format identifier (16
/// bytes), the property identifier (4), the code page (4), the number of UTF-16 code units of the name (4, 0 for none), the name as UTF-16LE,
/// the length of the raw value (4) and the raw typed value. The writer of chapter 22 re-emits them.
/// </para>
/// </remarks>
internal static class PropertySetMapper
{
    /// <summary>The name of the <c>PreservedPayload</c> record that holds a preserved property.</summary>
    internal const string PreservedRecordName = "PropertySetProperty";

    /// <summary>The identifier of the <c>_PID_LINKBASE</c> named property of the user-defined section.</summary>
    internal const string LinkBaseName = "_PID_LINKBASE";

    /// <summary>The identifier of the <c>_PID_HLINKS</c> named property of the user-defined section.</summary>
    internal const string HyperlinksName = "_PID_HLINKS";

    /// <summary>The most bytes of one property set stream that are read (64 MiB, which holds a thumbnail with room to spare).</summary>
    internal const long MaxPropertySetBytes = 64L * 1024 * 1024;

    private const uint FirstReservedId = 0x80000000;

    // PIDSI_* of the summary information section.
    private const uint PidTitle = 0x02;
    private const uint PidSubject = 0x03;
    private const uint PidAuthor = 0x04;
    private const uint PidKeywords = 0x05;
    private const uint PidComments = 0x06;
    private const uint PidTemplate = 0x07;
    private const uint PidLastAuthor = 0x08;
    private const uint PidRevNumber = 0x09;
    private const uint PidEditTime = 0x0A;
    private const uint PidLastPrinted = 0x0B;
    private const uint PidCreateTime = 0x0C;
    private const uint PidLastSaveTime = 0x0D;
    private const uint PidWordCount = 0x0F;
    private const uint PidAppName = 0x12;
    private const uint PidDocSecurity = 0x13;

    // PIDDSI_* of the document summary information section.
    private const uint PidCategory = 0x02;
    private const uint PidPresentationFormat = 0x03;
    private const uint PidParagraphCount = 0x06;
    private const uint PidSlideCount = 0x07;
    private const uint PidNoteCount = 0x08;
    private const uint PidHiddenCount = 0x09;
    private const uint PidMultimediaClipCount = 0x0A;
    private const uint PidScale = 0x0B;
    private const uint PidHeadingPair = 0x0C;
    private const uint PidDocParts = 0x0D;
    private const uint PidManager = 0x0E;
    private const uint PidCompany = 0x0F;
    private const uint PidLinksDirty = 0x10;
    private const uint PidSharedDoc = 0x13;
    private const uint PidLinkBase = 0x14;
    private const uint PidHyperlinksChanged = 0x16;
    private const uint PidVersion = 0x17;
    private const uint PidContentType = 0x1A;
    private const uint PidContentStatus = 0x1B;
    private const uint PidLanguage = 0x1C;

    private static readonly Guid s_summaryInformation = new("F29F85E0-4FF9-1068-AB91-08002B27B3D9");
    private static readonly Guid s_documentSummaryInformation = new("D5CDD502-2E9C-101B-9397-08002B2CF9AE");
    private static readonly Guid s_userDefined = new("D5CDD505-2E9C-101B-9397-08002B2CF9AE");
    private static readonly LimitId s_propertySetBytesId = new("MaxPropertySetBytes");

    /// <summary>Gets the format identifier of the summary information section.</summary>
    internal static Guid SummaryInformationFormatId => s_summaryInformation;

    /// <summary>Gets the format identifier of the document summary information section.</summary>
    internal static Guid DocumentSummaryInformationFormatId => s_documentSummaryInformation;

    /// <summary>Gets the format identifier of the user-defined properties section.</summary>
    internal static Guid UserDefinedFormatId => s_userDefined;

    /// <summary>Reads the two property set streams of a PPT file and maps them (FR-PPT-257 to FR-PPT-261).</summary>
    /// <param name="streams">The streams of the file; a missing property set stream maps nothing.</param>
    /// <param name="target">The document properties to fill; they are expected to be empty.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2224 and PS0714.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <returns>The counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="streams"/>, <paramref name="target"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A stream or a section exceeds a limit.</exception>
    internal static PropertySetMapResult MapStreams(PptStreamSet streams, DocumentProperties target, DiagnosticsReporter reporter, PptLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(streams);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reporter);
        PropertySetMapResult result = default;
        if (streams.SummaryInformation is { } summary)
        {
            result += MapStream(Load(summary, reporter), PptStreamSet.SummaryInformationName, target, reporter, limits);
        }

        if (streams.DocumentSummaryInformation is { } documentSummary)
        {
            result += MapStream(Load(documentSummary, reporter), PptStreamSet.DocumentSummaryInformationName, target, reporter, limits);
        }

        return result;
    }

    /// <summary>Maps the two property set streams, given as bytes; an empty memory stands for a missing stream.</summary>
    /// <param name="summaryInformation">The <c>\u0005SummaryInformation</c> stream.</param>
    /// <param name="documentSummaryInformation">The <c>\u0005DocumentSummaryInformation</c> stream.</param>
    /// <param name="target">The document properties to fill.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <returns>The counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static PropertySetMapResult Map(
        ReadOnlyMemory<byte> summaryInformation,
        ReadOnlyMemory<byte> documentSummaryInformation,
        DocumentProperties target,
        DiagnosticsReporter reporter,
        PptLimits? limits = null)
    {
        PropertySetMapResult result = MapStream(summaryInformation, PptStreamSet.SummaryInformationName, target, reporter, limits);
        result += MapStream(documentSummaryInformation, PptStreamSet.DocumentSummaryInformationName, target, reporter, limits);
        return result;
    }

    /// <summary>
    /// Maps one property set stream. Sections are told apart by their format identifier, not by the name of the stream, so a stream that
    /// holds the sections the other one should is still mapped.
    /// </summary>
    /// <param name="data">The stream; empty for a missing stream, which maps nothing.</param>
    /// <param name="partName">The name of the stream, for diagnostics.</param>
    /// <param name="target">The document properties to fill.</param>
    /// <param name="reporter">The reporter of the load operation.</param>
    /// <param name="limits">The limits of the load; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <returns>The counts.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/>, <paramref name="target"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    internal static PropertySetMapResult MapStream(
        ReadOnlyMemory<byte> data,
        string partName,
        DocumentProperties target,
        DiagnosticsReporter reporter,
        PptLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(reporter);
        limits ??= PptLimits.Default;
        if (data.IsEmpty)
        {
            return default;
        }

        OlePropertySetStream? stream = PropertySetReader.Read(data, partName, reporter, limits.MaxPropertiesPerPropertySet);
        if (stream is null)
        {
            return default;
        }

        var mapping = new Mapping(target, reporter, partName);
        foreach (OlePropertySection section in stream.Sections)
        {
            if (section.FormatId == s_summaryInformation)
            {
                mapping.MapSummaryInformation(section);
            }
            else if (section.FormatId == s_documentSummaryInformation)
            {
                mapping.MapDocumentSummaryInformation(section);
            }
            else if (section.FormatId == s_userDefined)
            {
                mapping.MapUserDefined(section);
            }
        }

        return mapping.Result;
    }

    /// <summary>Writes a preserved property into the bytes of its <c>PreservedPayload</c> record (see the remarks of the type).</summary>
    /// <param name="formatId">The format identifier of the section.</param>
    /// <param name="propertyId">The property identifier.</param>
    /// <param name="codePage">The code page of the section.</param>
    /// <param name="name">The name from the dictionary, or <see langword="null"/>.</param>
    /// <param name="raw">The raw typed value.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] EncodePreserved(Guid formatId, uint propertyId, int codePage, string? name, ReadOnlySpan<byte> raw)
    {
        int nameLength = name?.Length ?? 0;
        byte[] bytes = new byte[16 + 4 + 4 + 4 + (nameLength * 2) + 4 + raw.Length];
        Span<byte> span = bytes;
        _ = formatId.TryWriteBytes(span);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], propertyId);
        BinaryPrimitives.WriteInt32LittleEndian(span[20..], codePage);
        BinaryPrimitives.WriteInt32LittleEndian(span[24..], nameLength);
        int position = 28;
        if (name is not null)
        {
            position += Encoding.Unicode.GetBytes(name, span[position..]);
        }

        BinaryPrimitives.WriteInt32LittleEndian(span[position..], raw.Length);
        raw.CopyTo(span[(position + 4)..]);
        return bytes;
    }

    /// <summary>Reads the bytes of a <c>PreservedPayload</c> record that <see cref="EncodePreserved"/> wrote.</summary>
    /// <param name="data">The bytes of the record.</param>
    /// <param name="entry">The property, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the bytes are a preserved property.</returns>
    internal static bool TryDecodePreserved(ReadOnlySpan<byte> data, out PreservedPropertyEntry entry)
    {
        entry = default;
        if (data.Length < 32)
        {
            return false;
        }

        int nameLength = BinaryPrimitives.ReadInt32LittleEndian(data[24..]);
        if (nameLength < 0 || nameLength > (data.Length - 32) / 2)
        {
            return false;
        }

        int position = 28 + (nameLength * 2);
        string? name = nameLength == 0 ? null : Encoding.Unicode.GetString(data.Slice(28, nameLength * 2));
        int rawLength = BinaryPrimitives.ReadInt32LittleEndian(data[position..]);
        if (rawLength < 0 || rawLength != data.Length - position - 4)
        {
            return false;
        }

        entry = new PreservedPropertyEntry(
            new Guid(data[..16]),
            BinaryPrimitives.ReadUInt32LittleEndian(data[16..]),
            BinaryPrimitives.ReadInt32LittleEndian(data[20..]),
            name,
            data[(position + 4)..].ToArray());
        return true;
    }

    private static ReadOnlyMemory<byte> Load(CfbStreamEntry entry, DiagnosticsReporter reporter)
    {
        long length = entry.Length;
        PptLimits.Require(reporter, s_propertySetBytesId, MaxPropertySetBytes, length, new DiagnosticLocation(PartName: entry.Name));
        byte[] bytes = new byte[length];
        using Stream stream = entry.OpenRead();
        stream.ReadExactly(bytes);
        return bytes;
    }

    private sealed class Mapping
    {
        private readonly DocumentProperties _target;
        private readonly DiagnosticsReporter _reporter;
        private readonly string _partName;
        private int _mapped;
        private int _preserved;
        private int _skipped;

        internal Mapping(DocumentProperties target, DiagnosticsReporter reporter, string partName)
        {
            _target = target;
            _reporter = reporter;
            _partName = partName;
        }

        internal PropertySetMapResult Result => new(_mapped, _preserved, _skipped);

        internal void MapSummaryInformation(OlePropertySection section)
        {
            CoreProperties core = _target.Core;
            ExtendedProperties extended = _target.Extended;
            foreach (OleProperty property in section.Properties)
            {
                switch (property.Id)
                {
                    case PidTitle:
                        if (TryText(property, out string? text))
                        {
                            core.Title = text;
                        }

                        break;
                    case PidSubject:
                        if (TryText(property, out text))
                        {
                            core.Subject = text;
                        }

                        break;
                    case PidAuthor:
                        if (TryText(property, out text))
                        {
                            core.Creator = text;
                        }

                        break;
                    case PidKeywords:
                        if (TryText(property, out text))
                        {
                            core.Keywords = text;
                        }

                        break;
                    case PidComments:
                        if (TryText(property, out text))
                        {
                            core.Description = text;
                        }

                        break;
                    case PidTemplate:
                        if (TryText(property, out text))
                        {
                            extended.Template = text;
                        }

                        break;
                    case PidLastAuthor:
                        if (TryText(property, out text))
                        {
                            core.LastModifiedBy = text;
                        }

                        break;
                    case PidRevNumber:
                        if (TryText(property, out text))
                        {
                            core.Revision = text;
                        }

                        break;
                    case PidEditTime:
                        if (TryDuration(property, out TimeSpan duration))
                        {
                            extended.TotalEditingTime = duration;
                        }

                        break;
                    case PidLastPrinted:
                        if (TryDate(property, out DateTimeOffset date))
                        {
                            core.LastPrinted = date;
                        }

                        break;
                    case PidCreateTime:
                        if (TryDate(property, out date))
                        {
                            core.Created = date;
                        }

                        break;
                    case PidLastSaveTime:
                        if (TryDate(property, out date))
                        {
                            core.Modified = date;
                        }

                        break;
                    case PidWordCount:
                        if (TryInt32(property, out int number))
                        {
                            extended.Words = number;
                        }

                        break;
                    case PidAppName:
                        if (TryText(property, out text))
                        {
                            extended.Application = text;
                        }

                        break;
                    case PidDocSecurity:
                        if (TryInt32(property, out number))
                        {
                            extended.DocSecurity = number;
                        }

                        break;
                    default:
                        Preserve(section, property, null);
                        break;
                }
            }
        }

        internal void MapDocumentSummaryInformation(OlePropertySection section)
        {
            CoreProperties core = _target.Core;
            ExtendedProperties extended = _target.Extended;
            foreach (OleProperty property in section.Properties)
            {
                switch (property.Id)
                {
                    case PidCategory:
                        if (TryText(property, out string? text))
                        {
                            core.Category = text;
                        }

                        break;
                    case PidPresentationFormat:
                        if (TryText(property, out text))
                        {
                            extended.PresentationFormat = text;
                        }

                        break;
                    case PidParagraphCount:
                        if (TryInt32(property, out int number))
                        {
                            extended.Paragraphs = number;
                        }

                        break;
                    case PidSlideCount:
                        if (TryInt32(property, out number))
                        {
                            extended.Slides = number;
                        }

                        break;
                    case PidNoteCount:
                        if (TryInt32(property, out number))
                        {
                            extended.Notes = number;
                        }

                        break;
                    case PidHiddenCount:
                        if (TryInt32(property, out number))
                        {
                            extended.HiddenSlides = number;
                        }

                        break;
                    case PidMultimediaClipCount:
                        if (TryInt32(property, out number))
                        {
                            extended.MultimediaClips = number;
                        }

                        break;
                    case PidScale:
                        if (TryBoolean(property, out bool flag))
                        {
                            extended.ScaleCrop = flag;
                        }

                        break;
                    case PidHeadingPair:
                        if (TryHeadingPairs(property, out List<HeadingPair>? pairs))
                        {
                            extended.SetHeadingPairs(pairs!);
                        }

                        break;
                    case PidDocParts:
                        if (TryTitles(property, out List<string>? titles))
                        {
                            extended.SetTitlesOfParts(titles!);
                        }

                        break;
                    case PidManager:
                        if (TryText(property, out text))
                        {
                            extended.Manager = text;
                        }

                        break;
                    case PidCompany:
                        if (TryText(property, out text))
                        {
                            extended.Company = text;
                        }

                        break;
                    case PidLinksDirty:
                        if (TryBoolean(property, out flag))
                        {
                            extended.LinksUpToDate = !flag;
                        }

                        break;
                    case PidSharedDoc:
                        if (TryBoolean(property, out flag))
                        {
                            extended.SharedDoc = flag;
                        }

                        break;
                    case PidLinkBase:
                        if (TryLinkBase(section, property, out text))
                        {
                            extended.HyperlinkBase = text;
                        }

                        break;
                    case PidHyperlinksChanged:
                        if (TryBoolean(property, out flag))
                        {
                            extended.HyperlinksChanged = flag;
                        }

                        break;
                    case PidVersion:
                        if (TryInt32(property, out number))
                        {
                            extended.AppVersion = FormatVersion(number);
                        }

                        break;
                    case PidContentType:
                        if (TryText(property, out text))
                        {
                            core.ContentType = text;
                        }

                        break;
                    case PidContentStatus:
                        if (TryText(property, out text))
                        {
                            core.ContentStatus = text;
                        }

                        break;
                    case PidLanguage:
                        if (TryText(property, out text))
                        {
                            core.Language = text;
                        }

                        break;
                    default:
                        Preserve(section, property, null);
                        break;
                }
            }
        }

        internal void MapUserDefined(OlePropertySection section)
        {
            foreach (OleProperty property in section.Properties)
            {
                if (property.Id >= FirstReservedId)
                {
                    // Locale and behavior: properties of the set, not of the document.
                    continue;
                }

                string? name = null;
                if (section.Dictionary is null || !section.Dictionary.TryGetValue(property.Id, out name)
                    || name.Length == 0 || name.Length > CustomPropertyCollection.MaxNameLength)
                {
                    SkipInvalid(property, "name");
                    continue;
                }

                if (string.Equals(name, LinkBaseName, StringComparison.Ordinal))
                {
                    if (TryLinkBase(section, property, out string? linkBase))
                    {
                        _target.Extended.HyperlinkBase = linkBase;
                    }

                    continue;
                }

                if (string.Equals(name, HyperlinksName, StringComparison.Ordinal))
                {
                    Preserve(section, property, name);
                    continue;
                }

                MapCustom(section, property, name);
            }
        }

        private void MapCustom(OlePropertySection section, OleProperty property, string name)
        {
            PropertyValue value;
            OleValue? source = property.Value;
            if (source is { IsVector: false, Kind: OleValueKind.Text } && source.VarType is OleVarType.LpStr or OleVarType.LpWStr)
            {
                value = PropertyValue.From(source.Text!);
            }
            else if (source is { VarType: OleVarType.I4 })
            {
                value = PropertyValue.From((int)source.Integer);
            }
            else if (source is { VarType: OleVarType.R8 })
            {
                value = PropertyValue.From(source.Real);
            }
            else if (source is { Kind: OleValueKind.Boolean })
            {
                value = PropertyValue.From(source.Integer != 0);
            }
            else if (source is { Kind: OleValueKind.FileTime })
            {
                if (!source.TryGetFileTime(out DateTimeOffset date))
                {
                    SkipInvalid(property, "fileTime");
                    return;
                }

                value = PropertyValue.From(date);
            }
            else
            {
                Preserve(section, property, name);
                return;
            }

            if (_target.Custom.Contains(name))
            {
                // A name that differs only in case: the model keeps the first property and preserves the later entry (FR-DOM-190).
                byte[] bytes = EncodePreserved(section.FormatId, property.Id, section.CodePage, name, property.Raw.Span);
                _target.Custom.PreserveDuplicate(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, PreservedRecordName, bytes), _reporter);
                _preserved++;
                return;
            }

            int? pid = property.Id <= int.MaxValue ? (int)property.Id : null;
            _ = _target.Custom.AddLoaded(name, value, pid, null);
            _mapped++;
        }

        private void Preserve(OlePropertySection section, OleProperty property, string? name)
        {
            if (name is null && section.Dictionary is not null)
            {
                _ = section.Dictionary.TryGetValue(property.Id, out name);
            }

            byte[] bytes = EncodePreserved(section.FormatId, property.Id, section.CodePage, name, property.Raw.Span);
            _target.Preserved.Add(PreservedPayload.CreateRecord(PreservedAnchor.PartLevel, PreservedRecordName, bytes));
            _preserved++;
        }

        // ---- Typed access ----

        private bool TryText(OleProperty property, out string? text)
        {
            if (property.Value is { IsVector: false, Kind: OleValueKind.Text } value)
            {
                text = value.Text;
                _mapped++;
                return true;
            }

            text = null;
            SkipInvalid(property, "type");
            return false;
        }

        private bool TryInt32(OleProperty property, out int number)
        {
            if (property.Value is { IsVector: false, Kind: OleValueKind.Integer } value
                && value.VarType is OleVarType.I2 or OleVarType.UI2 or OleVarType.I4 or OleVarType.UI4 or OleVarType.Int or OleVarType.UInt
                && value.Integer is >= int.MinValue and <= int.MaxValue)
            {
                number = (int)value.Integer;
                _mapped++;
                return true;
            }

            number = 0;
            SkipInvalid(property, "type");
            return false;
        }

        private bool TryBoolean(OleProperty property, out bool flag)
        {
            if (property.Value is { IsVector: false, Kind: OleValueKind.Boolean } value)
            {
                flag = value.Integer != 0;
                _mapped++;
                return true;
            }

            flag = false;
            SkipInvalid(property, "type");
            return false;
        }

        // A file time of zero stands for "not set": it is neither mapped nor an error.
        private bool TryDate(OleProperty property, out DateTimeOffset date)
        {
            date = default;
            if (property.Value is { Kind: OleValueKind.FileTime } value)
            {
                if (value.Integer == 0)
                {
                    return false;
                }

                if (value.TryGetFileTime(out date))
                {
                    _mapped++;
                    return true;
                }
            }

            SkipInvalid(property, "fileTime");
            return false;
        }

        private bool TryDuration(OleProperty property, out TimeSpan duration)
        {
            duration = default;
            if (property.Value is { Kind: OleValueKind.FileTime, Integer: >= 0 } value)
            {
                duration = TimeSpan.FromTicks(value.Integer);
                _mapped++;
                return true;
            }

            SkipInvalid(property, "duration");
            return false;
        }

        private bool TryTitles(OleProperty property, out List<string>? titles)
        {
            titles = null;
            if (property.Value is { IsVector: true, Items: { } items } value && value.BaseType is OleVarType.LpStr or OleVarType.LpWStr or OleVarType.Bstr)
            {
                var list = new List<string>(items.Count);
                foreach (OleValue item in items)
                {
                    list.Add(item.Text ?? string.Empty);
                }

                titles = list;
                _mapped++;
                return true;
            }

            SkipInvalid(property, "type");
            return false;
        }

        private bool TryHeadingPairs(OleProperty property, out List<HeadingPair>? pairs)
        {
            pairs = null;
            if (property.Value is { IsVector: true, Items: { } items } value && value.BaseType == OleVarType.Variant && items.Count % 2 == 0)
            {
                var list = new List<HeadingPair>(items.Count / 2);
                for (int i = 0; i < items.Count; i += 2)
                {
                    OleValue name = items[i];
                    OleValue count = items[i + 1];
                    if (name.Kind != OleValueKind.Text || count.Kind != OleValueKind.Integer || count.Integer is < 0 or > int.MaxValue)
                    {
                        SkipInvalid(property, "headingPair");
                        return false;
                    }

                    list.Add(new HeadingPair(name.Text ?? string.Empty, (int)count.Integer));
                }

                pairs = list;
                _mapped++;
                return true;
            }

            SkipInvalid(property, "type");
            return false;
        }

        private bool TryLinkBase(OlePropertySection section, OleProperty property, out string? text)
        {
            text = null;
            if (property.Value is { IsVector: false } value)
            {
                if (value.Kind == OleValueKind.Text)
                {
                    text = value.Text;
                }
                else if (value.Kind == OleValueKind.Bytes && value.VarType == OleVarType.Blob)
                {
                    text = DecodeBlobText(value.Bytes!, section.CodePage);
                }
            }

            if (text is null)
            {
                SkipInvalid(property, "type");
                return false;
            }

            _mapped++;
            return true;
        }

        private void SkipInvalid(OleProperty property, string reason)
        {
            _skipped++;
            if (!_reporter.IsEnabled(DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped))
            {
                return;
            }

            _reporter.Report(
                DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped,
                new DiagnosticLocation(PartName: _partName, ByteOffset: property.Offset),
                default,
                string.Create(CultureInfo.InvariantCulture, $"{_partName}@{property.Offset}:{reason}"));
        }
    }

    // The application version as the extended properties write it: major, a dot and the minor in four digits (0x00100000 is "16.0000").
    private static string FormatVersion(int value)
    {
        uint bits = unchecked((uint)value);
        return string.Create(CultureInfo.InvariantCulture, $"{bits >> 16}.{bits & 0xFFFF:D4}");
    }

    // A blob that holds text is UTF-16LE when its second byte is zero (a Latin character), and otherwise in the code page of the section.
    private static string DecodeBlobText(byte[] bytes, int codePage)
    {
        Encoding encoding = bytes.Length >= 2 && bytes[1] == 0
            ? Encoding.Unicode
            : codePage switch
            {
                1200 => Encoding.Unicode,
                65001 => Encoding.UTF8,
                _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback)
                    ?? Encoding.Latin1,
            };

        string text = encoding.GetString(bytes);
        int nul = text.IndexOf('\0', StringComparison.Ordinal);
        return nul < 0 ? text : text[..nul];
    }
}
