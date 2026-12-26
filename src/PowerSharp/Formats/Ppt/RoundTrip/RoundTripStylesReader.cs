// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formats.Pptx.Themes;
using PowerSharp.Primitives;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Ppt.RoundTrip;

/// <summary>Reads the text styles of nine levels, the header and footer defaults, the document flags and the table styles (FR-PPT-285, FR-PPT-286, FR-PPT-288).</summary>
/// <remarks>
/// A program that knows only the binary format can change the text styles of a master and leaves these records as they are. PowerPoint then uses what the binary
/// styles say, so a property of the five binary levels that differs from the record wins over it.
/// </remarks>
internal static class RoundTripStylesReader
{
    private const int BinaryLevels = 5;

    // Margins are rounded to master units of 1587.5 EMU, and an indent is the difference of two of them.
    private const long MarginTolerance = 3176;

    // Sizes are whole points in the binary format.
    private const long SizeTolerance = 12700;

    /// <summary>Gives a slide master the text styles that its records hold.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the master.</param>
    /// <param name="styles">The styles of the master, with what the binary records say.</param>
    /// <returns>Whether the records hold styles.</returns>
    internal static bool ReadTextStyles(RoundTripPayloads payloads, RoundTripRecordSet records, MasterTextStyles styles)
    {
        ArgumentNullException.ThrowIfNull(styles);
        if (ReadStyles(payloads, records, RecordType.RoundTripOArtTextStyles12Atom) is not { } read)
        {
            return false;
        }

        Replace(styles.Title, read.Title);
        Replace(styles.Body, read.Body);
        Replace(styles.Other, read.Other);
        payloads.Use.TextStyles++;
        return true;
    }

    /// <summary>Gives the notes master the text style that its records hold.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the notes master.</param>
    /// <param name="style">The style of the notes master, with what the binary records say.</param>
    /// <returns>Whether the records hold one.</returns>
    internal static bool ReadNotesStyle(RoundTripPayloads payloads, RoundTripRecordSet records, ListStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (ReadStyles(payloads, records, RecordType.RoundTripNotesMasterTextStyles12Atom) is not { } read)
        {
            return false;
        }

        // The notes style stands in the place of the body style.
        Replace(style, read.Body);
        return true;
    }

    /// <summary>Reads which header and footer items the pages of a master show.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="records">The records of the master.</param>
    /// <returns>The items, or <see langword="null"/> without a record.</returns>
    internal static HeaderFooterFlags? ReadHeaderFooterDefaults(RecordReader reader, RoundTripRecordSet records)
    {
        if (ReadByte(reader, records, RecordType.RoundTripHeaderFooterDefaults12Atom) is not { } flags)
        {
            return null;
        }

        return new HeaderFooterFlags(SlideNumber: (flags & 8) != 0, Header: (flags & 4) != 0, Footer: (flags & 2) != 0, DateTime: (flags & 1) != 0);
    }

    /// <summary>Applies the flags of the document.</summary>
    /// <param name="reader">The reader of the stream.</param>
    /// <param name="records">The records in the tag of the document.</param>
    /// <param name="settings">The settings of the presentation.</param>
    internal static void ApplyDocumentFlags(RecordReader reader, RoundTripRecordSet records, PresentationSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (ReadByte(reader, records, RecordType.RoundTripDocFlags12Atom) is { } flags && (flags & 1) == 0)
        {
            settings.AutoCompressPictures = false;
        }
    }

    /// <summary>Reads the table styles of the document.</summary>
    /// <param name="payloads">The reader of payloads.</param>
    /// <param name="records">The records of the document.</param>
    /// <param name="presentation">The presentation that receives them.</param>
    /// <returns>Whether the records hold table styles.</returns>
    internal static bool ReadTableStyles(RoundTripPayloads payloads, RoundTripRecordSet records, Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(records);
        if (records.Find(RecordType.RoundTripCustomTableStyles12Atom) is not { } record)
        {
            return false;
        }

        return payloads.Read(record.Offset, "table styles", () =>
            payloads.Open(records.GetContent(record)).Find("tableStyles") is not { } part
                ? null
                : ThemePartWiring.ScanThenRead(payloads.Context, part, reader => ReadTableStyles(payloads.Context, reader, presentation), out _, out _, out _)) is not null;
    }

    private static Presentation? ReadTableStyles(PptxReadContext context, PptxPartReader reader, Presentation presentation)
    {
        if (reader.MoveToContent() != System.Xml.XmlNodeType.Element || !string.Equals(reader.LocalName, "tblStyleLst", StringComparison.Ordinal))
        {
            return null;
        }

        TableStylesPartReader.Read(context, reader, presentation);
        return presentation;
    }

    private static byte? ReadByte(RecordReader reader, RoundTripRecordSet records, RecordType type)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(records);
        return records.Find(type) is { } record && reader.TryGetBody(record, 1, out ReadOnlySequence<byte> body) ? body.FirstSpan[0] : null;
    }

    private static MasterTextStyles? ReadStyles(RoundTripPayloads payloads, RoundTripRecordSet records, RecordType type)
    {
        ArgumentNullException.ThrowIfNull(payloads);
        ArgumentNullException.ThrowIfNull(records);
        if (records.Find(type) is not { } record)
        {
            return null;
        }

        return payloads.Read(record.Offset, "text styles", () =>
        {
            RoundTripPackage package = payloads.Open(records.GetContent(record));
            if (package.Find("slideMaster") is not { } part)
            {
                return null;
            }

            MasterTextStyles? result = null;
            package.ReadPart(part, (options, shapes) => result = ThemePartWiring.ScanThenRead(
                payloads.Context,
                part,
                reader =>
                {
                    if (reader.MoveToContent() != System.Xml.XmlNodeType.Element || !string.Equals(reader.LocalName, "txStyles", StringComparison.Ordinal))
                    {
                        return null;
                    }

                    var styles = new MasterTextStyles();
                    MasterTextStylesMapper.Read(payloads.Context, reader, styles, null, options.HyperlinkHost, options.BlipHost);
                    return styles;
                },
                out _,
                out _,
                out _));
            return result;
        });
    }

    private static void Replace(ListStyle target, ListStyle read)
    {
        if (read.IsEmpty)
        {
            return;
        }

        for (int level = 0; level < BinaryLevels; level++)
        {
            if (target.GetLevel(level) is { } binary)
            {
                KeepChanges(binary, read.GetOrCreateLevel(level));
            }
        }

        target.CopyFrom(read, null);
    }

    private static void KeepChanges(ParagraphProperties binary, ParagraphProperties read)
    {
        if (binary.Alignment is { } alignment && alignment != (read.Alignment ?? TextAlignment.Left))
        {
            read.Alignment = alignment;
        }

        if (Differs(binary.MarginLeft, read.MarginLeft, 0, MarginTolerance))
        {
            read.MarginLeft = binary.MarginLeft;
        }

        if (Differs(binary.Indent, read.Indent, 0, MarginTolerance))
        {
            read.Indent = binary.Indent;
        }

        const long DefaultSize = 18 * 12700;
        RunProperties old = binary.DefaultRunProperties;
        RunProperties now = read.DefaultRunProperties;
        if (Differs(old.Size, now.Size, DefaultSize, SizeTolerance - 1))
        {
            now.Size = old.Size;
        }

        if (old.Bold is { } bold && bold != (now.Bold ?? false))
        {
            now.Bold = bold;
        }

        if (old.Italic is { } italic && italic != (now.Italic ?? false))
        {
            now.Italic = italic;
        }

        if (old.Underline is { } underline && underline != (now.Underline ?? TextUnderline.None))
        {
            now.Underline = underline;
        }
    }

    private static bool Differs(Length? binary, Length? read, long fallback, long tolerance)
    {
        return binary is { } value && Math.Abs(value.Emu - (read?.Emu ?? fallback)) > tolerance;
    }
}
