// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType;

/// <summary>
/// The tolerant-mode checks of font loading that the table parsers do not make themselves (chapter 12 section 4.1, FR-LYT-024,
/// FR-LYT-028): recognizing font formats that are not read, so that they are skipped with PS1201 and a reason, and verifying table
/// checksums, whose mismatch is repaired by ignoring the checksum and reported with PS1202.
/// </summary>
/// <remarks>
/// <para>
/// The other repairs of FR-LYT-024 live where the faults are found and are reported there: an unordered <c>loca</c> in
/// <see cref="Tables.LocaTable"/>, a short <c>hmtx</c> in <see cref="Tables.HmtxTable"/>, malformed <c>cmap</c> format 4 segments in
/// the <c>cmap</c> subtable reader and undecodable name records in <see cref="Tables.NameTable"/>. A checksum is verified when a face
/// first reads the table, so that opening a face still reads only its small tables (FR-LYT-003), and tables a face never reads (the
/// hinting tables of FR-LYT-027 among them) are never verified.
/// </para>
/// </remarks>
internal static class FontRepair
{
    /// <summary>The number of bytes at the start of the data that <see cref="DescribeUnsupportedFormat"/> looks at.</summary>
    public const int SignatureLength = 36;

    /// <summary>
    /// Recognizes font data in a format that is not read (FR-LYT-028, FR-LYT-029): Type 1 (PFA and PFB), BDF and PCF bitmap fonts, Mac
    /// resource-fork fonts (a resource fork or <c>.dfont</c>, and AppleSingle and AppleDouble files), WOFF, WOFF 2.0 and Embedded OpenType.
    /// </summary>
    /// <param name="start">The first bytes of the data, up to <see cref="SignatureLength"/>.</param>
    /// <returns>A sentence that names the format and says that the data is skipped; <see langword="null"/> for any other data.</returns>
    public static string? DescribeUnsupportedFormat(ReadOnlySpan<byte> start)
    {
        if (start.Length >= 2 && start[0] == 0x80 && start[1] is 0x01 or 0x02)
        {
            return "The data is a Type 1 font in PFB format, which is not supported; it is skipped.";
        }

        if (start.StartsWith("%!PS-AdobeFont"u8) || start.StartsWith("%!FontType1"u8))
        {
            return "The data is a Type 1 font in PFA format, which is not supported; it is skipped.";
        }

        if (start.StartsWith("STARTFONT"u8))
        {
            return "The data is a BDF bitmap font, which is not supported; it is skipped.";
        }

        if (start.StartsWith("\u0001fcp"u8))
        {
            return "The data is a PCF bitmap font, which is not supported; it is skipped.";
        }

        if (start.Length >= 4)
        {
            uint signature = BinaryPrimitives.ReadUInt32BigEndian(start);
            switch (signature)
            {
                case 0x00051600:
                case 0x00051607:
                    return "The data is an AppleSingle or AppleDouble file that holds a Mac resource fork; resource-fork fonts are not supported and it is skipped.";
                case 0x00000100:
                    return "The data is a Mac resource fork (or a .dfont file); resource-fork fonts are not supported and it is skipped.";
                case 0x774F4646:
                    return "The data is a WOFF font, which is not decoded yet; it is skipped.";
                case 0x774F4632:
                    return "The data is a WOFF 2.0 font, which is not decoded yet; it is skipped.";
                case 0x00010000:
                case 0x4F54544F:
                case 0x74727565:
                case SfntTag.TrueTypeCollection:
                    // An sfnt font or collection; bytes 34 and 35 lie in its table directory and say nothing about EOT.
                    return null;
            }
        }

        // An EOT header is little-endian and has the magic number 0x504C at offset 34.
        if (start.Length >= SignatureLength && start[34] == 0x4C && start[35] == 0x50)
        {
            return "The data is an Embedded OpenType (EOT) font, which is not decoded yet; it is skipped.";
        }

        return null;
    }

    /// <summary>
    /// Verifies the checksum of a table against its record and reports PS1202 when they differ; the table is used all the same
    /// (FR-LYT-024). For <c>head</c> the <c>checkSumAdjustment</c> field counts as zero. Nothing happens when the face has no such table.
    /// </summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="tag">The tag of the table.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns><see langword="false"/> when the face lists the table and its checksum does not match; otherwise <see langword="true"/>.</returns>
    public static bool CheckChecksum(SfntDirectory directory, uint tag, DiagnosticsReporter reporter)
    {
        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(reporter);
        ReadOnlySpan<SfntTableRecord> records = directory.Records;
        for (int i = 0; i < records.Length; i++)
        {
            SfntTableRecord record = records[i];
            if (record.Tag != tag)
            {
                continue;
            }

            if (!directory.Source.TryGetTable(record, out ReadOnlyMemory<byte> data) || SfntDirectory.VerifyChecksum(record, data.Span))
            {
                return true;
            }

            long recordPosition = directory.DirectoryOffset + SfntDirectory.OffsetTableLength + ((long)i * SfntDirectory.TableRecordLength);
            string structure = "face " + directory.FaceIndex.ToString(CultureInfo.InvariantCulture) + "/" + record.TagText.TrimEnd();
            FontFaults.ReportFault(reporter, directory.Source.Name, recordPosition, structure, "The checksum of the table does not match its table record; the checksum is ignored.");
            return false;
        }

        return true;
    }
}
