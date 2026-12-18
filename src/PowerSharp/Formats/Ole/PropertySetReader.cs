// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ole;

/// <summary>One property of an <see cref="OlePropertySection"/>: its identifier, where it lies and its decoded value.</summary>
/// <param name="Id">The property identifier.</param>
/// <param name="Offset">The offset of the typed value from the start of the stream, for diagnostics.</param>
/// <param name="Value">
/// The decoded value, or <see langword="null"/> when the variant type is one the reader does not interpret (arrays, stream and storage names,
/// vectors of blobs): <paramref name="Raw"/> still holds the bytes, so the caller can preserve the property (FR-PPT-258).
/// </param>
/// <param name="Raw">
/// The bytes of the typed value as they lie in the stream, starting with the 2-byte type and 2 bytes of padding. For a value that was
/// decoded they end at the padding after it; for one that was not they reach to the start of the next property or the end of the section.
/// They are a slice of the data given to <see cref="PropertySetReader"/> and are valid while that data is.
/// </param>
internal readonly record struct OleProperty(uint Id, long Offset, OleValue? Value, ReadOnlyMemory<byte> Raw);

/// <summary>One section of a property set stream: the properties of one format identifier (<c>PropertySet</c>, [MS-OLEPS] section 2.20).</summary>
/// <remarks>
/// The <c>CodePage</c> property (identifier 1) and the dictionary (identifier 0) are not in <see cref="Properties"/>: they are
/// <see cref="CodePage"/> and <see cref="Dictionary"/>.
/// </remarks>
internal sealed class OlePropertySection
{
    private readonly Dictionary<uint, int> _index = [];
    private readonly List<OleProperty> _properties = [];

    /// <summary>Initializes a section.</summary>
    /// <param name="formatId">The format identifier of the section.</param>
    /// <param name="offset">The offset of the section from the start of the stream.</param>
    /// <param name="codePage">The code page that decodes the strings of the section.</param>
    /// <param name="hasCodePage">Whether the section has a <c>CodePage</c> property.</param>
    /// <param name="dictionary">The names of the dictionary by property identifier, or <see langword="null"/> when the section has none.</param>
    internal OlePropertySection(Guid formatId, long offset, int codePage, bool hasCodePage, IReadOnlyDictionary<uint, string>? dictionary)
    {
        FormatId = formatId;
        Offset = offset;
        CodePage = codePage;
        HasCodePage = hasCodePage;
        Dictionary = dictionary;
    }

    /// <summary>Gets the format identifier (<c>FMTID</c>) of the section.</summary>
    internal Guid FormatId { get; }

    /// <summary>Gets the offset of the section from the start of the stream.</summary>
    internal long Offset { get; }

    /// <summary>Gets the code page that decodes the strings of the section: the <c>CodePage</c> property, or 1252 when the section has none.</summary>
    internal int CodePage { get; }

    /// <summary>Gets a value indicating whether the section has a <c>CodePage</c> property.</summary>
    internal bool HasCodePage { get; }

    /// <summary>Gets the names of the properties by identifier, or <see langword="null"/> when the section has no dictionary.</summary>
    internal IReadOnlyDictionary<uint, string>? Dictionary { get; }

    /// <summary>Gets the properties in the order of the section's table, without the dictionary and the code page.</summary>
    internal IReadOnlyList<OleProperty> Properties => _properties;

    /// <summary>Finds a property by identifier.</summary>
    /// <param name="id">The property identifier.</param>
    /// <param name="property">The property, or <see langword="default"/> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the section has the property.</returns>
    internal bool TryGetProperty(uint id, out OleProperty property)
    {
        if (_index.TryGetValue(id, out int at))
        {
            property = _properties[at];
            return true;
        }

        property = default;
        return false;
    }

    internal void Add(OleProperty property)
    {
        _index.Add(property.Id, _properties.Count);
        _properties.Add(property);
    }

    internal bool Contains(uint id)
    {
        return _index.ContainsKey(id);
    }
}

/// <summary>A property set stream: the header and its one or two sections (<c>PropertySetStream</c>, [MS-OLEPS] section 2.21).</summary>
internal sealed class OlePropertySetStream
{
    /// <summary>Initializes a stream.</summary>
    /// <param name="version">The <c>Version</c> field.</param>
    /// <param name="systemIdentifier">The <c>SystemIdentifier</c> field.</param>
    /// <param name="classId">The <c>CLSID</c> field.</param>
    /// <param name="sections">The sections that could be read, in the order of the stream's table.</param>
    internal OlePropertySetStream(ushort version, uint systemIdentifier, Guid classId, IReadOnlyList<OlePropertySection> sections)
    {
        Version = version;
        SystemIdentifier = systemIdentifier;
        ClassId = classId;
        Sections = sections;
    }

    /// <summary>Gets the <c>Version</c> field: 0 or 1.</summary>
    internal ushort Version { get; }

    /// <summary>Gets the <c>SystemIdentifier</c> field.</summary>
    internal uint SystemIdentifier { get; }

    /// <summary>Gets the <c>CLSID</c> field.</summary>
    internal Guid ClassId { get; }

    /// <summary>Gets the sections that could be read.</summary>
    internal IReadOnlyList<OlePropertySection> Sections { get; }

    /// <summary>Finds the first section with a format identifier.</summary>
    /// <param name="formatId">The format identifier.</param>
    /// <returns>The section, or <see langword="null"/> when the stream has none.</returns>
    internal OlePropertySection? FindSection(Guid formatId)
    {
        foreach (OlePropertySection section in Sections)
        {
            if (section.FormatId == formatId)
            {
                return section;
            }
        }

        return null;
    }
}

/// <summary>
/// Reads an [MS-OLEPS] property set stream, such as the <c>\u0005SummaryInformation</c> and <c>\u0005DocumentSummaryInformation</c> streams of a
/// PowerPoint 97-2003 file (FR-PPT-257 to FR-PPT-261, SR-PPT-010).
/// </summary>
/// <remarks>
/// <para>
/// The reader decodes the structure and the types and leaves the meaning of the property identifiers to the caller. A section's strings are
/// decoded with its <c>CodePage</c> property: 1200 is UTF-16LE, 65001 UTF-8, every other code page comes from
/// <see cref="CodePagesEncodingProvider"/> without registering it (FR-PPT-260); a section without the property uses 1252. A code page the
/// provider does not know is reported as PS2224 and 1252 is used instead. Dictionary names are decoded the same way, and
/// <c>VT_LPWSTR</c> is always UTF-16LE.
/// </para>
/// <para>
/// A <c>CodePageString</c> states its size in bytes, terminator included; in a section whose code page is 1200 the size must be even.
/// [MS-OLEPS] does not say in its text whether that size counts bytes or characters for code page 1200; bytes is the reading that agrees with
/// the other code pages and is the one implemented. Text is cut at its first NUL character.
/// </para>
/// <para>
/// Every offset and size is checked against the section before it is used and nothing is allocated from a count before the count is checked
/// against the bytes that remain, so damaged input never reads outside its buffer (FR-PPT-261). A property whose offset, size or content is
/// invalid is skipped with PS2224 and the rest of the section is kept. A header that is not a property set ends the read with PS2224 and no
/// stream. The number of properties of a section and the number of elements of a vector are bounded by <c>maxProperties</c>
/// (<see cref="PptLimits.MaxPropertiesPerPropertySet"/>), which stops the load with <see cref="ResourceLimitExceededException"/> when a
/// section states more.
/// </para>
/// </remarks>
internal static class PropertySetReader
{
    /// <summary>The <c>ByteOrder</c> of a little-endian property set stream.</summary>
    internal const ushort ByteOrderMark = 0xFFFE;

    /// <summary>The code page of a section without a <c>CodePage</c> property: Windows ANSI Latin 1.</summary>
    internal const int DefaultCodePage = 1252;

    /// <summary>The identifier of the dictionary property.</summary>
    internal const uint DictionaryId = 0;

    /// <summary>The identifier of the <c>CodePage</c> property.</summary>
    internal const uint CodePageId = 1;

    private const int HeaderLength = 28;
    private const int SectionEntryLength = 20;
    private const int MaxSections = 16;
    private const int MaxVariantDepth = 4;
    private const int CodePageUnicode = 1200;
    private const int CodePageBigEndianUnicode = 1201;
    private const int CodePageUtf8 = 65001;
    private const int CodePageAscii = 20127;
    private const int CodePageLatin1 = 28591;

    /// <summary>
    /// Reads a property set stream.
    /// </summary>
    /// <param name="data">The whole stream. The properties keep slices of it (<see cref="OleProperty.Raw"/>).</param>
    /// <param name="partName">The name of the stream, for diagnostics.</param>
    /// <param name="reporter">The reporter of the load operation, for PS2224.</param>
    /// <param name="maxProperties">The most properties of a section and the most elements of a vector.</param>
    /// <returns>The stream, or <see langword="null"/> when the header is not that of a property set (PS2224 was reported).</returns>
    /// <exception cref="ArgumentNullException"><paramref name="partName"/> or <paramref name="reporter"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxProperties"/> is not positive.</exception>
    /// <exception cref="ResourceLimitExceededException">A section states more properties than <paramref name="maxProperties"/>.</exception>
    internal static OlePropertySetStream? Read(ReadOnlyMemory<byte> data, string partName, DiagnosticsReporter reporter, int maxProperties)
    {
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxProperties, 0);

        var context = new ReadContext(data, partName, reporter, maxProperties);
        return context.ReadStream();
    }

    private enum ReadStatus
    {
        Ok,
        Invalid,
        Unsupported,
    }

    private sealed class ReadContext
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly string _partName;
        private readonly DiagnosticsReporter _reporter;
        private readonly int _maxProperties;

        // The state of the section being read.
        private long _sectionOffset;
        private Encoding _encoding = Encoding.Latin1;
        private bool _unicodeSection;
        private bool _codePageReported;

        internal ReadContext(ReadOnlyMemory<byte> data, string partName, DiagnosticsReporter reporter, int maxProperties)
        {
            _data = data;
            _partName = partName;
            _reporter = reporter;
            _maxProperties = maxProperties;
        }

        internal OlePropertySetStream? ReadStream()
        {
            ReadOnlySpan<byte> span = _data.Span;
            if (span.Length < HeaderLength)
            {
                Skip(0, "header");
                return null;
            }

            if (BinaryPrimitives.ReadUInt16LittleEndian(span) != ByteOrderMark)
            {
                Skip(0, "byteOrder");
                return null;
            }

            ushort version = BinaryPrimitives.ReadUInt16LittleEndian(span[2..]);
            uint systemIdentifier = BinaryPrimitives.ReadUInt32LittleEndian(span[4..]);
            var classId = new Guid(span.Slice(8, 16));
            uint declared = BinaryPrimitives.ReadUInt32LittleEndian(span[24..]);
            long fit = (span.Length - HeaderLength) / SectionEntryLength;
            if (declared == 0 || declared > MaxSections || declared > fit)
            {
                Skip(24, "numPropertySets");
                if (declared == 0 || fit == 0)
                {
                    return new OlePropertySetStream(version, systemIdentifier, classId, []);
                }
            }

            int count = (int)Math.Min(Math.Min(declared, MaxSections), fit);
            var sections = new List<OlePropertySection>(count);
            for (int i = 0; i < count; i++)
            {
                int entry = HeaderLength + (i * SectionEntryLength);
                var formatId = new Guid(span.Slice(entry, 16));
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(span[(entry + 16)..]);
                OlePropertySection? section = ReadSection(formatId, offset);
                if (section is not null)
                {
                    sections.Add(section);
                }
            }

            return new OlePropertySetStream(version, systemIdentifier, classId, sections);
        }

        private OlePropertySection? ReadSection(Guid formatId, uint offset)
        {
            long streamLength = _data.Length;
            if (offset < HeaderLength || offset > streamLength - 8)
            {
                Skip(offset, "sectionOffset");
                return null;
            }

            ReadOnlySpan<byte> all = _data.Span;
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(all[(int)offset..]);
            uint declaredCount = BinaryPrimitives.ReadUInt32LittleEndian(all[((int)offset + 4)..]);
            long available = streamLength - offset;
            if (size < 8)
            {
                Skip(offset, "sectionSize");
                return null;
            }

            long extent = size;
            if (extent > available)
            {
                Skip(offset, "sectionSizeOverrun");
                extent = available;
            }

            _sectionOffset = offset;
            ReadOnlyMemory<byte> sectionMemory = _data.Slice((int)offset, (int)extent);
            ReadOnlySpan<byte> section = sectionMemory.Span;

            long fit = (extent - 8) / 8;
            long count = declaredCount;
            if (count > fit)
            {
                Skip(offset + 4, "numProperties");
                count = fit;
            }

            PptLimits.Require(_reporter, PptLimits.PropertiesPerPropertySetId, _maxProperties, count, Location(offset + 4));

            // The table: identifier and offset of every property.
            int n = (int)count;
            uint[] ids = new uint[n];
            int[] offsets = new int[n];
            bool[] valid = new bool[n];
            for (int i = 0; i < n; i++)
            {
                int entry = 8 + (i * 8);
                ids[i] = BinaryPrimitives.ReadUInt32LittleEndian(section[entry..]);
                uint propertyOffset = BinaryPrimitives.ReadUInt32LittleEndian(section[(entry + 4)..]);
                if (propertyOffset < 8 + (n * 8L) || propertyOffset > extent - 4)
                {
                    Skip(offset + entry + 4, "propertyOffset");
                    offsets[i] = -1;
                    continue;
                }

                offsets[i] = (int)propertyOffset;
                valid[i] = true;
            }

            int[] sorted = SortedValidOffsets(offsets, valid);

            // The code page first: it decodes every string of the section.
            int codePage = DefaultCodePage;
            bool hasCodePage = false;
            for (int i = 0; i < n; i++)
            {
                if (ids[i] != CodePageId || !valid[i])
                {
                    continue;
                }

                if (hasCodePage)
                {
                    Skip(offset + offsets[i], "duplicateCodePage");
                    continue;
                }

                if (TryReadCodePage(section, offsets[i], (int)extent, offset, out int read))
                {
                    codePage = read;
                    hasCodePage = true;
                }
            }

            SelectEncoding(codePage, offset);

            // The dictionary.
            Dictionary<uint, string>? dictionary = null;
            for (int i = 0; i < n; i++)
            {
                if (ids[i] != DictionaryId || !valid[i])
                {
                    continue;
                }

                if (dictionary is not null)
                {
                    Skip(offset + offsets[i], "duplicateDictionary");
                    continue;
                }

                dictionary = ReadDictionary(section, offsets[i], (int)extent);
            }

            var result = new OlePropertySection(formatId, offset, codePage, hasCodePage, dictionary);
            for (int i = 0; i < n; i++)
            {
                if (!valid[i] || ids[i] is DictionaryId or CodePageId)
                {
                    continue;
                }

                if (result.Contains(ids[i]))
                {
                    Skip(offset + offsets[i], "duplicateProperty");
                    continue;
                }

                int start = offsets[i];
                int limit = NextOffset(sorted, start, (int)extent);
                ReadProperty(sectionMemory, section, start, limit, ids[i], result);
            }

            return result;
        }

        private void ReadProperty(ReadOnlyMemory<byte> sectionMemory, ReadOnlySpan<byte> section, int start, int limit, uint id, OlePropertySection result)
        {
            long absolute = _sectionOffset + start;
            if (limit - start < 4)
            {
                Skip(absolute, "typeHeader");
                return;
            }

            // Neither a value nor the raw bytes of a property reach beyond the start of the next property (or the end of the section).
            ushort varType = BinaryPrimitives.ReadUInt16LittleEndian(section[start..]);
            int position = start + 4;
            ReadStatus status = ReadBody(varType, section, ref position, limit, 0, true, out OleValue? value);
            switch (status)
            {
                case ReadStatus.Ok:
                    int end = Math.Min(Math.Max(position, start + 4), limit);
                    result.Add(new OleProperty(id, absolute, value, sectionMemory.Slice(start, end - start)));
                    break;
                case ReadStatus.Unsupported:
                    result.Add(new OleProperty(id, absolute, null, sectionMemory.Slice(start, limit - start)));
                    break;
                default:
                    Skip(absolute, "value");
                    break;
            }
        }

        private bool TryReadCodePage(ReadOnlySpan<byte> section, int start, int extent, long sectionOffset, out int codePage)
        {
            codePage = DefaultCodePage;
            if (extent - start < 6 || BinaryPrimitives.ReadUInt16LittleEndian(section[start..]) != OleVarType.I2)
            {
                Skip(sectionOffset + start, "codePage");
                return false;
            }

            // VT_I2 holds 65001 as the unsigned bit pattern, so the value is read as unsigned.
            codePage = BinaryPrimitives.ReadUInt16LittleEndian(section[(start + 4)..]);
            return true;
        }

        private Dictionary<uint, string>? ReadDictionary(ReadOnlySpan<byte> section, int start, int extent)
        {
            int position = start;
            if (extent - position < 4)
            {
                Skip(_sectionOffset + start, "dictionary");
                return null;
            }

            uint entries = BinaryPrimitives.ReadUInt32LittleEndian(section[position..]);
            position += 4;
            long fit = (extent - position) / 8;
            if (entries > fit)
            {
                Skip(_sectionOffset + start, "dictionaryCount");
                entries = (uint)fit;
            }

            PptLimits.Require(_reporter, PptLimits.PropertiesPerPropertySetId, _maxProperties, entries, Location(_sectionOffset + start));
            var names = new Dictionary<uint, string>((int)entries);
            for (uint i = 0; i < entries; i++)
            {
                if (extent - position < 8)
                {
                    Skip(_sectionOffset + position, "dictionaryEntry");
                    break;
                }

                uint id = BinaryPrimitives.ReadUInt32LittleEndian(section[position..]);
                uint length = BinaryPrimitives.ReadUInt32LittleEndian(section[(position + 4)..]);
                long bytes = _unicodeSection ? length * 2L : length;
                if (bytes > extent - position - 8)
                {
                    Skip(_sectionOffset + position, "dictionaryName");
                    break;
                }

                string name = Decode(section.Slice(position + 8, (int)bytes));
                position += 8 + (int)bytes;
                if (_unicodeSection)
                {
                    position = Align(position, extent);
                }

                names[id] = name;
            }

            return names;
        }

        // ---- Typed values ----

        private ReadStatus ReadBody(ushort varType, ReadOnlySpan<byte> data, ref int position, int end, int depth, bool align, out OleValue? value)
        {
            value = null;
            if ((varType & OleVarType.Array) != 0)
            {
                return ReadStatus.Unsupported;
            }

            if ((varType & OleVarType.Vector) != 0)
            {
                return ReadVector(varType, data, ref position, end, depth, out value);
            }

            return ReadScalar(varType, data, ref position, end, depth, align, out value);
        }

        private ReadStatus ReadScalar(ushort varType, ReadOnlySpan<byte> data, ref int position, int end, int depth, bool align, out OleValue? value)
        {
            value = null;
            int remaining = end - position;
            switch (varType)
            {
                case OleVarType.Empty:
                case OleVarType.Null:
                    value = OleValue.ForEmpty(varType);
                    return ReadStatus.Ok;
                case OleVarType.I1:
                case OleVarType.UI1:
                    if (remaining < 1)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForInteger(varType, varType == OleVarType.I1 ? (sbyte)data[position] : data[position]);
                    position += 1;
                    break;
                case OleVarType.I2:
                case OleVarType.UI2:
                case OleVarType.Bool:
                    if (remaining < 2)
                    {
                        return ReadStatus.Invalid;
                    }

                    ushort word = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
                    value = varType switch
                    {
                        OleVarType.I2 => OleValue.ForInteger(varType, (short)word),
                        OleVarType.UI2 => OleValue.ForInteger(varType, word),
                        _ => OleValue.ForBoolean(word != 0),
                    };
                    position += 2;
                    break;
                case OleVarType.I4:
                case OleVarType.Int:
                    if (remaining < 4)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForInteger(varType, BinaryPrimitives.ReadInt32LittleEndian(data[position..]));
                    position += 4;
                    break;
                case OleVarType.UI4:
                case OleVarType.UInt:
                case OleVarType.Error:
                case OleVarType.HResult:
                    if (remaining < 4)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForInteger(varType, BinaryPrimitives.ReadUInt32LittleEndian(data[position..]));
                    position += 4;
                    break;
                case OleVarType.R4:
                    if (remaining < 4)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForReal(varType, BinaryPrimitives.ReadSingleLittleEndian(data[position..]));
                    position += 4;
                    break;
                case OleVarType.R8:
                case OleVarType.Date:
                    if (remaining < 8)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForReal(varType, BinaryPrimitives.ReadDoubleLittleEndian(data[position..]));
                    position += 8;
                    break;
                case OleVarType.I8:
                case OleVarType.UI8:
                case OleVarType.Cy:
                    if (remaining < 8)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForInteger(varType, BinaryPrimitives.ReadInt64LittleEndian(data[position..]));
                    position += 8;
                    break;
                case OleVarType.FileTime:
                    if (remaining < 8)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForFileTime(BinaryPrimitives.ReadInt64LittleEndian(data[position..]));
                    position += 8;
                    break;
                case OleVarType.DecimalNumber:
                    if (remaining < 16)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForBytes(varType, data.Slice(position, 16).ToArray());
                    position += 16;
                    break;
                case OleVarType.ClassId:
                    if (remaining < 16)
                    {
                        return ReadStatus.Invalid;
                    }

                    value = OleValue.ForClassId(new Guid(data.Slice(position, 16)));
                    position += 16;
                    break;
                case OleVarType.LpStr:
                case OleVarType.Bstr:
                    return ReadCodePageString(varType, data, ref position, end, align, out value);
                case OleVarType.LpWStr:
                    return ReadUnicodeString(varType, data, ref position, end, align, out value);
                case OleVarType.Blob:
                case OleVarType.BlobObject:
                case OleVarType.ClipboardFormat:
                    return ReadSizedBytes(varType, data, ref position, end, align, out value);
                case OleVarType.Variant:
                    return ReadVariant(data, ref position, end, depth, align, out value);
                default:
                    return ReadStatus.Unsupported;
            }

            if (align)
            {
                position = Align(position, end);
            }

            return ReadStatus.Ok;
        }

        private ReadStatus ReadVariant(ReadOnlySpan<byte> data, ref int position, int end, int depth, bool align, out OleValue? value)
        {
            value = null;
            if (depth >= MaxVariantDepth || end - position < 4)
            {
                return ReadStatus.Invalid;
            }

            ushort varType = BinaryPrimitives.ReadUInt16LittleEndian(data[position..]);
            position += 4;
            return ReadBody(varType, data, ref position, end, depth + 1, align, out value);
        }

        private ReadStatus ReadCodePageString(ushort varType, ReadOnlySpan<byte> data, ref int position, int end, bool align, out OleValue? value)
        {
            value = null;
            if (end - position < 4)
            {
                return ReadStatus.Invalid;
            }

            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
            position += 4;
            if (size > end - position || (_unicodeSection && (size & 1) != 0))
            {
                return ReadStatus.Invalid;
            }

            value = OleValue.ForText(varType, Decode(data.Slice(position, (int)size)));
            position += (int)size;
            if (align)
            {
                position = Align(position, end);
            }

            return ReadStatus.Ok;
        }

        private static ReadStatus ReadUnicodeString(ushort varType, ReadOnlySpan<byte> data, ref int position, int end, bool align, out OleValue? value)
        {
            value = null;
            if (end - position < 4)
            {
                return ReadStatus.Invalid;
            }

            uint length = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
            position += 4;
            long bytes = length * 2L;
            if (bytes > end - position)
            {
                return ReadStatus.Invalid;
            }

            value = OleValue.ForText(varType, CutAtNul(Encoding.Unicode.GetString(data.Slice(position, (int)bytes))));
            position += (int)bytes;
            if (align)
            {
                position = Align(position, end);
            }

            return ReadStatus.Ok;
        }

        private static ReadStatus ReadSizedBytes(ushort varType, ReadOnlySpan<byte> data, ref int position, int end, bool align, out OleValue? value)
        {
            value = null;
            if (end - position < 4)
            {
                return ReadStatus.Invalid;
            }

            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
            position += 4;
            if (size > end - position)
            {
                return ReadStatus.Invalid;
            }

            value = OleValue.ForBytes(varType, data.Slice(position, (int)size).ToArray());
            position += (int)size;
            if (align)
            {
                position = Align(position, end);
            }

            return ReadStatus.Ok;
        }

        private ReadStatus ReadVector(ushort varType, ReadOnlySpan<byte> data, ref int position, int end, int depth, out OleValue? value)
        {
            value = null;
            ushort baseType = (ushort)(varType & OleVarType.BaseMask);
            int minimum = MinimumElementLength(baseType);
            if (minimum == 0)
            {
                return ReadStatus.Unsupported;
            }

            if (end - position < 4)
            {
                return ReadStatus.Invalid;
            }

            uint count = BinaryPrimitives.ReadUInt32LittleEndian(data[position..]);
            position += 4;
            if (count > _maxProperties || count * (long)minimum > end - position)
            {
                return ReadStatus.Invalid;
            }

            var items = new List<OleValue>((int)count);
            for (uint i = 0; i < count; i++)
            {
                // The elements of a vector of strings and of variants are padded one by one; those of the fixed types are packed and the
                // vector as a whole is padded.
                bool pad = baseType is OleVarType.LpStr or OleVarType.Bstr or OleVarType.LpWStr or OleVarType.Variant;
                ReadStatus status = baseType == OleVarType.Variant
                    ? ReadVariant(data, ref position, end, depth, pad, out OleValue? element)
                    : ReadScalar(baseType, data, ref position, end, depth, pad, out element);
                if (status != ReadStatus.Ok)
                {
                    return status == ReadStatus.Unsupported ? ReadStatus.Unsupported : ReadStatus.Invalid;
                }

                items.Add(element!);
            }

            position = Align(position, end);
            value = OleValue.ForVector(varType, items);
            return ReadStatus.Ok;
        }

        // The smallest number of bytes of one element of a vector, or 0 for a base type that a vector cannot hold here.
        private static int MinimumElementLength(ushort baseType)
        {
            return baseType switch
            {
                OleVarType.I1 or OleVarType.UI1 => 1,
                OleVarType.I2 or OleVarType.UI2 or OleVarType.Bool => 2,
                OleVarType.I4 or OleVarType.UI4 or OleVarType.R4 or OleVarType.Int or OleVarType.UInt or OleVarType.Error or OleVarType.HResult => 4,
                OleVarType.LpStr or OleVarType.Bstr or OleVarType.LpWStr or OleVarType.Variant => 4,
                OleVarType.I8 or OleVarType.UI8 or OleVarType.R8 or OleVarType.Cy or OleVarType.Date or OleVarType.FileTime => 8,
                OleVarType.DecimalNumber or OleVarType.ClassId => 16,
                _ => 0,
            };
        }

        // ---- Text ----

        private void SelectEncoding(int codePage, long sectionOffset)
        {
            _unicodeSection = codePage == CodePageUnicode;
            Encoding? encoding = codePage switch
            {
                CodePageUnicode => Encoding.Unicode,
                CodePageBigEndianUnicode => Encoding.BigEndianUnicode,
                CodePageUtf8 => Encoding.UTF8,
                CodePageAscii => Encoding.ASCII,
                CodePageLatin1 => Encoding.Latin1,
                _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback),
            };

            if (encoding is null)
            {
                if (!_codePageReported)
                {
                    _codePageReported = true;
                    Skip(sectionOffset, "unknownCodePage" + codePage.ToString(CultureInfo.InvariantCulture));
                }

                encoding = CodePagesEncodingProvider.Instance.GetEncoding(DefaultCodePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback)
                    ?? Encoding.Latin1;
                _unicodeSection = false;
            }

            _encoding = encoding;
        }

        private string Decode(ReadOnlySpan<byte> bytes)
        {
            return CutAtNul(_encoding.GetString(bytes));
        }

        private static string CutAtNul(string text)
        {
            int nul = text.IndexOf('\0', StringComparison.Ordinal);
            return nul < 0 ? text : text[..nul];
        }

        // ---- Layout helpers ----

        private static int Align(int position, int end)
        {
            int aligned = (position + 3) & ~3;
            return aligned > end ? end : aligned;
        }

        private static int[] SortedValidOffsets(int[] offsets, bool[] valid)
        {
            int count = 0;
            for (int i = 0; i < offsets.Length; i++)
            {
                if (valid[i])
                {
                    count++;
                }
            }

            int[] sorted = new int[count];
            int at = 0;
            for (int i = 0; i < offsets.Length; i++)
            {
                if (valid[i])
                {
                    sorted[at++] = offsets[i];
                }
            }

            Array.Sort(sorted);
            return sorted;
        }

        // The first property offset after start, or the end of the section: where the bytes of a property end at the latest.
        private static int NextOffset(int[] sorted, int start, int extent)
        {
            int low = 0;
            int high = sorted.Length;
            while (low < high)
            {
                int middle = low + ((high - low) / 2);
                if (sorted[middle] <= start)
                {
                    low = middle + 1;
                }
                else
                {
                    high = middle;
                }
            }

            return low < sorted.Length ? sorted[low] : extent;
        }

        // ---- Diagnostics ----

        private DiagnosticLocation Location(long offset)
        {
            return new DiagnosticLocation(PartName: _partName, ByteOffset: offset);
        }

        private void Skip(long offset, string reason)
        {
            if (!_reporter.IsEnabled(DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped))
            {
                return;
            }

            _reporter.Report(
                DiagnosticDescriptors.InvalidPropertyInPropertySetSkipped,
                Location(offset),
                default,
                string.Create(CultureInfo.InvariantCulture, $"{_partName}@{offset}:{reason}"));
        }
    }
}
