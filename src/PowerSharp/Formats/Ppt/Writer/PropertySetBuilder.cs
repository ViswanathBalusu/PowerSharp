// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Writer;

/// <summary>
/// The thumbnail of the presentation as the <c>PIDSI_THUMBNAIL</c> property holds it (FR-PPT-180, FR-PPT-336): a Windows clipboard format
/// and the data of that format without the clipboard header.
/// </summary>
/// <param name="ClipboardFormat">
/// The Windows clipboard format of <paramref name="Data"/>: <c>CF_METAFILEPICT</c> (3), <c>CF_DIB</c> (8) or <c>CF_ENHMETAFILE</c> (14).
/// </param>
/// <param name="Data">The data of the format, for <c>CF_DIB</c> a device-independent bitmap with its <c>BITMAPINFOHEADER</c>.</param>
internal readonly record struct PropertySetThumbnail(uint ClipboardFormat, ReadOnlyMemory<byte> Data)
{
    /// <summary>The <c>ulFormat</c> of a <c>ClipboardData</c> whose first 4 data bytes are a Windows clipboard format value.</summary>
    internal const uint WindowsFormatMarker = 0xFFFF_FFFF;

    /// <summary>Gets the <c>ClipboardData</c> of the thumbnail: the format marker, the clipboard format, then the data.</summary>
    /// <returns>The <c>VT_CF</c> value.</returns>
    internal OleValue ToValue()
    {
        byte[] bytes = new byte[8 + Data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, WindowsFormatMarker);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), ClipboardFormat);
        Data.Span.CopyTo(bytes.AsSpan(8));
        return OleValue.ForBytes(OleVarType.ClipboardFormat, bytes);
    }
}

/// <summary>The two property set streams of a PPT file.</summary>
/// <param name="SummaryInformation">The <c>\u0005SummaryInformation</c> stream.</param>
/// <param name="DocumentSummaryInformation">The <c>\u0005DocumentSummaryInformation</c> stream: the document summary section and, when there are custom properties, the user-defined section.</param>
internal readonly record struct PropertySetStreams(byte[] SummaryInformation, byte[] DocumentSummaryInformation);

/// <summary>
/// Builds the summary information and document summary information streams of a PowerPoint 97-2003 file from the document properties of the
/// model, the inverse of <see cref="PropertySetMapper"/> (FR-PPT-257 to FR-PPT-259, FR-PPT-336, SR-PPT-010).
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> The identifiers are those <see cref="PropertySetMapper"/> reads: the core and extended properties go to the summary
/// information section and the document summary information section, the custom properties to the user-defined section (a string as
/// <c>VT_LPSTR</c>, a 32-bit integer as <c>VT_I4</c>, a double as <c>VT_R8</c>, a Boolean as <c>VT_BOOL</c>, a date as <c>VT_FILETIME</c>,
/// and the other kinds as <c>VT_I8</c>, <c>VT_UI4</c>, <c>VT_UI8</c>, <c>VT_R4</c>, <c>VT_DECIMAL</c>, <c>VT_CY</c>, <c>VT_CLSID</c>,
/// <c>VT_BLOB</c> and <c>VT_ERROR</c>, which the mapper preserves rather than maps), and the hyperlink base to <c>PIDDSI_LINKBASE</c>.
/// <c>LinksUpToDate</c> is written as <c>PIDDSI_LINKSDIRTY</c> inverted and the application version as the 32-bit <c>PIDDSI_VERSION</c>
/// (major in the high 16 bits, minor in the low 16). Dates are written as UTC <c>FILETIME</c> and the editing time as a <c>FILETIME</c> that
/// holds a duration (SR-PPT-010). The statistics that the reader preserves instead of mapping (<c>PAGECOUNT</c>, <c>CHARCOUNT</c>,
/// <c>LINECOUNT</c>, <c>CCHWITHSPACES</c>) are written when the model has them. Preserved properties (FR-PPT-258, FR-PPT-259) are written
/// back unless the model supplies the same identifier.
/// </para>
/// <para>
/// <b>Code page.</b> Every section chooses its code page on its own (FR-PPT-336): the source code page when every string of the section
/// (values, dictionary names and preserved strings) is representable in it, and 1200 otherwise. In a section of code page 1200 strings are
/// written as <c>VT_LPWSTR</c>, whose layout is unambiguous, instead of <c>VT_LPSTR</c>. A preserved property is copied byte for byte when
/// the section has its code page or when it holds no text, and is decoded and written again otherwise.
/// </para>
/// <para>
/// <b>Thumbnail.</b> The thumbnail goes to <c>PIDSI_THUMBNAIL</c> as a <c>VT_CF</c> value when the options ask for it and the caller rendered
/// one (the layout service of <c>SaveOptions.Layout.Thumbnail</c> is the caller's to run). When the options ask for it and none was
/// rendered, a thumbnail the file had stays; when the options do not ask for it, none is written.
/// </para>
/// <para>
/// <b>What is not written.</b> A value that a PPT cannot hold is skipped with PS2224 (no equivalent: raw XML values, dates before 1601,
/// negative editing times, application versions that are not <c>major.minor</c>); the link target of a custom property is dropped with
/// PS2224 and its value is written. The core properties <c>Identifier</c> and <c>Version</c> and the extended property
/// <c>HasDigitalSignature</c> have no identifier the reader maps and are not written.
/// </para>
/// </remarks>
internal static class PropertySetBuilder
{
    /// <summary>The code page assumed when the presentation did not come from a PPT file: Windows ANSI Latin 1 (FR-PPT-336).</summary>
    internal const int DefaultSourceCodePage = PropertySetReader.DefaultCodePage;

    /// <summary>The identifier of <c>PIDSI_THUMBNAIL</c> in the summary information section.</summary>
    internal const uint ThumbnailPropertyId = 0x11;

    private const uint SystemIdentifier = 0x0002_0006;
    private const uint FirstReservedId = 0x8000_0000;

    // 1601-01-01T00:00:00Z in the ticks of DateTime: the earliest instant of a FILETIME.
    private const long FileTimeEpochTicks = 504_911_232_000_000_000L;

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
    private const uint PidPageCount = 0x0E;
    private const uint PidWordCount = 0x0F;
    private const uint PidCharCount = 0x10;
    private const uint PidAppName = 0x12;
    private const uint PidDocSecurity = 0x13;

    // PIDDSI_* of the document summary information section.
    private const uint PidCategory = 0x02;
    private const uint PidPresentationFormat = 0x03;
    private const uint PidLineCount = 0x05;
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
    private const uint PidCharactersWithSpaces = 0x11;
    private const uint PidSharedDoc = 0x13;
    private const uint PidLinkBase = 0x14;
    private const uint PidHyperlinksChanged = 0x16;
    private const uint PidVersion = 0x17;
    private const uint PidContentType = 0x1A;
    private const uint PidContentStatus = 0x1B;
    private const uint PidLanguage = 0x1C;

    /// <summary>Builds the two property set streams of a presentation (FR-PPT-336).</summary>
    /// <param name="properties">The document properties of the presentation, with the preserved properties of a PPT file it was read from.</param>
    /// <param name="sourceCodePage">
    /// The code page of the source (the <c>CodePage</c> of the property sets that were read): <see cref="DefaultSourceCodePage"/> for a
    /// presentation that was not read from a PPT file. A section that cannot hold all its strings in it, or whose code page has no encoding,
    /// is written with code page 1200.
    /// </param>
    /// <param name="writeThumbnail"><see langword="true"/> when the options ask for the thumbnail (<c>PptSaveOptions.WriteThumbnail</c>).</param>
    /// <param name="thumbnail">The rendered thumbnail, or <see langword="null"/> when no thumbnail service rendered one.</param>
    /// <param name="reporter">The reporter of the save operation, for PS2224, PS0102 and PS0511.</param>
    /// <param name="limits">The limits; <see cref="PptLimits.Default"/> when <see langword="null"/>.</param>
    /// <param name="losses">Receives the sections that have no place, or <see langword="null"/> for <paramref name="reporter"/>.</param>
    /// <returns>The two streams.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="properties"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">A section has more properties than <see cref="PptLimits.MaxPropertiesPerPropertySet"/> or a stream is too large.</exception>
    internal static PropertySetStreams Build(
        DocumentProperties properties,
        int sourceCodePage,
        bool writeThumbnail,
        PropertySetThumbnail? thumbnail,
        DiagnosticsReporter reporter,
        PptLimits? limits = null,
        PptWriteLosses? losses = null)
    {
        ArgumentNullException.ThrowIfNull(properties);
        ArgumentNullException.ThrowIfNull(reporter);
        var context = new BuildContext(reporter, limits ?? PptLimits.Default, sourceCodePage, losses ?? new PptWriteLosses(reporter));
        return context.Build(properties, writeThumbnail, thumbnail);
    }

    private sealed class PreservedItem
    {
        internal PreservedItem(PreservedPropertyEntry entry, OleValue? decoded)
        {
            Entry = entry;
            Decoded = decoded;
        }

        internal PreservedPropertyEntry Entry { get; }

        internal OleValue? Decoded { get; }
    }

    private sealed class SectionDraft
    {
        internal SectionDraft(Guid formatId)
        {
            FormatId = formatId;
        }

        internal Guid FormatId { get; }

        // What the model supplies, with strings as VT_LPSTR; the sections widen them when they choose code page 1200.
        internal SortedDictionary<uint, OleValue> Model { get; } = [];

        internal List<PreservedItem> Preserved { get; } = [];

        internal Dictionary<uint, string> Names { get; } = [];
    }

    private sealed class BuildContext
    {
        private readonly DiagnosticsReporter _reporter;
        private readonly DiagnosticsReporter _silent = new(DiagnosticsSinks.Null);
        private readonly PptLimits _limits;
        private readonly PptWriteLosses _losses;
        private readonly int _sourceCodePage;
        private string _partName = PptStreamSet.SummaryInformationName;

        internal BuildContext(DiagnosticsReporter reporter, PptLimits limits, int sourceCodePage, PptWriteLosses losses)
        {
            _losses = losses;
            _reporter = reporter;
            _limits = limits;
            _sourceCodePage = sourceCodePage;
        }

        internal PropertySetStreams Build(DocumentProperties properties, bool writeThumbnail, PropertySetThumbnail? thumbnail)
        {
            var summary = new SectionDraft(PropertySetMapper.SummaryInformationFormatId);
            var documentSummary = new SectionDraft(PropertySetMapper.DocumentSummaryInformationFormatId);
            var userDefined = new SectionDraft(PropertySetMapper.UserDefinedFormatId);
            DistributePreserved(properties, summary, documentSummary, userDefined);

            _partName = PptStreamSet.SummaryInformationName;
            FillSummary(properties, summary, writeThumbnail, thumbnail);
            byte[] summaryStream = WriteStream([Finish(summary)], PptStreamSet.SummaryInformationName);

            _partName = PptStreamSet.DocumentSummaryInformationName;
            FillDocumentSummary(properties, documentSummary);
            var sections = new List<OlePropertySection> { Finish(documentSummary) };
            FillUserDefined(properties, userDefined);
            if (userDefined.Model.Count > 0 || userDefined.Preserved.Count > 0)
            {
                sections.Add(Finish(userDefined));
            }

            byte[] documentSummaryStream = WriteStream(sections, PptStreamSet.DocumentSummaryInformationName);
            return new PropertySetStreams(summaryStream, documentSummaryStream);
        }

        private byte[] WriteStream(IReadOnlyList<OlePropertySection> sections, string partName)
        {
            var stream = new OlePropertySetStream(0, SystemIdentifier, Guid.Empty, sections);
            return PropertySetWriter.Write(stream, _reporter, partName, _limits.MaxPropertiesPerPropertySet);
        }

        // ---- Summary information ----

        private void FillSummary(DocumentProperties properties, SectionDraft draft, bool writeThumbnail, PropertySetThumbnail? thumbnail)
        {
            CoreProperties core = properties.Core;
            ExtendedProperties extended = properties.Extended;
            AddText(draft, PidTitle, core.Title);
            AddText(draft, PidSubject, core.Subject);
            AddText(draft, PidAuthor, core.Creator);
            AddText(draft, PidKeywords, core.Keywords);
            AddText(draft, PidComments, core.Description);
            AddText(draft, PidTemplate, extended.Template);
            AddText(draft, PidLastAuthor, core.LastModifiedBy);
            AddText(draft, PidRevNumber, core.Revision);
            if (extended.TotalEditingTime is { } editing)
            {
                if (editing < TimeSpan.Zero)
                {
                    Skipped("editTime");
                }
                else
                {
                    draft.Model[PidEditTime] = OleValue.ForFileTime(editing.Ticks);
                }
            }

            AddDate(draft, PidLastPrinted, core.LastPrinted, "lastPrinted");
            AddDate(draft, PidCreateTime, core.Created, "created");
            AddDate(draft, PidLastSaveTime, core.Modified, "modified");
            AddInt(draft, PidPageCount, extended.Pages);
            AddInt(draft, PidWordCount, extended.Words);
            AddInt(draft, PidCharCount, extended.Characters);
            AddText(draft, PidAppName, extended.Application);
            AddInt(draft, PidDocSecurity, extended.DocSecurity);

            // The thumbnail replaces the one the file had; without one, the file's own stays unless the options say no thumbnail.
            if (!writeThumbnail)
            {
                _ = draft.Preserved.RemoveAll(static item => item.Entry.PropertyId == ThumbnailPropertyId);
            }
            else if (thumbnail is { Data.IsEmpty: false } rendered)
            {
                draft.Model[ThumbnailPropertyId] = rendered.ToValue();
            }
        }

        // ---- Document summary information ----

        private void FillDocumentSummary(DocumentProperties properties, SectionDraft draft)
        {
            CoreProperties core = properties.Core;
            ExtendedProperties extended = properties.Extended;
            AddText(draft, PidCategory, core.Category);
            AddText(draft, PidPresentationFormat, extended.PresentationFormat);
            AddInt(draft, PidLineCount, extended.Lines);
            AddInt(draft, PidParagraphCount, extended.Paragraphs);
            AddInt(draft, PidSlideCount, extended.Slides);
            AddInt(draft, PidNoteCount, extended.Notes);
            AddInt(draft, PidHiddenCount, extended.HiddenSlides);
            AddInt(draft, PidMultimediaClipCount, extended.MultimediaClips);
            AddBoolean(draft, PidScale, extended.ScaleCrop);
            if (extended.HeadingPairs.Count > 0)
            {
                var elements = new List<OleValue>(extended.HeadingPairs.Count * 2);
                foreach (HeadingPair pair in extended.HeadingPairs)
                {
                    elements.Add(Text(pair.Name));
                    elements.Add(OleValue.ForInteger(OleVarType.I4, pair.Count));
                }

                draft.Model[PidHeadingPair] = OleValue.ForVector((ushort)(OleVarType.Vector | OleVarType.Variant), elements);
            }

            if (extended.TitlesOfParts.Count > 0)
            {
                var titles = new List<OleValue>(extended.TitlesOfParts.Count);
                foreach (string title in extended.TitlesOfParts)
                {
                    titles.Add(Text(title));
                }

                draft.Model[PidDocParts] = OleValue.ForVector((ushort)(OleVarType.Vector | OleVarType.LpStr), titles);
            }

            AddText(draft, PidManager, extended.Manager);
            AddText(draft, PidCompany, extended.Company);
            AddBoolean(draft, PidLinksDirty, extended.LinksUpToDate is { } upToDate ? !upToDate : null);
            AddInt(draft, PidCharactersWithSpaces, extended.CharactersWithSpaces);
            AddBoolean(draft, PidSharedDoc, extended.SharedDoc);
            AddText(draft, PidLinkBase, extended.HyperlinkBase);
            AddBoolean(draft, PidHyperlinksChanged, extended.HyperlinksChanged);
            if (extended.AppVersion is { } version)
            {
                if (TryParseVersion(version, out int bits))
                {
                    draft.Model[PidVersion] = OleValue.ForInteger(OleVarType.I4, bits);
                }
                else
                {
                    Skipped("appVersion");
                }
            }

            AddText(draft, PidContentType, core.ContentType);
            AddText(draft, PidContentStatus, core.ContentStatus);
            AddText(draft, PidLanguage, core.Language);
        }

        // ---- User-defined properties ----

        private void FillUserDefined(DocumentProperties properties, SectionDraft draft)
        {
            // The identifiers of the preserved properties stay; a custom property keeps its own unless a preserved one has it.
            var used = new HashSet<uint>();
            uint highest = 1;
            foreach (PreservedItem item in draft.Preserved)
            {
                _ = used.Add(item.Entry.PropertyId);
                highest = Math.Max(highest, item.Entry.PropertyId);
                if (item.Entry.Name is { Length: > 0 } preservedName)
                {
                    draft.Names[item.Entry.PropertyId] = preservedName;
                }
            }

            foreach (CustomProperty property in properties.Custom)
            {
                highest = Math.Max(highest, (uint)Math.Max(property.Pid, 0));
            }

            uint next = highest + 1;
            foreach (CustomProperty property in properties.Custom)
            {
                if (!TryMapValue(property.Value, out OleValue? value, out string? reason))
                {
                    Skipped("custom:" + reason);
                    continue;
                }

                if (property.LinkTarget is not null)
                {
                    Skipped("linkTarget");
                }

                uint id;
                if (property.Pid >= 2 && used.Add((uint)property.Pid))
                {
                    id = (uint)property.Pid;
                }
                else
                {
                    while (!used.Add(next))
                    {
                        next++;
                    }

                    id = next++;
                }

                if (id >= FirstReservedId)
                {
                    Skipped("custom:identifier");
                    continue;
                }

                draft.Model[id] = value!;
                draft.Names[id] = property.Name;
            }
        }

        private static bool TryMapValue(PropertyValue value, out OleValue? result, out string? reason)
        {
            reason = null;
            result = null;
            switch (value.Kind)
            {
                case PropertyValueKind.String:
                    _ = value.TryGet(out string? text);
                    result = Text(text ?? string.Empty);
                    break;
                case PropertyValueKind.Int32:
                    _ = value.TryGet(out int int32);
                    result = OleValue.ForInteger(OleVarType.I4, int32);
                    break;
                case PropertyValueKind.Int64:
                    _ = value.TryGet(out long int64);
                    result = OleValue.ForInteger(OleVarType.I8, int64);
                    break;
                case PropertyValueKind.UInt32:
                    _ = value.TryGet(out uint uint32);
                    result = OleValue.ForInteger(OleVarType.UI4, uint32);
                    break;
                case PropertyValueKind.UInt64:
                    _ = value.TryGet(out ulong uint64);
                    result = OleValue.ForInteger(OleVarType.UI8, unchecked((long)uint64));
                    break;
                case PropertyValueKind.Double:
                    _ = value.TryGet(out double real);
                    result = OleValue.ForReal(OleVarType.R8, real);
                    break;
                case PropertyValueKind.Single:
                    _ = value.TryGet(out float single);
                    result = OleValue.ForReal(OleVarType.R4, single);
                    break;
                case PropertyValueKind.Decimal:
                    _ = value.TryGet(out decimal number);
                    result = OleValue.ForBytes(OleVarType.DecimalNumber, EncodeDecimal(number));
                    break;
                case PropertyValueKind.Currency:
                    _ = value.TryGetCurrency(out decimal amount);
                    result = OleValue.ForInteger(OleVarType.Cy, decimal.ToInt64(amount * 10_000m));
                    break;
                case PropertyValueKind.Boolean:
                    _ = value.TryGet(out bool flag);
                    result = OleValue.ForBoolean(flag);
                    break;
                case PropertyValueKind.DateTime:
                    _ = value.TryGet(out DateTimeOffset date);
                    if (date.UtcTicks < FileTimeEpochTicks)
                    {
                        reason = "fileTime";
                        return false;
                    }

                    result = OleValue.ForFileTime(OleValue.ToFileTime(date));
                    break;
                case PropertyValueKind.Guid:
                    _ = value.TryGet(out Guid guid);
                    result = OleValue.ForClassId(guid);
                    break;
                case PropertyValueKind.Blob:
                    _ = value.TryGet(out ReadOnlyMemory<byte> blob);
                    result = OleValue.ForBytes(OleVarType.Blob, blob.ToArray());
                    break;
                case PropertyValueKind.Error:
                    _ = value.TryGetError(out uint code);
                    result = OleValue.ForInteger(OleVarType.Error, code);
                    break;
                default:
                    reason = value.Kind == PropertyValueKind.Raw ? "raw" : "kind";
                    return false;
            }

            return true;
        }

        // A DECIMAL (tagDEC): 2 reserved bytes, the scale, the sign (0x80 for negative), then Hi32, Lo32 and Mid32. The first four bytes are
        // the flags word of decimal.GetBits, and the others are its words 2 (high), 0 (low) and 1 (middle).
        private static byte[] EncodeDecimal(decimal value)
        {
            Span<int> bits = stackalloc int[4];
            _ = decimal.GetBits(value, bits);
            byte[] bytes = new byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, bits[3]);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(4), bits[2]);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(8), bits[0]);
            BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), bits[1]);
            return bytes;
        }

        // ---- Preserved properties ----

        private void DistributePreserved(DocumentProperties properties, SectionDraft summary, SectionDraft documentSummary, SectionDraft userDefined)
        {
            PreservedContent? preserved = properties.PreservedOrNull;
            if (preserved is null)
            {
                return;
            }

            foreach (PreservedPayload payload in preserved)
            {
                if (payload.Format != PreservedFormat.Ppt || payload.Kind != PreservedKind.Record
                    || !payload.IsBinary || !string.Equals(payload.LocalName, PropertySetMapper.PreservedRecordName, StringComparison.Ordinal))
                {
                    continue;
                }

                if (!PropertySetMapper.TryDecodePreserved(payload.Data.Span, out PreservedPropertyEntry entry) || entry.Raw.Length < 4
                    || entry.PropertyId is PropertySetReader.DictionaryId or PropertySetReader.CodePageId)
                {
                    _partName = PptStreamSet.DocumentSummaryInformationName;
                    Skipped("preservedProperty");
                    continue;
                }

                SectionDraft? target = entry.FormatId == summary.FormatId ? summary
                    : entry.FormatId == documentSummary.FormatId ? documentSummary
                    : entry.FormatId == userDefined.FormatId ? userDefined
                    : null;
                if (target is null)
                {
                    DropPreserved(entry.FormatId);
                    continue;
                }

                target.Preserved.Add(new PreservedItem(entry, Decode(entry)));
            }
        }

        private void DropPreserved(Guid formatId)
        {
            string name = formatId.ToString("D", CultureInfo.InvariantCulture);
            _ = _losses.Report(
                DiagnosticDescriptors.ContentNotConvertible,
                ConversionLossKind.Dropped,
                LossSeverity.Minor,
                "properties.section",
                "omitted: the property set has a fixed number of sections",
                stream: PptStreamSet.DocumentSummaryInformationName,
                arguments: [new("kind", "PropertySection"), new("name", name)],
                key: PptStreamSet.DocumentSummaryInformationName + ":section:" + name);
        }

        // Decodes a preserved raw value with the code page of the section it came from, through the reader that read it; null for a value
        // the reader does not interpret.
        private OleValue? Decode(PreservedPropertyEntry entry)
        {
            int codePage = entry.CodePage is >= 0 and <= ushort.MaxValue && PropertySetWriter.GetEncoding(entry.CodePage, strict: false) is not null
                ? entry.CodePage
                : PropertySetReader.DefaultCodePage;
            var section = new OlePropertySection(entry.FormatId, 0, codePage, true, null);
            section.Add(new OleProperty(entry.PropertyId, 0, null, entry.Raw));
            byte[] bytes = PropertySetWriter.Write(
                new OlePropertySetStream(0, 0, Guid.Empty, [section]),
                _silent,
                _partName,
                _limits.MaxPropertiesPerPropertySet);
            OlePropertySetStream? read = PropertySetReader.Read(bytes, _partName, _silent, _limits.MaxPropertiesPerPropertySet);
            return read is { Sections.Count: 1 } && read.Sections[0].TryGetProperty(entry.PropertyId, out OleProperty property) ? property.Value : null;
        }

        // ---- Sections ----

        // Chooses the code page of the section from every string it holds, and builds the section.
        private OlePropertySection Finish(SectionDraft draft)
        {
            var texts = new List<string>();
            foreach (OleValue value in draft.Model.Values)
            {
                CollectText(value, texts);
            }

            var kept = new List<PreservedItem>(draft.Preserved.Count);
            var seen = new HashSet<uint>();
            foreach (PreservedItem item in draft.Preserved)
            {
                uint id = item.Entry.PropertyId;
                if (draft.Model.ContainsKey(id) || !seen.Add(id))
                {
                    continue;
                }

                kept.Add(item);
                if (item.Decoded is not null)
                {
                    CollectText(item.Decoded, texts);
                }
            }

            foreach (string name in draft.Names.Values)
            {
                texts.Add(name);
            }

            int codePage = PropertySetWriter.SelectCodePage(_sourceCodePage, texts);
            bool unicode = codePage == PropertySetWriter.UnicodeCodePage;
            var section = new OlePropertySection(draft.FormatId, 0, codePage, true, draft.Names.Count > 0 ? draft.Names : null);
            foreach ((uint id, OleValue value) in draft.Model)
            {
                section.Add(new OleProperty(id, 0, unicode ? Widen(value) : value, default));
            }

            foreach (PreservedItem item in kept)
            {
                PreservedPropertyEntry entry = item.Entry;
                bool verbatim = item.Decoded is null || entry.CodePage == codePage || !HoldsText(item.Decoded);
                section.Add(verbatim
                    ? new OleProperty(entry.PropertyId, 0, null, entry.Raw)
                    : new OleProperty(entry.PropertyId, 0, unicode ? Widen(item.Decoded!) : item.Decoded, default));
            }

            return section;
        }

        // ---- Model values ----

        private static OleValue Text(string text)
        {
            int nul = text.IndexOf('\0', StringComparison.Ordinal);
            return OleValue.ForText(OleVarType.LpStr, nul < 0 ? text : text[..nul]);
        }

        private static void AddText(SectionDraft draft, uint id, string? value)
        {
            if (value is not null)
            {
                draft.Model[id] = Text(value);
            }
        }

        private static void AddInt(SectionDraft draft, uint id, int? value)
        {
            if (value is { } number)
            {
                draft.Model[id] = OleValue.ForInteger(OleVarType.I4, number);
            }
        }

        private static void AddBoolean(SectionDraft draft, uint id, bool? value)
        {
            if (value is { } flag)
            {
                draft.Model[id] = OleValue.ForBoolean(flag);
            }
        }

        private void AddDate(SectionDraft draft, uint id, DateTimeOffset? value, string name)
        {
            if (value is not { } date)
            {
                return;
            }

            if (date.UtcTicks < FileTimeEpochTicks)
            {
                Skipped(name);
                return;
            }

            draft.Model[id] = OleValue.ForFileTime(OleValue.ToFileTime(date));
        }

        // "16.0000" is major 16, minor 0: the high and low 16 bits of the VERSION property. "16" is "16.0".
        private static bool TryParseVersion(string text, out int bits)
        {
            bits = 0;
            int dot = text.IndexOf('.', StringComparison.Ordinal);
            string major = dot < 0 ? text : text[..dot];
            string minor = dot < 0 ? "0" : text[(dot + 1)..];
            if (!ushort.TryParse(major, NumberStyles.None, CultureInfo.InvariantCulture, out ushort high)
                || !ushort.TryParse(minor, NumberStyles.None, CultureInfo.InvariantCulture, out ushort low))
            {
                return false;
            }

            bits = unchecked((int)(((uint)high << 16) | low));
            return true;
        }

        // ---- Strings ----

        private static void CollectText(OleValue value, List<string> texts)
        {
            if (value.Kind == OleValueKind.Text)
            {
                texts.Add(value.Text ?? string.Empty);
            }
            else if (value.Kind == OleValueKind.Vector && value.Items is { } items)
            {
                foreach (OleValue item in items)
                {
                    CollectText(item, texts);
                }
            }
        }

        private static bool HoldsText(OleValue value)
        {
            if (value.Kind == OleValueKind.Text)
            {
                return true;
            }

            if (value.Kind == OleValueKind.Vector && value.Items is { } items)
            {
                foreach (OleValue item in items)
                {
                    if (HoldsText(item))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        // VT_LPSTR becomes VT_LPWSTR, in vectors too: a Unicode section has no use for code-page strings, and the length of a VT_LPWSTR is
        // unambiguous where that of a VT_LPSTR in code page 1200 is not.
        private static OleValue Widen(OleValue value)
        {
            if (value.Kind == OleValueKind.Text && value.VarType == OleVarType.LpStr)
            {
                return OleValue.ForText(OleVarType.LpWStr, value.Text ?? string.Empty);
            }

            if (value.Kind == OleValueKind.Vector && value.Items is { } items)
            {
                var widened = new List<OleValue>(items.Count);
                foreach (OleValue item in items)
                {
                    widened.Add(Widen(item));
                }

                ushort varType = value.VarType == (OleVarType.Vector | OleVarType.LpStr)
                    ? (ushort)(OleVarType.Vector | OleVarType.LpWStr)
                    : value.VarType;
                return OleValue.ForVector(varType, widened);
            }

            return value;
        }

        // ---- Diagnostics ----

        private void Skipped(string reason)
        {
            if (!_reporter.IsEnabled(DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped))
            {
                return;
            }

            _reporter.Report(
                DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped,
                new DiagnosticLocation(PartName: _partName),
                default,
                string.Create(CultureInfo.InvariantCulture, $"{_partName}:write:{reason}"));
        }
    }
}
