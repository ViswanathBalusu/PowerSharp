// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Formats.Cbor;
using System.Globalization;
using System.Text;

namespace PowerSharp.Provenance.Cbor;

/// <summary>
/// Encodes and decodes <see cref="CborValue"/> trees with <c>System.Formats.Cbor</c> (decision D-016).
/// </summary>
/// <remarks>
/// <para>
/// Encoding is the core deterministic encoding of RFC 8949 section 4.2.1: shortest integer, length and tag
/// forms, definite lengths only, floating-point numbers in the shortest of half, single and double precision that
/// holds the value exactly, and map entries sorted by the bytewise lexicographic order of their encoded keys.
/// The same value always produces the same bytes.
/// </para>
/// <para>
/// <c>System.Formats.Cbor</c> offers no mode that is exactly RFC 8949 section 4.2.1.
/// <see cref="CborConformanceMode.Canonical"/> is RFC 7049 section 3.9: it sorts map keys by length first, which
/// agrees with 8949 for text-string keys but not for mixed key types or negative and large integer keys (COSE
/// labels). <see cref="CborConformanceMode.Ctap2Canonical"/> sorts bytewise like RFC 8949 but is a CTAP2 profile that
/// rejects tagged values, and COSE_Sign1 is tag 18. So the codec encodes every map entry on its own, orders the
/// entries itself and lets the underlying writer run in <see cref="CborConformanceMode.Lax"/>, which keeps the order it
/// is given.
/// </para>
/// <para>
/// Decoding accepts any well-formed CBOR within <see cref="CborDecodeOptions"/> (depth, size and item limits),
/// including indefinite-length items and unsorted maps, because signed C2PA data comes from other producers and
/// must not be re-encoded. The reader runs in <see cref="CborConformanceMode.Strict"/>, so invalid UTF-8 and
/// duplicate map keys are rejected as well as trailing bytes and integers outside the <see cref="long"/> range.
/// <see cref="CborDecodeOptions.RequireDeterministic"/> additionally demands the deterministic encoding.
/// </para>
/// </remarks>
public static class CborCodec
{
    private static readonly byte[] s_halfNaN = [0xF9, 0x7E, 0x00];

    /// <summary>Gets the UTF-8 encoding that rejects ill-formed text.</summary>
    internal static UTF8Encoding StrictUtf8 { get; } = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Encodes a value in deterministic form (RFC 8949 section 4.2.1).</summary>
    /// <param name="value">The value.</param>
    /// <returns>The encoded bytes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The value nests deeper than <see cref="CborDecodeOptions.HardMaxDepth"/>.</exception>
    public static byte[] Encode(CborValue value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return EncodeAt(value, 1);
    }

    /// <summary>Decodes one CBOR data item.</summary>
    /// <param name="data">The encoded bytes; they must hold exactly one data item.</param>
    /// <param name="options">The limits, or <see langword="null"/> for <see cref="CborDecodeOptions.Default"/>.</param>
    /// <param name="value">The decoded value when the method returns <see langword="true"/>.</param>
    /// <param name="error">A message with the byte offset of the problem when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="data"/> is exactly one well-formed data item within the limits.</returns>
    public static bool TryDecode(
        ReadOnlyMemory<byte> data,
        CborDecodeOptions? options,
        [NotNullWhen(true)] out CborValue? value,
        [NotNullWhen(false)] out string? error)
    {
        options ??= CborDecodeOptions.Default;
        value = null;
        if (data.Length > options.MaxSize)
        {
            error = string.Create(CultureInfo.InvariantCulture, $"The input is {data.Length} bytes; the limit is {options.MaxSize}.");
            return false;
        }

        Decoder decoder = new(data, options);
        CborValue? decoded = decoder.DecodeRoot();
        if (decoded is null)
        {
            error = decoder.Error ?? "The CBOR data is malformed.";
            return false;
        }

        if (options.RequireDeterministic && !data.Span.SequenceEqual(Encode(decoded)))
        {
            error = "The CBOR data is well-formed but not in deterministic encoding (RFC 8949 section 4.2.1).";
            return false;
        }

        value = decoded;
        error = null;
        return true;
    }

    /// <summary>Decodes one CBOR data item and throws when it is malformed.</summary>
    /// <param name="data">The encoded bytes; they must hold exactly one data item.</param>
    /// <param name="options">The limits, or <see langword="null"/> for <see cref="CborDecodeOptions.Default"/>.</param>
    /// <returns>The decoded value.</returns>
    /// <exception cref="FormatException">The data is malformed or exceeds a limit.</exception>
    public static CborValue Decode(ReadOnlyMemory<byte> data, CborDecodeOptions? options = null)
    {
        if (!TryDecode(data, options, out CborValue? value, out string? error))
        {
            throw new FormatException(error);
        }

        return value;
    }

    private static byte[] EncodeAt(CborValue value, int depth)
    {
        if (depth > CborDecodeOptions.HardMaxDepth)
        {
            throw new InvalidOperationException("The CBOR value nests deeper than the encoder limit.");
        }

        CborWriter writer = new(CborConformanceMode.Lax, convertIndefiniteLengthEncodings: false, allowMultipleRootLevelValues: false);
        switch (value.Kind)
        {
            case CborKind.Integral:
                writer.WriteInt64(value.IntegerValue);
                break;
            case CborKind.ByteString:
                writer.WriteByteString(value.ByteStringValue.Span);
                break;
            case CborKind.TextString:
                writer.WriteTextString(value.TextValue);
                break;
            case CborKind.Boolean:
                writer.WriteBoolean(value.BooleanValue);
                break;
            case CborKind.Null:
                writer.WriteNull();
                break;
            case CborKind.Undefined:
                writer.WriteSimpleValue(CborSimpleValue.Undefined);
                break;
            case CborKind.FloatingPoint:
                WriteShortestFloat(writer, value.FloatValue);
                break;
            case CborKind.Array:
                IReadOnlyList<CborValue> items = value.Items;
                writer.WriteStartArray(items.Count);
                foreach (CborValue item in items)
                {
                    writer.WriteEncodedValue(EncodeAt(item, depth + 1));
                }

                writer.WriteEndArray();
                break;
            case CborKind.Map:
                WriteMap(writer, value, depth);
                break;
            default:
                writer.WriteTag((CborTag)value.TagNumber);
                writer.WriteEncodedValue(EncodeAt(value.TagContent, depth + 1));
                break;
        }

        return writer.Encode();
    }

    private static void WriteMap(CborWriter writer, CborValue map, int depth)
    {
        IReadOnlyList<KeyValuePair<CborValue, CborValue>> entries = map.Entries;
        var sorted = new KeyValuePair<byte[], CborValue>[entries.Count];
        for (int i = 0; i < sorted.Length; i++)
        {
            sorted[i] = new KeyValuePair<byte[], CborValue>(EncodeAt(entries[i].Key, depth + 1), entries[i].Value);
        }

        // RFC 8949 section 4.2.1: bytewise lexicographic order of the encoded keys. Keys are distinct, so the order is total.
        Array.Sort(sorted, static (a, b) => a.Key.AsSpan().SequenceCompareTo(b.Key));
        writer.WriteStartMap(sorted.Length);
        foreach (KeyValuePair<byte[], CborValue> pair in sorted)
        {
            writer.WriteEncodedValue(pair.Key);
            writer.WriteEncodedValue(EncodeAt(pair.Value, depth + 1));
        }

        writer.WriteEndMap();
    }

    private static void WriteShortestFloat(CborWriter writer, double value)
    {
        if (double.IsNaN(value))
        {
            writer.WriteEncodedValue(s_halfNaN);
            return;
        }

        var half = (Half)value;
        if ((double)half == value)
        {
            writer.WriteHalf(half);
            return;
        }

        float single = (float)value;
        if ((double)single == value)
        {
            writer.WriteSingle(single);
            return;
        }

        writer.WriteDouble(value);
    }

    private sealed class Decoder
    {
        private readonly ReadOnlyMemory<byte> _data;
        private readonly CborReader _reader;
        private readonly int _maxDepth;
        private readonly int _maxItems;
        private int _items;

        public Decoder(ReadOnlyMemory<byte> data, CborDecodeOptions options)
        {
            _data = data;
            _reader = new CborReader(data, CborConformanceMode.Strict, allowMultipleRootLevelValues: false);
            _maxDepth = Math.Min(options.MaxDepth, CborDecodeOptions.HardMaxDepth);
            _maxItems = options.MaxItems;
        }

        public string? Error { get; private set; }

        public CborValue? DecodeRoot()
        {
            try
            {
                CborValue? value = ReadValue(1);
                if (value is null)
                {
                    return null;
                }

                if (_reader.BytesRemaining != 0)
                {
                    return Fail("Trailing bytes after the CBOR data item.");
                }

                return value;
            }
            catch (CborContentException ex)
            {
                return Fail(ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                return Fail(ex.Message);
            }
            catch (OverflowException ex)
            {
                return Fail(ex.Message);
            }
        }

        private CborValue? ReadValue(int depth)
        {
            if (depth > _maxDepth)
            {
                return Fail("The CBOR data nests deeper than the limit of " + _maxDepth.ToString(CultureInfo.InvariantCulture) + ".");
            }

            if (++_items > _maxItems)
            {
                return Fail("The CBOR data holds more items than the limit of " + _maxItems.ToString(CultureInfo.InvariantCulture) + ".");
            }

            switch (_reader.PeekState())
            {
                case CborReaderState.UnsignedInteger:
                    ulong unsigned = _reader.ReadUInt64();
                    return unsigned > long.MaxValue
                        ? Fail("An integer is outside the supported range.")
                        : CborValue.FromInteger((long)unsigned);
                case CborReaderState.NegativeInteger:
                    ulong magnitude = _reader.ReadCborNegativeIntegerRepresentation();
                    return magnitude > long.MaxValue
                        ? Fail("An integer is outside the supported range.")
                        : CborValue.FromInteger(-1 - (long)magnitude);
                case CborReaderState.ByteString:
                case CborReaderState.StartIndefiniteLengthByteString:
                    return CborValue.FromByteString(_reader.ReadByteString());
                case CborReaderState.TextString:
                case CborReaderState.StartIndefiniteLengthTextString:
                    return CborValue.FromText(_reader.ReadTextString());
                case CborReaderState.StartArray:
                    return ReadArray(depth);
                case CborReaderState.StartMap:
                    return ReadMap(depth);
                case CborReaderState.Tag:
                    CborTag tag = _reader.ReadTag();
                    CborValue? content = ReadValue(depth + 1);
                    return content is null ? null : CborValue.CreateTag((ulong)tag, content);
                case CborReaderState.Boolean:
                    return CborValue.FromBoolean(_reader.ReadBoolean());
                case CborReaderState.Null:
                    _reader.ReadNull();
                    return CborValue.Null;
                case CborReaderState.HalfPrecisionFloat:
                    return CborValue.FromFloat((double)_reader.ReadHalf());
                case CborReaderState.SinglePrecisionFloat:
                    return CborValue.FromFloat(_reader.ReadSingle());
                case CborReaderState.DoublePrecisionFloat:
                    return CborValue.FromFloat(_reader.ReadDouble());
                case CborReaderState.Undefined:
                    _ = _reader.ReadSimpleValue();
                    return CborValue.Undefined;
                case CborReaderState.SimpleValue:
                    return _reader.ReadSimpleValue() == CborSimpleValue.Undefined
                        ? CborValue.Undefined
                        : Fail("Unsupported CBOR simple value.");
                default:
                    return Fail("Unexpected CBOR structure.");
            }
        }

        private CborValue? ReadArray(int depth)
        {
            _ = _reader.ReadStartArray();
            List<CborValue> items = [];
            while (_reader.PeekState() != CborReaderState.EndArray)
            {
                CborValue? item = ReadValue(depth + 1);
                if (item is null)
                {
                    return null;
                }

                items.Add(item);
            }

            _reader.ReadEndArray();
            return CborValue.CreateArray(items);
        }

        private CborValue? ReadMap(int depth)
        {
            _ = _reader.ReadStartMap();
            List<KeyValuePair<CborValue, CborValue>> entries = [];
            HashSet<string> keys = new(StringComparer.Ordinal);
            while (_reader.PeekState() != CborReaderState.EndMap)
            {
                CborValue? key = ReadValue(depth + 1);
                if (key is null)
                {
                    return null;
                }

                CborValue? value = ReadValue(depth + 1);
                if (value is null)
                {
                    return null;
                }

                if (!keys.Add(Convert.ToHexString(EncodeAt(key, 1))))
                {
                    return Fail("A map contains the same key twice.");
                }

                entries.Add(new KeyValuePair<CborValue, CborValue>(key, value));
            }

            _reader.ReadEndMap();
            return CborValue.FromParsedMap(entries);
        }

        private CborValue? Fail(string message)
        {
            int offset = _data.Length - _reader.BytesRemaining;
            Error ??= "CBOR at byte " + offset.ToString(CultureInfo.InvariantCulture) + ": " + message;
            return null;
        }
    }
}
