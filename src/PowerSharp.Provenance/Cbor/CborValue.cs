// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace PowerSharp.Provenance.Cbor;

/// <summary>
/// An immutable CBOR data item (RFC 8949) as used by C2PA claims, assertions and COSE structures. Map entries keep the
/// order in which they were added or read; <see cref="CborCodec.Encode"/> sorts them into deterministic order.
/// </summary>
public sealed class CborValue
{
    private static readonly CborValue s_null = new(CborKind.Null);
    private static readonly CborValue s_undefined = new(CborKind.Undefined);
    private static readonly CborValue s_true = new(CborKind.Boolean) { _integer = 1 };
    private static readonly CborValue s_false = new(CborKind.Boolean);

    private long _integer;
    private double _float;
    private ReadOnlyMemory<byte> _bytes;
    private string? _text;
    private CborValue[]? _items;
    private KeyValuePair<CborValue, CborValue>[]? _entries;
    private CborValue? _content;
    private ulong _tag;

    private CborValue(CborKind kind)
    {
        Kind = kind;
    }

    /// <summary>Gets the null value.</summary>
    public static CborValue Null => s_null;

    /// <summary>Gets the undefined value.</summary>
    public static CborValue Undefined => s_undefined;

    /// <summary>Gets the kind of this value.</summary>
    public CborKind Kind { get; }

    /// <summary>Gets the integer of an <see cref="CborKind.Integral"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public long IntegerValue => Require(CborKind.Integral)._integer;

    /// <summary>Gets the boolean of a <see cref="CborKind.Boolean"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public bool BooleanValue => Require(CborKind.Boolean)._integer != 0;

    /// <summary>Gets the number of a <see cref="CborKind.FloatingPoint"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public double FloatValue => Require(CborKind.FloatingPoint)._float;

    /// <summary>Gets the bytes of a <see cref="CborKind.ByteString"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public ReadOnlyMemory<byte> ByteStringValue => Require(CborKind.ByteString)._bytes;

    /// <summary>Gets the text of a <see cref="CborKind.TextString"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public string TextValue => Require(CborKind.TextString)._text!;

    /// <summary>Gets the elements of a <see cref="CborKind.Array"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public IReadOnlyList<CborValue> Items => Require(CborKind.Array)._items!;

    /// <summary>Gets the entries of a <see cref="CborKind.Map"/> value in insertion (or read) order.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public IReadOnlyList<KeyValuePair<CborValue, CborValue>> Entries => Require(CborKind.Map)._entries!;

    /// <summary>Gets the tag number of a <see cref="CborKind.Tag"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public ulong TagNumber => Require(CborKind.Tag)._tag;

    /// <summary>Gets the tagged content of a <see cref="CborKind.Tag"/> value.</summary>
    /// <exception cref="InvalidOperationException">The value is of another kind.</exception>
    public CborValue TagContent => Require(CborKind.Tag)._content!;

    /// <summary>Creates an integer value.</summary>
    /// <param name="value">The integer.</param>
    /// <returns>The value.</returns>
    public static CborValue FromInteger(long value)
    {
        return new(CborKind.Integral) { _integer = value };
    }

    /// <summary>Creates a boolean value.</summary>
    /// <param name="value">The boolean.</param>
    /// <returns>The value.</returns>
    public static CborValue FromBoolean(bool value)
    {
        return value ? s_true : s_false;
    }

    /// <summary>Creates a floating-point value. The encoder writes the shortest of half, single and double precision that holds the number exactly.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The value.</returns>
    public static CborValue FromFloat(double value)
    {
        return new(CborKind.FloatingPoint) { _float = value };
    }

    /// <summary>Creates a byte string; the memory is referenced, not copied.</summary>
    /// <param name="value">The bytes.</param>
    /// <returns>The value.</returns>
    public static CborValue FromByteString(ReadOnlyMemory<byte> value)
    {
        return new(CborKind.ByteString) { _bytes = value };
    }

    /// <summary>Creates a text string.</summary>
    /// <param name="value">The text; it must be well-formed Unicode.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">The text contains an unpaired surrogate.</exception>
    public static CborValue FromText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        try
        {
            _ = CborCodec.StrictUtf8.GetByteCount(value);
        }
        catch (System.Text.EncoderFallbackException ex)
        {
            throw new ArgumentException("The text must be well-formed Unicode.", nameof(value), ex);
        }

        return new CborValue(CborKind.TextString) { _text = value };
    }

    /// <summary>Creates an array.</summary>
    /// <param name="items">The elements.</param>
    /// <returns>The value.</returns>
    public static CborValue CreateArray(IEnumerable<CborValue> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        List<CborValue> list = [];
        foreach (CborValue item in items)
        {
            ArgumentNullException.ThrowIfNull(item, nameof(items));
            list.Add(item);
        }

        return new CborValue(CborKind.Array) { _items = [.. list] };
    }

    /// <summary>Creates a map.</summary>
    /// <param name="entries">The key-value pairs. Keys must be distinct (by their encoding).</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">Two keys encode to the same bytes.</exception>
    public static CborValue CreateMap(IEnumerable<KeyValuePair<CborValue, CborValue>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<KeyValuePair<CborValue, CborValue>> list = [];
        HashSet<string> seen = new(StringComparer.Ordinal);
        foreach (KeyValuePair<CborValue, CborValue> entry in entries)
        {
            ArgumentNullException.ThrowIfNull(entry.Key, nameof(entries));
            ArgumentNullException.ThrowIfNull(entry.Value, nameof(entries));
            if (!seen.Add(Convert.ToHexString(CborCodec.Encode(entry.Key))))
            {
                throw new ArgumentException("A map must not contain the same key twice.", nameof(entries));
            }

            list.Add(entry);
        }

        return new CborValue(CborKind.Map) { _entries = [.. list] };
    }

    /// <summary>Creates a map from entries whose keys the decoder already proved distinct.</summary>
    internal static CborValue FromParsedMap(List<KeyValuePair<CborValue, CborValue>> entries)
    {
        return new(CborKind.Map) { _entries = [.. entries] };
    }

    /// <summary>Creates a map whose keys are text strings.</summary>
    /// <param name="entries">The text-keyed entries. Keys must be distinct.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentException">Two keys are equal.</exception>
    public static CborValue CreateTextMap(IEnumerable<KeyValuePair<string, CborValue>> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<KeyValuePair<CborValue, CborValue>> list = [];
        foreach (KeyValuePair<string, CborValue> entry in entries)
        {
            list.Add(new KeyValuePair<CborValue, CborValue>(FromText(entry.Key), entry.Value));
        }

        return CreateMap(list);
    }

    /// <summary>Creates a tagged value.</summary>
    /// <param name="tagNumber">The tag number.</param>
    /// <param name="content">The tagged content.</param>
    /// <returns>The value.</returns>
    public static CborValue CreateTag(ulong tagNumber, CborValue content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new CborValue(CborKind.Tag) { _tag = tagNumber, _content = content };
    }

    /// <summary>Looks up a value in a map by text key.</summary>
    /// <param name="key">The text key.</param>
    /// <param name="value">The value of the entry when found.</param>
    /// <returns><see langword="true"/> when this is a map with such a key.</returns>
    public bool TryGetValue(string key, [NotNullWhen(true)] out CborValue? value)
    {
        ArgumentNullException.ThrowIfNull(key);
        if (Kind == CborKind.Map)
        {
            foreach (KeyValuePair<CborValue, CborValue> entry in _entries!)
            {
                if (entry.Key.Kind == CborKind.TextString && string.Equals(entry.Key._text, key, StringComparison.Ordinal))
                {
                    value = entry.Value;
                    return true;
                }
            }
        }

        value = null;
        return false;
    }

    /// <summary>Looks up a value in a map by integer key.</summary>
    /// <param name="key">The integer key.</param>
    /// <param name="value">The value of the entry when found.</param>
    /// <returns><see langword="true"/> when this is a map with such a key.</returns>
    public bool TryGetValue(long key, [NotNullWhen(true)] out CborValue? value)
    {
        if (Kind == CborKind.Map)
        {
            foreach (KeyValuePair<CborValue, CborValue> entry in _entries!)
            {
                if (entry.Key.Kind == CborKind.Integral && entry.Key._integer == key)
                {
                    value = entry.Value;
                    return true;
                }
            }
        }

        value = null;
        return false;
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return Kind switch
        {
            CborKind.Integral => _integer.ToString(CultureInfo.InvariantCulture),
            CborKind.Boolean => _integer != 0 ? "true" : "false",
            CborKind.FloatingPoint => _float.ToString("R", CultureInfo.InvariantCulture),
            CborKind.ByteString => $"h'{Convert.ToHexString(_bytes.Span)}'",
            CborKind.TextString => $"\"{_text}\"",
            CborKind.Array => $"[{_items!.Length.ToString(CultureInfo.InvariantCulture)} items]",
            CborKind.Map => $"{{{_entries!.Length.ToString(CultureInfo.InvariantCulture)} entries}}",
            CborKind.Tag => $"{_tag.ToString(CultureInfo.InvariantCulture)}(...)",
            CborKind.Null => "null",
            _ => "undefined",
        };
    }

    private CborValue Require(CborKind kind)
    {
        if (Kind != kind)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The CBOR value is {Kind}, not {kind}."));
        }

        return this;
    }
}
