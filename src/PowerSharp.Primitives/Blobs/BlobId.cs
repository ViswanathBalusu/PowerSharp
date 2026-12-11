// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Primitives.Blobs;

/// <summary>
/// The identity of a blob: the SHA-256 digest of its bytes (spec 01 section 6.5, FR-ARC-040). Two blobs with the same bytes have
/// the same <see cref="BlobId"/>, which is how the blob store deduplicates binary content.
/// </summary>
/// <remarks>
/// <para>
/// The text form is 64 lowercase hexadecimal digits (<see cref="ToString()"/>, format <c>N</c>). The short form is its first
/// eight digits (<see cref="ToShortString"/>, format <c>S</c>), which is what <c>image:</c> references show; it identifies a blob
/// only among a known small set, so use <see cref="ToHexPrefix"/> to extend it when two ids share a prefix. Parsing accepts
/// upper and lower case digits and nothing else: no whitespace, no prefix, no separators.
/// </para>
/// <para>
/// Ids order by the bytes of the digest, which is the order of the lowercase hexadecimal text. <c>default(BlobId)</c> is the
/// all-zero id: <see cref="IsDefault"/> is <see langword="true"/> and it is not the digest of any realistic content (the digest of
/// empty content is <c>e3b0c442...</c>). Formatting and parsing are culture-invariant and the <see cref="IFormatProvider"/>
/// parameters are ignored.
/// </para>
/// </remarks>
public readonly struct BlobId : IEquatable<BlobId>, IComparable<BlobId>, ISpanFormattable, ISpanParsable<BlobId>
{
    /// <summary>The number of bytes of a digest: 32.</summary>
    public const int ByteLength = 32;

    /// <summary>The number of hexadecimal digits of the full text form: 64.</summary>
    public const int HexLength = ByteLength * 2;

    /// <summary>The number of hexadecimal digits of the short form: 8.</summary>
    public const int ShortLength = 8;

    private readonly ulong _part0;
    private readonly ulong _part1;
    private readonly ulong _part2;
    private readonly ulong _part3;

    /// <summary>Initializes an id from a SHA-256 digest.</summary>
    /// <param name="digest">The digest, exactly <see cref="ByteLength"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="digest"/> does not have <see cref="ByteLength"/> bytes.</exception>
    public BlobId(ReadOnlySpan<byte> digest)
    {
        if (digest.Length != ByteLength)
        {
            throw new ArgumentException("A blob id is a SHA-256 digest of exactly 32 bytes.", nameof(digest));
        }

        _part0 = BinaryPrimitives.ReadUInt64BigEndian(digest);
        _part1 = BinaryPrimitives.ReadUInt64BigEndian(digest[8..]);
        _part2 = BinaryPrimitives.ReadUInt64BigEndian(digest[16..]);
        _part3 = BinaryPrimitives.ReadUInt64BigEndian(digest[24..]);
    }

    /// <summary>Gets a value that tells whether this is <c>default(BlobId)</c>, the all-zero id that no content has.</summary>
    public bool IsDefault => (_part0 | _part1 | _part2 | _part3) == 0;

    /// <summary>Computes the id of some content.</summary>
    /// <param name="data">The bytes. Empty content is allowed and has the well-known digest of the empty message.</param>
    /// <returns>The SHA-256 id of <paramref name="data"/>.</returns>
    public static BlobId Compute(ReadOnlySpan<byte> data)
    {
        Span<byte> digest = stackalloc byte[ByteLength];
        SHA256.HashData(data, digest);
        return new BlobId(digest);
    }

    /// <summary>Computes the id of the remaining content of a stream, reading it to its end.</summary>
    /// <param name="source">A readable stream, read from its current position. It is not closed.</param>
    /// <returns>The SHA-256 id of the bytes that were read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not readable.</exception>
    public static BlobId Compute(Stream source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(source));
        }

        Span<byte> digest = stackalloc byte[ByteLength];
        SHA256.HashData(source, digest);
        return new BlobId(digest);
    }

    /// <summary>Computes the id of the remaining content of a stream, reading it to its end.</summary>
    /// <param name="source">A readable stream, read from its current position. It is not closed.</param>
    /// <param name="cancellationToken">A token that cancels the read.</param>
    /// <returns>The SHA-256 id of the bytes that were read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="source"/> is not readable.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static async ValueTask<BlobId> ComputeAsync(Stream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (!source.CanRead)
        {
            throw new ArgumentException("The stream is not readable.", nameof(source));
        }

        byte[] digest = new byte[ByteLength];
        await SHA256.HashDataAsync(source, digest, cancellationToken).ConfigureAwait(false);
        return new BlobId(digest);
    }

    /// <summary>Copies the digest to a span.</summary>
    /// <param name="destination">The span, at least <see cref="ByteLength"/> bytes long.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="ByteLength"/> bytes.</exception>
    public void CopyTo(Span<byte> destination)
    {
        if (destination.Length < ByteLength)
        {
            throw new ArgumentException("The destination must have room for 32 bytes.", nameof(destination));
        }

        BinaryPrimitives.WriteUInt64BigEndian(destination, _part0);
        BinaryPrimitives.WriteUInt64BigEndian(destination[8..], _part1);
        BinaryPrimitives.WriteUInt64BigEndian(destination[16..], _part2);
        BinaryPrimitives.WriteUInt64BigEndian(destination[24..], _part3);
    }

    /// <summary>Returns the digest as a new array.</summary>
    /// <returns>An array of <see cref="ByteLength"/> bytes.</returns>
    public byte[] ToByteArray()
    {
        byte[] digest = new byte[ByteLength];
        CopyTo(digest);
        return digest;
    }

    /// <summary>Returns the short form: the first <see cref="ShortLength"/> hexadecimal digits, lowercase.</summary>
    /// <returns>Eight lowercase hexadecimal digits, for example <c>e3b0c442</c>.</returns>
    public string ToShortString()
    {
        return ToHexPrefix(ShortLength);
    }

    /// <summary>Returns the first digits of the text form, to extend the short form when two ids share a prefix.</summary>
    /// <param name="length">The number of hexadecimal digits, 1 to <see cref="HexLength"/>.</param>
    /// <returns>The first <paramref name="length"/> lowercase hexadecimal digits.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="length"/> is outside 1 to <see cref="HexLength"/>.</exception>
    public string ToHexPrefix(int length)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(length, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(length, HexLength);
        Span<char> buffer = stackalloc char[HexLength];
        WriteHex(buffer);
        return new string(buffer[..length]);
    }

    /// <summary>Tells whether the text form of this id starts with some hexadecimal digits.</summary>
    /// <param name="prefix">The digits, in either case. The empty text matches every id.</param>
    /// <returns><see langword="true"/> when <paramref name="prefix"/> is at most <see cref="HexLength"/> characters and is a prefix of the text form, ignoring case.</returns>
    public bool HasHexPrefix(ReadOnlySpan<char> prefix)
    {
        if (prefix.Length > HexLength)
        {
            return false;
        }

        Span<char> buffer = stackalloc char[HexLength];
        WriteHex(buffer);
        return buffer.StartsWith(prefix, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Parses the 64-digit text form.</summary>
    /// <param name="text">Exactly <see cref="HexLength"/> hexadecimal digits, in either case.</param>
    /// <returns>The id.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="text"/> is not 64 hexadecimal digits.</exception>
    public static BlobId Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return ParseCore(text);
    }

    /// <summary>Tries to parse the 64-digit text form.</summary>
    /// <param name="text">Exactly <see cref="HexLength"/> hexadecimal digits, in either case.</param>
    /// <param name="id">The id, or <c>default</c> when the text is not well-formed.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is 64 hexadecimal digits.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out BlobId id)
    {
        if (text.Length != HexLength)
        {
            id = default;
            return false;
        }

        Span<byte> digest = stackalloc byte[ByteLength];
        if (Convert.FromHexString(text, digest, out _, out int written) != OperationStatus.Done || written != ByteLength)
        {
            id = default;
            return false;
        }

        id = new BlobId(digest);
        return true;
    }

    /// <summary>Parses the 64-digit text form.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored; ids have one invariant form.</param>
    /// <returns>The id.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not 64 hexadecimal digits.</exception>
    public static BlobId Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return ParseCore(s);
    }

    /// <summary>Parses the 64-digit text form from a span.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored; ids have one invariant form.</param>
    /// <returns>The id.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not 64 hexadecimal digits.</exception>
    public static BlobId Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return ParseCore(s);
    }

    /// <summary>Tries to parse the 64-digit text form from a string.</summary>
    /// <param name="s">The text, or <see langword="null"/>.</param>
    /// <param name="provider">Ignored; ids have one invariant form.</param>
    /// <param name="result">The id, or <c>default</c> when parsing fails.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is 64 hexadecimal digits.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out BlobId result)
    {
        return TryParse(s.AsSpan(), out result);
    }

    /// <summary>Tries to parse the 64-digit text form from a span.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored; ids have one invariant form.</param>
    /// <param name="result">The id, or <c>default</c> when parsing fails.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is 64 hexadecimal digits.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out BlobId result)
    {
        return TryParse(s, out result);
    }

    /// <summary>Tells whether another id has the same digest.</summary>
    /// <param name="other">The id to compare with.</param>
    /// <returns><see langword="true"/> when all 32 bytes are equal.</returns>
    public bool Equals(BlobId other)
    {
        return _part0 == other._part0 && _part1 == other._part1 && _part2 == other._part2 && _part3 == other._part3;
    }

    /// <inheritdoc />
    public override bool Equals([NotNullWhen(true)] object? obj)
    {
        return obj is BlobId other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        // The digest is uniformly distributed, so folding its first eight bytes is a good hash.
        return (int)_part0 ^ (int)(_part0 >> 32);
    }

    /// <summary>Orders two ids by the bytes of their digests, which is the order of their text forms.</summary>
    /// <param name="other">The id to compare with.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    public int CompareTo(BlobId other)
    {
        int result = _part0.CompareTo(other._part0);
        if (result != 0)
        {
            return result;
        }

        result = _part1.CompareTo(other._part1);
        if (result != 0)
        {
            return result;
        }

        result = _part2.CompareTo(other._part2);
        return result != 0 ? result : _part3.CompareTo(other._part3);
    }

    /// <summary>Tells whether two ids have the same digest.</summary>
    /// <param name="left">The left id.</param>
    /// <param name="right">The right id.</param>
    /// <returns><see langword="true"/> when the digests are equal.</returns>
    public static bool operator ==(BlobId left, BlobId right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two ids have different digests.</summary>
    /// <param name="left">The left id.</param>
    /// <param name="right">The right id.</param>
    /// <returns><see langword="true"/> when the digests differ.</returns>
    public static bool operator !=(BlobId left, BlobId right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether the left id orders before the right id.</summary>
    /// <param name="left">The left id.</param>
    /// <param name="right">The right id.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is smaller.</returns>
    public static bool operator <(BlobId left, BlobId right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Tells whether the left id orders before or equal to the right id.</summary>
    /// <param name="left">The left id.</param>
    /// <param name="right">The right id.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is smaller or equal.</returns>
    public static bool operator <=(BlobId left, BlobId right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Tells whether the left id orders after the right id.</summary>
    /// <param name="left">The left id.</param>
    /// <param name="right">The right id.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is greater.</returns>
    public static bool operator >(BlobId left, BlobId right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Tells whether the left id orders after or equal to the right id.</summary>
    /// <param name="left">The left id.</param>
    /// <param name="right">The right id.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is greater or equal.</returns>
    public static bool operator >=(BlobId left, BlobId right)
    {
        return left.CompareTo(right) >= 0;
    }

    /// <summary>Returns the full text form.</summary>
    /// <returns>64 lowercase hexadecimal digits.</returns>
    public override string ToString()
    {
        return string.Create(HexLength, this, static (span, id) => id.WriteHex(span));
    }

    /// <summary>Formats the id.</summary>
    /// <param name="format">
    /// <see langword="null"/>, empty, <c>N</c> or <c>n</c> for the 64-digit form; <c>S</c> or <c>s</c> for the 8-digit short form.
    /// </param>
    /// <param name="formatProvider">Ignored; the form is culture-invariant.</param>
    /// <returns>The text, in lowercase hexadecimal.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not one of the formats above.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        return IsShortFormat(format) ? ToShortString() : ToString();
    }

    /// <summary>Formats the id into a span.</summary>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, 0 when the span is too small.</param>
    /// <param name="format">The format; see <see cref="ToString(string?, IFormatProvider?)"/>.</param>
    /// <param name="provider">Ignored; the form is culture-invariant.</param>
    /// <returns><see langword="true"/> when the text fit in <paramref name="destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not a supported format.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format = default, IFormatProvider? provider = null)
    {
        int length = IsShortFormat(format) ? ShortLength : HexLength;
        if (destination.Length < length)
        {
            charsWritten = 0;
            return false;
        }

        Span<char> buffer = stackalloc char[HexLength];
        WriteHex(buffer);
        buffer[..length].CopyTo(destination);
        charsWritten = length;
        return true;
    }

    private static bool IsShortFormat(ReadOnlySpan<char> format)
    {
        if (format.IsEmpty || format is "N" or "n")
        {
            return false;
        }

        if (format is "S" or "s")
        {
            return true;
        }

        throw new FormatException("The format '" + new string(format) + "' is not supported for a blob id: use N for 64 digits or S for the 8-digit short form.");
    }

    private static BlobId ParseCore(ReadOnlySpan<char> text)
    {
        if (!TryParse(text, out BlobId id))
        {
            throw new FormatException("The text is not a blob id: expected exactly 64 hexadecimal digits.");
        }

        return id;
    }

    private void WriteHex(Span<char> destination)
    {
        Span<byte> digest = stackalloc byte[ByteLength];
        CopyTo(digest);
        Convert.TryToHexStringLower(digest, destination, out _);
    }
}
