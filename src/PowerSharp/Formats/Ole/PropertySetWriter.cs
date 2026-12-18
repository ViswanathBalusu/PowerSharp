// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Formats.Ole;

/// <summary>
/// Writes an [MS-OLEPS] property set stream, the inverse of <see cref="PropertySetReader"/>: the <c>\u0005SummaryInformation</c> and
/// <c>\u0005DocumentSummaryInformation</c> streams of a PowerPoint 97-2003 file (FR-PPT-336, SR-PPT-010).
/// </summary>
/// <remarks>
/// <para>
/// The writer takes the model the reader produces (<see cref="OlePropertySetStream"/>, <see cref="OlePropertySection"/>, <see cref="OleProperty"/>),
/// so that a stream that was read can be written back and a stream can be built from values without a byte-level description. A property
/// whose <see cref="OleProperty.Value"/> is <see langword="null"/> is written from its <see cref="OleProperty.Raw"/> bytes, which is how
/// properties the reader does not interpret (arrays, stream names, preserved values) survive; the bytes are copied as they are and padded to
/// 4 bytes. <see cref="OleProperty.Offset"/> is ignored.
/// </para>
/// <para>
/// The layout is the one the reader reads, including the points where [MS-OLEPS] is not explicit and the reader states an assumption: the
/// header (28 bytes: <c>0xFFFE</c>, version, system identifier, CLSID, section count), a 20-byte entry per section, and per section its size,
/// property count, an 8-byte table entry per property and the typed values. The properties are written in ascending order of identifier,
/// dictionary (0) and <c>CodePage</c> (1) first, each value starting on a multiple of 4. The <c>CodePage</c> property is a <c>VT_I2</c> that
/// holds the code page as its unsigned 16-bit pattern (65001 is written as <c>0xFDE9</c>). A section without a code page uses 1252 for
/// its strings and writes no <c>CodePage</c> property.
/// </para>
/// <para>
/// <b>Strings.</b> A <c>VT_LPSTR</c> or <c>VT_BSTR</c> states its size in bytes, terminator included, in the code page of the section and is
/// padded to 4 bytes; in a section whose code page is 1200 the characters are UTF-16LE and the size is the byte count, which is even (the
/// reader's assumption: [MS-OLEPS] does not say whether that size counts bytes or characters for code page 1200). <c>VT_LPWSTR</c> states
/// its length in UTF-16 code units, terminator included, whatever the code page. Text is cut at its first NUL character before it is
/// written, as the reader cuts it when it reads. A character that the code page cannot hold is written as the replacement of the
/// encoding (<c>?</c>); callers that must not lose characters choose the code page with <see cref="SelectCodePage"/>.
/// </para>
/// <para>
/// <b>Dictionary.</b> The entries are written in ascending order of property identifier. A name states its length in bytes, terminator
/// included, and is not padded, except in a section of code page 1200, where the length is in UTF-16 code units and every name is padded
/// to a multiple of 4 bytes (the reader's assumption: padding only for Unicode names).
/// </para>
/// <para>
/// <b>Vectors.</b> The elements of a vector of fixed-size types are packed and the vector as a whole is padded; the elements of a vector
/// of strings and of variants are each padded to 4 bytes, and a variant element carries its own 2-byte type and 2 bytes of padding.
/// </para>
/// <para>
/// <b>Limits.</b> A section with more than <c>maxProperties</c> properties, and a stream that grows beyond <c>maxBytes</c>, stop the write
/// with <see cref="ResourceLimitExceededException"/> (PS0511), so that PowerSharp can read back what it writes. A stream that cannot be
/// described, such as a duplicate identifier or a value whose type does not fit its kind, is a caller error and throws
/// <see cref="ArgumentException"/>.
/// </para>
/// </remarks>
internal static class PropertySetWriter
{
    /// <summary>The default for <c>maxBytes</c> of <see cref="Write"/>: 64 MiB, the size the reader of the mapper accepts.</summary>
    internal const long DefaultMaxBytes = 64L * 1024 * 1024;

    /// <summary>The code page whose strings are UTF-16LE.</summary>
    internal const int UnicodeCodePage = 1200;

    private const int HeaderLength = 28;
    private const int SectionEntryLength = 20;
    private const int MaxSections = 16;
    private const int MaxVariantDepth = 4;
    private const int CodePageBigEndianUnicode = 1201;
    private const int CodePageUtf8 = 65001;
    private const int CodePageAscii = 20127;
    private const int CodePageLatin1 = 28591;

    private static readonly LimitId s_bytesId = new("MaxPropertySetBytes");

    /// <summary>Gets the encoding of a code page, as the reader decodes it.</summary>
    /// <param name="codePage">The code page.</param>
    /// <param name="strict">
    /// <see langword="true"/> for an encoding that throws <see cref="EncoderFallbackException"/> for a character it cannot hold,
    /// <see langword="false"/> for one that writes its replacement character.
    /// </param>
    /// <returns>The encoding, or <see langword="null"/> when no encoding is known for the code page.</returns>
    internal static Encoding? GetEncoding(int codePage, bool strict)
    {
        EncoderFallback encoder = strict ? EncoderFallback.ExceptionFallback : EncoderFallback.ReplacementFallback;
        DecoderFallback decoder = DecoderFallback.ReplacementFallback;
        return codePage switch
        {
            UnicodeCodePage => Encoding.Unicode,
            CodePageBigEndianUnicode => Encoding.BigEndianUnicode,
            CodePageUtf8 => new UTF8Encoding(false, strict),
            CodePageAscii => Encoding.GetEncoding(CodePageAscii, encoder, decoder),
            CodePageLatin1 => Encoding.GetEncoding(CodePageLatin1, encoder, decoder),
            _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage, encoder, decoder),
        };
    }

    /// <summary>Returns whether a code page holds a text exactly: the text encodes without replacement and decodes to itself.</summary>
    /// <param name="codePage">The code page. 1200 holds every text.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="false"/> when the code page is unknown or cannot represent a character of the text.</returns>
    internal static bool CanRepresent(int codePage, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (codePage == UnicodeCodePage)
        {
            return true;
        }

        Encoding? encoding = GetEncoding(codePage, strict: true);
        if (encoding is null)
        {
            return false;
        }

        try
        {
            byte[] bytes = encoding.GetBytes(text);
            return string.Equals(encoding.GetString(bytes), text, StringComparison.Ordinal);
        }
        catch (EncoderFallbackException)
        {
            return false;
        }
    }

    /// <summary>
    /// Chooses the code page of a section (FR-PPT-336): the preferred one when it holds every text, and 1200 otherwise.
    /// </summary>
    /// <param name="preferred">The code page of the source, for example 1252 or 932.</param>
    /// <param name="texts">Every string of the section: values and dictionary names.</param>
    /// <returns><paramref name="preferred"/> when every text is representable in it, and 1200 when not or when the code page is unknown.</returns>
    internal static int SelectCodePage(int preferred, IEnumerable<string> texts)
    {
        ArgumentNullException.ThrowIfNull(texts);
        if (preferred == UnicodeCodePage || preferred is < 0 or > ushort.MaxValue || GetEncoding(preferred, strict: true) is null)
        {
            return UnicodeCodePage;
        }

        foreach (string text in texts)
        {
            if (!CanRepresent(preferred, text))
            {
                return UnicodeCodePage;
            }
        }

        return preferred;
    }

    /// <summary>Writes a property set stream.</summary>
    /// <param name="stream">The stream to write; its sections are written in order.</param>
    /// <param name="reporter">The reporter of the save operation, for PS0511.</param>
    /// <param name="partName">The name of the stream, for diagnostics.</param>
    /// <param name="maxProperties">The most properties of a section, and the most elements of a vector.</param>
    /// <param name="maxBytes">The most bytes of the stream.</param>
    /// <returns>The bytes of the stream.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is not positive, or a code page is outside 0 to 65535.</exception>
    /// <exception cref="ArgumentException">The stream has more than 16 sections, a section has a duplicate identifier, a code page without an encoding or a value that does not fit its type.</exception>
    /// <exception cref="ResourceLimitExceededException">A section has more than <paramref name="maxProperties"/> properties or the stream exceeds <paramref name="maxBytes"/>.</exception>
    internal static byte[] Write(
        OlePropertySetStream stream,
        DiagnosticsReporter reporter,
        string partName,
        int maxProperties = PptLimits.DefaultMaxPropertiesPerPropertySet,
        long maxBytes = DefaultMaxBytes)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(reporter);
        ArgumentNullException.ThrowIfNull(partName);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxProperties, 0);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(maxBytes, 0);
        if (stream.Sections.Count > MaxSections)
        {
            throw new ArgumentException("A property set stream has at most 16 sections.", nameof(stream));
        }

        var context = new WriteContext(reporter, partName, maxProperties, maxBytes);
        var bodies = new List<byte[]>(stream.Sections.Count);
        long total = HeaderLength + ((long)stream.Sections.Count * SectionEntryLength);
        foreach (OlePropertySection section in stream.Sections)
        {
            byte[] body = context.WriteSection(section);
            bodies.Add(body);
            total += body.Length;
            PptLimits.Require(reporter, s_bytesId, maxBytes, total, new DiagnosticLocation(PartName: partName));
        }

        byte[] output = new byte[total];
        Span<byte> span = output;
        BinaryPrimitives.WriteUInt16LittleEndian(span, PropertySetReader.ByteOrderMark);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], stream.Version);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], stream.SystemIdentifier);
        _ = stream.ClassId.TryWriteBytes(span.Slice(8, 16));
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], (uint)stream.Sections.Count);
        int offset = HeaderLength + (stream.Sections.Count * SectionEntryLength);
        for (int i = 0; i < bodies.Count; i++)
        {
            int entry = HeaderLength + (i * SectionEntryLength);
            _ = stream.Sections[i].FormatId.TryWriteBytes(span.Slice(entry, 16));
            BinaryPrimitives.WriteUInt32LittleEndian(span[(entry + 16)..], (uint)offset);
            bodies[i].CopyTo(span[offset..]);
            offset += bodies[i].Length;
        }

        return output;
    }

    private sealed class WriteContext
    {
        private readonly DiagnosticsReporter _reporter;
        private readonly string _partName;
        private readonly int _maxProperties;
        private readonly long _maxBytes;

        // The state of the section being written.
        private Encoding _encoding = Encoding.Latin1;
        private bool _unicodeSection;

        internal WriteContext(DiagnosticsReporter reporter, string partName, int maxProperties, long maxBytes)
        {
            _reporter = reporter;
            _partName = partName;
            _maxProperties = maxProperties;
            _maxBytes = maxBytes;
        }

        internal byte[] WriteSection(OlePropertySection section)
        {
            int codePage = section.HasCodePage ? section.CodePage : PropertySetReader.DefaultCodePage;
            ArgumentOutOfRangeException.ThrowIfLessThan(codePage, 0);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(codePage, ushort.MaxValue);
            _encoding = GetEncoding(codePage, strict: false)
                ?? throw new ArgumentException("No encoding is known for code page " + codePage.ToString(CultureInfo.InvariantCulture) + ".", nameof(section));
            _unicodeSection = codePage == UnicodeCodePage;

            // The order of the section: the dictionary, the code page, then the properties by identifier.
            OleProperty[] ordered = OrderProperties(section);
            int count = ordered.Length + (section.Dictionary is null ? 0 : 1) + (section.HasCodePage ? 1 : 0);
            PptLimits.Require(_reporter, PptLimits.PropertiesPerPropertySetId, _maxProperties, count, Location());

            var sink = new Sink(_reporter, _partName, _maxBytes);
            sink.WriteUInt32(0);
            sink.WriteUInt32((uint)count);
            int table = sink.Length;
            for (int i = 0; i < count; i++)
            {
                sink.WriteUInt32(0);
                sink.WriteUInt32(0);
            }

            int entry = 0;
            if (section.Dictionary is { } dictionary)
            {
                sink.PatchUInt32(table + (entry * 8), PropertySetReader.DictionaryId);
                sink.PatchUInt32(table + (entry * 8) + 4, (uint)sink.Length);
                entry++;
                WriteDictionary(sink, dictionary);
                sink.Pad();
            }

            if (section.HasCodePage)
            {
                sink.PatchUInt32(table + (entry * 8), PropertySetReader.CodePageId);
                sink.PatchUInt32(table + (entry * 8) + 4, (uint)sink.Length);
                entry++;
                sink.WriteUInt16(OleVarType.I2);
                sink.WriteUInt16(0);
                sink.WriteUInt16((ushort)codePage);
                sink.Pad();
            }

            foreach (OleProperty property in ordered)
            {
                sink.PatchUInt32(table + (entry * 8), property.Id);
                sink.PatchUInt32(table + (entry * 8) + 4, (uint)sink.Length);
                entry++;
                if (property.Value is { } value)
                {
                    WriteTyped(sink, value, 0, true);
                }
                else
                {
                    if (property.Raw.Length < 4)
                    {
                        throw new ArgumentException("The raw bytes of property " + property.Id.ToString(CultureInfo.InvariantCulture) + " are shorter than a type header.", nameof(section));
                    }

                    sink.Write(property.Raw.Span);
                    sink.Pad();
                }
            }

            sink.PatchUInt32(0, (uint)sink.Length);
            return sink.ToArray();
        }

        private static OleProperty[] OrderProperties(OlePropertySection section)
        {
            OleProperty[] ordered = [.. section.Properties];
            Array.Sort(ordered, static (a, b) => a.Id.CompareTo(b.Id));
            for (int i = 0; i < ordered.Length; i++)
            {
                if (ordered[i].Id is PropertySetReader.DictionaryId or PropertySetReader.CodePageId)
                {
                    throw new ArgumentException("The dictionary and the code page of a section are not properties of its list.", nameof(section));
                }

                if (i > 0 && ordered[i].Id == ordered[i - 1].Id)
                {
                    throw new ArgumentException("Property " + ordered[i].Id.ToString(CultureInfo.InvariantCulture) + " is in the section twice.", nameof(section));
                }
            }

            return ordered;
        }

        private void WriteDictionary(Sink sink, IReadOnlyDictionary<uint, string> dictionary)
        {
            uint[] ids = new uint[dictionary.Count];
            int at = 0;
            foreach (uint id in dictionary.Keys)
            {
                ids[at++] = id;
            }

            Array.Sort(ids);
            sink.WriteUInt32((uint)ids.Length);
            foreach (uint id in ids)
            {
                byte[] bytes = _encoding.GetBytes(CutAtNul(dictionary[id]) + "\0");
                sink.WriteUInt32(id);

                // Unicode names state their length in characters and are padded; the others state bytes and are not.
                sink.WriteUInt32((uint)(_unicodeSection ? bytes.Length / 2 : bytes.Length));
                sink.Write(bytes);
                if (_unicodeSection)
                {
                    sink.Pad();
                }
            }
        }

        private void WriteTyped(Sink sink, OleValue value, int depth, bool align)
        {
            sink.WriteUInt16(value.VarType);
            sink.WriteUInt16(0);
            WriteBody(sink, value, depth, align);
        }

        private void WriteBody(Sink sink, OleValue value, int depth, bool align)
        {
            if (value.IsVector)
            {
                WriteVector(sink, value, depth);
                return;
            }

            switch (value.Kind)
            {
                case OleValueKind.Empty:
                    return;
                case OleValueKind.Integer:
                    WriteInteger(sink, value);
                    break;
                case OleValueKind.Real:
                    WriteReal(sink, value);
                    break;
                case OleValueKind.Boolean:
                    sink.WriteUInt16(value.Integer != 0 ? (ushort)0xFFFF : (ushort)0);
                    break;
                case OleValueKind.FileTime:
                    sink.WriteInt64(value.Integer);
                    break;
                case OleValueKind.Text:
                    WriteText(sink, value);
                    break;
                case OleValueKind.Bytes:
                    WriteBytes(sink, value);
                    break;
                case OleValueKind.ClassId:
                    _ = value.ClassId.TryWriteBytes(sink.Reserve(16));
                    break;
                default:
                    throw Mismatch(value);
            }

            if (align)
            {
                sink.Pad();
            }
        }

        private static void WriteInteger(Sink sink, OleValue value)
        {
            switch (value.VarType)
            {
                case OleVarType.I1:
                case OleVarType.UI1:
                    sink.WriteByte(unchecked((byte)value.Integer));
                    break;
                case OleVarType.I2:
                case OleVarType.UI2:
                    sink.WriteUInt16(unchecked((ushort)value.Integer));
                    break;
                case OleVarType.I4:
                case OleVarType.Int:
                case OleVarType.UI4:
                case OleVarType.UInt:
                case OleVarType.Error:
                case OleVarType.HResult:
                    sink.WriteUInt32(unchecked((uint)value.Integer));
                    break;
                case OleVarType.I8:
                case OleVarType.UI8:
                case OleVarType.Cy:
                    sink.WriteInt64(value.Integer);
                    break;
                default:
                    throw Mismatch(value);
            }
        }

        private static void WriteReal(Sink sink, OleValue value)
        {
            switch (value.VarType)
            {
                case OleVarType.R4:
                    BinaryPrimitives.WriteSingleLittleEndian(sink.Reserve(4), (float)value.Real);
                    break;
                case OleVarType.R8:
                case OleVarType.Date:
                    BinaryPrimitives.WriteDoubleLittleEndian(sink.Reserve(8), value.Real);
                    break;
                default:
                    throw Mismatch(value);
            }
        }

        private void WriteText(Sink sink, OleValue value)
        {
            string text = CutAtNul(value.Text ?? string.Empty);
            switch (value.VarType)
            {
                case OleVarType.LpWStr:
                    {
                        // A UnicodeString: its length in code units, terminator included, and the code units.
                        byte[] bytes = Encoding.Unicode.GetBytes(text + "\0");
                        sink.WriteUInt32((uint)(bytes.Length / 2));
                        sink.Write(bytes);
                        break;
                    }

                case OleVarType.LpStr:
                case OleVarType.Bstr:
                    {
                        // A CodePageString: its size in bytes, terminator included, and the bytes in the code page of the section.
                        byte[] bytes = _encoding.GetBytes(text + "\0");
                        sink.WriteUInt32((uint)bytes.Length);
                        sink.Write(bytes);
                        break;
                    }

                default:
                    throw Mismatch(value);
            }
        }

        private static void WriteBytes(Sink sink, OleValue value)
        {
            byte[] bytes = value.Bytes ?? [];
            switch (value.VarType)
            {
                case OleVarType.DecimalNumber:
                    if (bytes.Length != 16)
                    {
                        throw new ArgumentException("A VT_DECIMAL value has 16 bytes.", nameof(value));
                    }

                    sink.Write(bytes);
                    break;
                case OleVarType.Blob:
                case OleVarType.BlobObject:
                case OleVarType.ClipboardFormat:
                    sink.WriteUInt32((uint)bytes.Length);
                    sink.Write(bytes);
                    break;
                default:
                    throw Mismatch(value);
            }
        }

        private void WriteVector(Sink sink, OleValue value, int depth)
        {
            IReadOnlyList<OleValue> items = value.Items ?? throw Mismatch(value);
            ushort baseType = value.BaseType;
            PptLimits.Require(_reporter, PptLimits.PropertiesPerPropertySetId, _maxProperties, items.Count, Location());
            sink.WriteUInt32((uint)items.Count);

            // The elements of a vector of strings and of variants are padded one by one; those of the fixed types are packed and the
            // vector as a whole is padded.
            bool pad = baseType is OleVarType.LpStr or OleVarType.Bstr or OleVarType.LpWStr or OleVarType.Variant;
            foreach (OleValue item in items)
            {
                if (baseType == OleVarType.Variant)
                {
                    if (depth >= MaxVariantDepth)
                    {
                        throw new ArgumentException("Variants nest deeper than " + MaxVariantDepth.ToString(CultureInfo.InvariantCulture) + " levels.", nameof(value));
                    }

                    WriteTyped(sink, item, depth + 1, pad);
                }
                else
                {
                    if (item.IsVector || item.VarType != baseType)
                    {
                        throw Mismatch(item);
                    }

                    WriteBody(sink, item, depth, pad);
                }
            }

            sink.Pad();
        }

        private static string CutAtNul(string text)
        {
            int nul = text.IndexOf('\0', StringComparison.Ordinal);
            return nul < 0 ? text : text[..nul];
        }

        private static ArgumentException Mismatch(OleValue value)
        {
            return new ArgumentException(
                "The value of type 0x" + value.VarType.ToString("X4", CultureInfo.InvariantCulture) + " cannot be written as a " + value.Kind + " value.",
                nameof(value));
        }

        private DiagnosticLocation Location()
        {
            return new DiagnosticLocation(PartName: _partName);
        }
    }

    /// <summary>A growable output buffer that refuses to grow beyond its limit.</summary>
    private sealed class Sink
    {
        private readonly DiagnosticsReporter _reporter;
        private readonly string _partName;
        private readonly long _maxBytes;
        private byte[] _buffer = new byte[256];

        internal Sink(DiagnosticsReporter reporter, string partName, long maxBytes)
        {
            _reporter = reporter;
            _partName = partName;
            _maxBytes = maxBytes;
        }

        internal int Length { get; private set; }

        internal void WriteByte(byte value)
        {
            Reserve(1)[0] = value;
        }

        internal void WriteUInt16(ushort value)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(Reserve(2), value);
        }

        internal void WriteUInt32(uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(Reserve(4), value);
        }

        internal void WriteInt64(long value)
        {
            BinaryPrimitives.WriteInt64LittleEndian(Reserve(8), value);
        }

        internal void Write(ReadOnlySpan<byte> bytes)
        {
            bytes.CopyTo(Reserve(bytes.Length));
        }

        internal void PatchUInt32(int at, uint value)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(_buffer.AsSpan(at, 4), value);
        }

        // Pads with zero bytes to the next multiple of 4 from the start of the section, where every property starts on such a boundary.
        internal void Pad()
        {
            int padding = (4 - (Length & 3)) & 3;
            if (padding > 0)
            {
                Reserve(padding).Clear();
            }
        }

        // Returns a span of zeroed bytes at the end of the buffer and counts them as written.
        internal Span<byte> Reserve(int count)
        {
            long needed = (long)Length + count;
            PptLimits.Require(_reporter, s_bytesId, _maxBytes, needed, new DiagnosticLocation(PartName: _partName));
            if (needed > _buffer.Length)
            {
                long grown = Math.Max(needed, (long)_buffer.Length * 2);
                Array.Resize(ref _buffer, (int)Math.Min(grown, Array.MaxLength));
            }

            Span<byte> span = _buffer.AsSpan(Length, count);
            Length += count;
            return span;
        }

        internal byte[] ToArray()
        {
            return _buffer.AsSpan(0, Length).ToArray();
        }
    }
}
