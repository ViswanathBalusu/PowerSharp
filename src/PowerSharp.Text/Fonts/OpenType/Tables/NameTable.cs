// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts.OpenType.Tables;

/// <summary>The name IDs of OpenType that font loading reads (OpenType 1.9.1, "Name IDs").</summary>
internal static class NameIds
{
    /// <summary>Name ID 0: copyright notice.</summary>
    public const int Copyright = 0;

    /// <summary>Name ID 1: the family name.</summary>
    public const int FamilyName = 1;

    /// <summary>Name ID 2: the subfamily name.</summary>
    public const int SubfamilyName = 2;

    /// <summary>Name ID 3: the unique font identifier.</summary>
    public const int UniqueId = 3;

    /// <summary>Name ID 4: the full font name.</summary>
    public const int FullName = 4;

    /// <summary>Name ID 5: the version string.</summary>
    public const int Version = 5;

    /// <summary>Name ID 6: the PostScript name.</summary>
    public const int PostScriptName = 6;

    /// <summary>Name ID 16: the typographic family name.</summary>
    public const int TypographicFamilyName = 16;

    /// <summary>Name ID 17: the typographic subfamily name.</summary>
    public const int TypographicSubfamilyName = 17;

    /// <summary>Name ID 21: the WWS family name.</summary>
    public const int WwsFamilyName = 21;

    /// <summary>Name ID 22: the WWS subfamily name.</summary>
    public const int WwsSubfamilyName = 22;

    /// <summary>Name ID 25: the variations PostScript name prefix.</summary>
    public const int VariationsPostScriptNamePrefix = 25;
}

/// <summary>One decoded record of the <c>name</c> table.</summary>
/// <param name="PlatformId">The platform: 0 (Unicode), 1 (Macintosh) or 3 (Windows).</param>
/// <param name="EncodingId">The platform-specific encoding.</param>
/// <param name="LanguageId">The platform-specific language: a Windows LCID, a Macintosh language code, or 0x8000 and above for an index into the language tags of a version 1 table.</param>
/// <param name="NameId">The name ID, see <see cref="NameIds"/>.</param>
/// <param name="LanguageTag">The BCP 47 language tag of a version 1 table that <paramref name="LanguageId"/> refers to; otherwise <see langword="null"/>.</param>
/// <param name="Value">The decoded text, without trailing NUL characters.</param>
internal readonly record struct NameRecord(ushort PlatformId, ushort EncodingId, ushort LanguageId, ushort NameId, string? LanguageTag, string Value)
{
    /// <summary>Gets a value indicating whether the language is English: Windows primary language 0x09 (any sublanguage), or Macintosh language 0.</summary>
    public bool IsEnglish => PlatformId switch
    {
        3 => LanguageId < 0x8000 && (LanguageId & 0x03FF) == 0x09,
        1 => LanguageId == 0,
        _ => false,
    };

    /// <summary>Gets a value indicating whether the record is on the Windows platform with the language 0x0409 (English, United States).</summary>
    public bool IsWindowsEnUs => PlatformId == 3 && LanguageId == 0x0409;
}

/// <summary>
/// The naming table <c>name</c> (OpenType 1.9.1, "name"; chapter 12 section 4.1 and 6.1.3, FR-LYT-008): every name record that can be
/// decoded, for every language, and the choice of one name per name ID.
/// </summary>
/// <remarks>
/// <para>
/// Versions 0 and 1 are read; version 1 adds the language tags that <see cref="NameRecord.LanguageTag"/> exposes. Records on the
/// platforms 3 (encodings 0, 1 and 10) and 0 (every encoding) are UTF-16BE; platform 1 encoding 0 is Mac OS Roman through the built-in
/// <see cref="MacRomanEncoding"/>. Other records (other Macintosh scripts, the Windows CJK code pages, ISO and custom platforms) are
/// not decoded and skipped. A record whose string lies outside the storage, an odd UTF-16 length and a record count that does not fit
/// are repaired by skipping or cutting (FR-LYT-024); each kind is one PS1202 per table. A table shorter than its header or with
/// storage outside the table is ignored (<see langword="null"/>, PS1202).
/// </para>
/// <para>
/// <see cref="TryGetName(int, out string)"/> picks deterministically (section 6.1.3): Windows language 0x0409, then any other English
/// Windows language, then any other Windows language, then the Unicode platform, then Macintosh English, then any other Macintosh
/// language. Ties go to the lower language ID, then the lower encoding ID, then the earlier record. The table is immutable and
/// thread-safe.
/// </para>
/// </remarks>
internal sealed class NameTable
{
    private const int HeaderLength = 6;
    private const int RecordLength = 12;
    private const int FirstLanguageTagId = 0x8000;

    private readonly NameRecord[] _records;

    private NameTable(int format, NameRecord[] records)
    {
        Format = format;
        _records = records;
    }

    /// <summary>Gets the table format as read: 0 or 1.</summary>
    public int Format { get; }

    /// <summary>Gets the decoded records in the order of the table.</summary>
    public IReadOnlyList<NameRecord> Records => _records;

    /// <summary>Gets the family name (name ID 1), or <see langword="null"/>.</summary>
    public string? FamilyName => Find(NameIds.FamilyName);

    /// <summary>Gets the subfamily name (name ID 2), or <see langword="null"/>.</summary>
    public string? SubfamilyName => Find(NameIds.SubfamilyName);

    /// <summary>Gets the full name (name ID 4), or <see langword="null"/>.</summary>
    public string? FullName => Find(NameIds.FullName);

    /// <summary>Gets the PostScript name (name ID 6), or <see langword="null"/>.</summary>
    public string? PostScriptName => Find(NameIds.PostScriptName);

    /// <summary>Gets the typographic family name (name ID 16), or <see langword="null"/>.</summary>
    public string? TypographicFamilyName => Find(NameIds.TypographicFamilyName);

    /// <summary>Gets the typographic subfamily name (name ID 17), or <see langword="null"/>.</summary>
    public string? TypographicSubfamilyName => Find(NameIds.TypographicSubfamilyName);

    /// <summary>Gets the WWS family name (name ID 21), or <see langword="null"/>.</summary>
    public string? WwsFamilyName => Find(NameIds.WwsFamilyName);

    /// <summary>Gets the WWS subfamily name (name ID 22), or <see langword="null"/>.</summary>
    public string? WwsSubfamilyName => Find(NameIds.WwsSubfamilyName);

    /// <summary>Gets the variations PostScript name prefix (name ID 25), or <see langword="null"/>.</summary>
    public string? VariationsPostScriptNamePrefix => Find(NameIds.VariationsPostScriptNamePrefix);

    /// <summary>Reads the <c>name</c> table of a face.</summary>
    /// <param name="directory">The directory of the face.</param>
    /// <param name="reporter">The reporter.</param>
    /// <returns>The table, or <see langword="null"/> when the face has none or it is unusable (PS1202).</returns>
    public static NameTable? Load(SfntDirectory directory, DiagnosticsReporter reporter)
    {
        return TableDiagnostics.TryOpen(directory, SfntTag.Name, reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            ? Parse(data.Span, diagnostics)
            : null;
    }

    /// <summary>Parses the table.</summary>
    /// <param name="data">The bytes of the table.</param>
    /// <param name="diagnostics">Where faults go.</param>
    /// <returns>The table, or <see langword="null"/> when the header is cut off or the string storage lies outside the table (PS1202).</returns>
    public static NameTable? Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        if (data.Length < HeaderLength)
        {
            diagnostics.Fault(0, "The name table is shorter than its header and is ignored.");
            return null;
        }

        var reader = new FontDataReader(data);
        int format = reader.ReadUInt16();
        int count = reader.ReadUInt16();
        int storageOffset = reader.ReadUInt16();
        if (format > 1)
        {
            diagnostics.Fault(0, "The name table format is above 1; it is read as format 0.");
        }

        if (storageOffset > data.Length)
        {
            diagnostics.Fault(4, "The string storage of the name table lies outside the table; the table is ignored.");
            return null;
        }

        int fit = (data.Length - HeaderLength) / RecordLength;
        bool allRecordsFit = count <= fit;
        if (!allRecordsFit)
        {
            diagnostics.Fault(data.Length, "The name records do not fit in the table; the records that are missing are dropped.");
            count = fit;
        }

        string?[] languageTags = format == 1 && allRecordsFit ? ReadLanguageTags(data, HeaderLength + (count * RecordLength), storageOffset, diagnostics) : [];

        var records = new List<NameRecord>(count);
        int outside = 0;
        int unsupported = 0;
        int malformed = 0;
        int firstOutside = -1;
        for (int i = 0; i < count; i++)
        {
            int position = HeaderLength + (i * RecordLength);
            ushort platform = reader.ReadUInt16();
            ushort encoding = reader.ReadUInt16();
            ushort language = reader.ReadUInt16();
            ushort nameId = reader.ReadUInt16();
            int length = reader.ReadUInt16();
            int offset = reader.ReadUInt16();

            if (!FontDataReader.IsRangeValid(data.Length, (long)storageOffset + offset, length))
            {
                outside++;
                firstOutside = firstOutside < 0 ? position : firstOutside;
                continue;
            }

            ReadOnlySpan<byte> raw = data.Slice(storageOffset + offset, length);
            string? value = Decode(platform, encoding, raw, ref malformed);
            if (value is null)
            {
                unsupported++;
                continue;
            }

            string? tag = language >= FirstLanguageTagId && language - FirstLanguageTagId < languageTags.Length ? languageTags[language - FirstLanguageTagId] : null;
            records.Add(new NameRecord(platform, encoding, language, nameId, tag, value));
        }

        if (outside > 0)
        {
            diagnostics.Fault(firstOutside, "Name records point outside the string storage and are skipped.");
        }

        if (malformed > 0)
        {
            diagnostics.Fault(storageOffset, "Name records have an odd UTF-16 length; the last byte is dropped.");
        }

        if (unsupported > 0)
        {
            diagnostics.Fault(HeaderLength, "Name records in encodings that are not decoded (other than UTF-16 and Mac OS Roman) are skipped.");
        }

        return new NameTable(format, [.. records]);
    }

    /// <summary>Finds the name of a name ID by the preference order of the type.</summary>
    /// <param name="nameId">The name ID.</param>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a record exists.</returns>
    public bool TryGetName(int nameId, [NotNullWhen(true)] out string? value)
    {
        value = Find(nameId);
        return value is not null;
    }

    /// <summary>Finds the name of a name ID for a language, by the preference order of the type among that language's records.</summary>
    /// <param name="nameId">The name ID.</param>
    /// <param name="platformId">The platform of the language ID.</param>
    /// <param name="languageId">The language ID of that platform.</param>
    /// <param name="value">The text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when a record exists.</returns>
    public bool TryGetName(int nameId, int platformId, int languageId, [NotNullWhen(true)] out string? value)
    {
        int best = -1;
        for (int i = 0; i < _records.Length; i++)
        {
            NameRecord record = _records[i];
            if (record.NameId == nameId && record.PlatformId == platformId && record.LanguageId == languageId
                && (best < 0 || record.EncodingId < _records[best].EncodingId))
            {
                best = i;
            }
        }

        value = best >= 0 ? _records[best].Value : null;
        return best >= 0;
    }

    /// <summary>Gets the records of a name ID in the order of the table; one per language and encoding.</summary>
    /// <param name="nameId">The name ID.</param>
    /// <returns>The records; empty when there is none.</returns>
    public IReadOnlyList<NameRecord> GetRecords(int nameId)
    {
        var list = new List<NameRecord>();
        foreach (NameRecord record in _records)
        {
            if (record.NameId == nameId)
            {
                list.Add(record);
            }
        }

        return list;
    }

    private static string?[] ReadLanguageTags(ReadOnlySpan<byte> data, int position, int storageOffset, in TableDiagnostics diagnostics)
    {
        var reader = new FontDataReader(data);
        reader.Seek(position);
        int tagCount = reader.ReadUInt16();
        if (reader.IsFaulted || !reader.CheckCount(tagCount, 4))
        {
            diagnostics.Fault(position, "The language tag records of the name table are cut off and ignored.");
            return [];
        }

        string?[] tags = new string?[tagCount];
        bool bad = false;
        for (int i = 0; i < tagCount; i++)
        {
            int length = reader.ReadUInt16();
            int offset = reader.ReadUInt16();
            if (!FontDataReader.IsRangeValid(data.Length, (long)storageOffset + offset, length) || (length & 1) != 0)
            {
                bad = true;
                continue;
            }

            tags[i] = DecodeUtf16(data.Slice(storageOffset + offset, length));
        }

        if (bad)
        {
            diagnostics.Fault(position, "Language tags of the name table lie outside the string storage or have an odd length and are ignored.");
        }

        return tags;
    }

    private static string? Decode(ushort platform, ushort encoding, ReadOnlySpan<byte> raw, ref int malformed)
    {
        switch (platform)
        {
            case 0:
            case 3 when encoding is 0 or 1 or 10:
                if ((raw.Length & 1) != 0)
                {
                    malformed++;
                    raw = raw.Slice(0, raw.Length - 1);
                }

                return DecodeUtf16(raw);
            case 1 when encoding == 0:
                return MacRomanEncoding.GetString(raw).TrimEnd('\0');
            default:
                return null;
        }
    }

    private static string DecodeUtf16(ReadOnlySpan<byte> raw)
    {
        return Encoding.BigEndianUnicode.GetString(raw).TrimEnd('\0');
    }

    private string? Find(int nameId)
    {
        int best = -1;
        for (int i = 0; i < _records.Length; i++)
        {
            if (_records[i].NameId == nameId && (best < 0 || IsPreferred(_records[i], _records[best])))
            {
                best = i;
            }
        }

        return best >= 0 ? _records[best].Value : null;
    }

    private static bool IsPreferred(in NameRecord candidate, in NameRecord current)
    {
        int candidateRank = Rank(candidate);
        int currentRank = Rank(current);
        if (candidateRank != currentRank)
        {
            return candidateRank < currentRank;
        }

        if (candidate.LanguageId != current.LanguageId)
        {
            return candidate.LanguageId < current.LanguageId;
        }

        return candidate.EncodingId < current.EncodingId;
    }

    private static int Rank(in NameRecord record)
    {
        if (record.PlatformId == 3)
        {
            return record.IsWindowsEnUs ? 0 : record.IsEnglish ? 1 : 2;
        }

        if (record.PlatformId == 0)
        {
            return 3;
        }

        return record.IsEnglish ? 4 : 5;
    }
}
