// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Text;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Xml;

/// <summary>How the bytes of an XML entity encode its first characters (XML 1.0 Appendix F).</summary>
internal enum XmlByteFamily
{
    /// <summary>No byte order mark, and the first bytes read as ASCII: UTF-8 or a declared single- or multi-byte encoding.</summary>
    AsciiCompatible,

    /// <summary>A UTF-8 byte order mark.</summary>
    Utf8Bom,

    /// <summary>UTF-16 little endian, with a byte order mark or recognized from <c>3C 00 3F 00</c>.</summary>
    Utf16LittleEndian,

    /// <summary>UTF-16 big endian, with a byte order mark or recognized from <c>00 3C 00 3F</c>.</summary>
    Utf16BigEndian,

    /// <summary>UTF-32, EBCDIC or another family that the framework reader detects on its own.</summary>
    Other,
}

/// <summary>
/// The encoding policy of the safe XML reader (FR-PKG-442, FR-PKG-443): UTF-8 and UTF-16, with or without a byte order mark, go to
/// the framework reader as they are; another declared encoding is decoded leniently through the code-page encodings of the framework
/// and reported with PS0690; a declaration of XML 1.1 is reported with PS0691 and read as XML 1.0.
/// </summary>
/// <remarks>
/// The policy reads a prefix of at most <see cref="PrefixLength"/> bytes, enough for any practical XML declaration, inspects it, and
/// hands on a stream that replays the prefix and continues with the rest of the input, so that the input need not be seekable. The
/// code-page encodings are taken from <see cref="CodePagesEncodingProvider.Instance"/> without registering the provider, so the
/// process-wide encoding table is not changed.
/// </remarks>
internal static class XmlEncodingPolicy
{
    /// <summary>The most bytes read ahead to find the byte order mark and the XML declaration.</summary>
    internal const int PrefixLength = 1024;

    /// <summary>
    /// The length below which a part tells the framework reader how long it is: the size of the buffers that the framework reader allocates for a
    /// stream of unknown length, 4,096 bytes and characters. A longer part reads in buffers of that size, as it does without the length.
    /// </summary>
    internal const int SizedBufferLimit = 4096;

    private const int Utf8CodePage = 65001;
    private const int Utf16LittleEndianCodePage = 1200;
    private const int Utf16BigEndianCodePage = 1201;

    /// <summary>Reads the prefix of the input, reports what the policy finds and returns the input the framework reader gets.</summary>
    /// <param name="input">The part's bytes, already limited to <c>MaxXmlPartBytes</c>.</param>
    /// <param name="options">The reader options.</param>
    /// <param name="diagnostics">The reporter that receives PS0690 and PS0691, or <see langword="null"/> to report nothing (the second read of a part, for invalid-character recovery, which reported them on the first).</param>
    /// <param name="location">The part, for the diagnostics, or <see langword="null"/>.</param>
    /// <returns>Either a stream for the framework reader to decode or a text reader that the policy decodes.</returns>
    public static PreparedInput Prepare(Stream input, SafeXmlReaderOptions options, DiagnosticsReporter? diagnostics, DiagnosticLocation? location)
    {
        return Prepare(input, options, diagnostics, location, -1, pooled: false);
    }

    /// <summary>Reads the prefix of the input, reports what the policy finds and returns the input the framework reader gets, for a part of a known length that reads in a buffer of the pool.</summary>
    /// <param name="input">The part's bytes, already limited to <c>MaxXmlPartBytes</c>.</param>
    /// <param name="options">The reader options.</param>
    /// <param name="diagnostics">The reporter that receives PS0690 and PS0691, or <see langword="null"/> to report nothing.</param>
    /// <param name="location">The part, for the diagnostics, or <see langword="null"/>.</param>
    /// <param name="lengthHint">
    /// The number of bytes the input has, or a negative number when that is not known. A length of at least 1 and below <see cref="SizedBufferLimit"/>
    /// is told to the framework reader, which sizes its buffers to it; any other is not told (a stream of length 0 reads to the framework reader as an
    /// empty document, whatever it holds).
    /// </param>
    /// <param name="pooled"><see langword="true"/> to read the prefix in a buffer of <see cref="ArrayPool{T}.Shared"/>, which disposing <see cref="PreparedInput.Replay"/> gives back.</param>
    /// <returns>Either a stream for the framework reader to decode or a text reader that the policy decodes.</returns>
    public static PreparedInput Prepare(Stream input, SafeXmlReaderOptions options, DiagnosticsReporter? diagnostics, DiagnosticLocation? location, long lengthHint, bool pooled)
    {
        byte[] prefix = pooled ? ArrayPool<byte>.Shared.Rent(PrefixLength) : new byte[PrefixLength];
        int length = ReadPrefix(input, prefix);
        XmlPrefix info = Inspect(prefix.AsSpan(0, length));

        if (info.IsXml11)
        {
            diagnostics?.Report(DiagnosticDescriptors.Xml11Document, location);
            prefix[info.VersionMinorByteOffset] = (byte)'0';
        }

        var replay = new PrefixReplayStream(prefix, length, input, lengthHint is > 0 and < SizedBufferLimit ? lengthHint : -1, pooled);
        IDisposable? lease = pooled ? replay : null;
        if (info.Family != XmlByteFamily.AsciiCompatible || info.DeclaredEncoding is not { } name)
        {
            return new PreparedInput(replay, null, info.Family, lease);
        }

        Encoding? encoding = Resolve(name);
        if (encoding is null || encoding.CodePage == Utf8CodePage)
        {
            // An unknown name is left to the framework reader, which fails with its XML error.
            return new PreparedInput(replay, null, info.Family, lease);
        }

        if (encoding.CodePage is Utf16LittleEndianCodePage or Utf16BigEndianCodePage)
        {
            // Bytes that read as ASCII cannot be UTF-16 whatever the declaration says (a common slip of writers that serialize to a
            // string first); they are read as the UTF-8 they are.
            return new PreparedInput(null, CreateText(replay, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)), info.Family, lease);
        }

        if (options.ReportNonUtfEncoding)
        {
            diagnostics?.Report(DiagnosticDescriptors.NonUtfXmlEncoding, location);
        }

        return new PreparedInput(null, CreateText(replay, encoding), info.Family, lease);
    }

    /// <summary>Inspects the first bytes of an XML entity: its byte family, byte order mark and XML declaration.</summary>
    /// <param name="prefix">The first bytes; a declaration that does not end inside them is treated as absent.</param>
    /// <returns>What the prefix says.</returns>
    public static XmlPrefix Inspect(ReadOnlySpan<byte> prefix)
    {
        (XmlByteFamily family, int bom) = DetectFamily(prefix);
        if (family == XmlByteFamily.Other)
        {
            return new XmlPrefix(family, bom, null, null, -1);
        }

        var scanner = new DeclarationScanner(prefix, family, bom);
        return scanner.Scan();
    }

    /// <summary>Resolves an encoding name through the code-page encodings and then the encodings of the framework.</summary>
    /// <param name="name">The declared name.</param>
    /// <returns>The encoding, or <see langword="null"/> when the name is unknown.</returns>
    public static Encoding? Resolve(string name)
    {
        Encoding? encoding = CodePagesEncodingProvider.Instance.GetEncoding(name);
        if (encoding is not null)
        {
            return encoding;
        }

        try
        {
            return Encoding.GetEncoding(name);
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
        {
            // ArgumentException: no such encoding. NotSupportedException: a name that the framework knows and disables, UTF-7 (SYSLIB0001).
            return null;
        }
    }

    private static StreamReader CreateText(Stream replay, Encoding encoding)
    {
        return new StreamReader(replay, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
    }

    // The buffer may be longer than the prefix when it comes from the pool.
    private static int ReadPrefix(Stream input, byte[] prefix)
    {
        int total = 0;
        while (total < PrefixLength)
        {
            int read = input.Read(prefix, total, PrefixLength - total);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total;
    }

    private static (XmlByteFamily Family, int Bom) DetectFamily(ReadOnlySpan<byte> b)
    {
        if (b.Length >= 4 && ((b[0] == 0 && b[1] == 0) || (b[2] == 0 && b[3] == 0)))
        {
            // Two zero bytes in a row at the start: UTF-32 or UCS-4 in any byte order, with or without byte order mark. UTF-16 has at
            // most one zero byte in each unit of an XML start, and UTF-8 has none.
            return (XmlByteFamily.Other, 0);
        }

        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF)
        {
            return (XmlByteFamily.Utf8Bom, 3);
        }

        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE)
        {
            return (XmlByteFamily.Utf16LittleEndian, 2);
        }

        if (b.Length >= 2 && b[0] == 0xFE && b[1] == 0xFF)
        {
            return (XmlByteFamily.Utf16BigEndian, 2);
        }

        if (b.Length >= 4 && b[0] == 0x3C && b[1] == 0 && b[2] == 0x3F && b[3] == 0)
        {
            return (XmlByteFamily.Utf16LittleEndian, 0);
        }

        if (b.Length >= 4 && b[0] == 0 && b[1] == 0x3C && b[2] == 0 && b[3] == 0x3F)
        {
            return (XmlByteFamily.Utf16BigEndian, 0);
        }

        if (b.Length >= 4 && b[0] == 0x4C && b[1] == 0x6F && b[2] == 0xA7 && b[3] == 0x94)
        {
            // EBCDIC "<?xm".
            return (XmlByteFamily.Other, 0);
        }

        return (XmlByteFamily.AsciiCompatible, 0);
    }

    /// <summary>The input that the framework reader gets: a stream to decode itself, or a text reader that the policy decodes.</summary>
    /// <param name="Stream">The stream, or <see langword="null"/> when <paramref name="Text"/> is used.</param>
    /// <param name="Text">The decoded text, or <see langword="null"/> when <paramref name="Stream"/> is used.</param>
    /// <param name="Family">How the bytes encode the first characters; invalid-character recovery decodes a <paramref name="Stream"/> by it.</param>
    /// <param name="Replay">The stream that replays the prefix and gives the prefix buffer back when it is disposed, or <see langword="null"/> when the buffer is not pooled. Dispose it after the reader that reads it.</param>
    internal readonly record struct PreparedInput(Stream? Stream, TextReader? Text, XmlByteFamily Family = XmlByteFamily.AsciiCompatible, IDisposable? Replay = null);

    /// <summary>What the first bytes of an XML entity say.</summary>
    /// <param name="Family">The byte family.</param>
    /// <param name="BomLength">The length of the byte order mark, 0 when there is none.</param>
    /// <param name="Version">The declared version, or <see langword="null"/> when there is no complete declaration.</param>
    /// <param name="DeclaredEncoding">The declared encoding, or <see langword="null"/>.</param>
    /// <param name="VersionMinorByteOffset">The byte offset of the last character of the version value, or -1.</param>
    internal readonly record struct XmlPrefix(
        XmlByteFamily Family,
        int BomLength,
        string? Version,
        string? DeclaredEncoding,
        int VersionMinorByteOffset)
    {
        /// <summary>Gets a value indicating whether the declaration says version 1.1.</summary>
        public bool IsXml11 => Version == "1.1" && VersionMinorByteOffset >= 0;
    }

    /// <summary>Reads the pseudo-attributes of an XML declaration from the ASCII characters of a prefix.</summary>
    private ref struct DeclarationScanner
    {
        private readonly ReadOnlySpan<byte> _bytes;
        private readonly XmlByteFamily _family;
        private readonly int _bom;
        private int _index;

        public DeclarationScanner(ReadOnlySpan<byte> bytes, XmlByteFamily family, int bom)
        {
            _bytes = bytes;
            _family = family;
            _bom = bom;
            _index = 0;
        }

        public XmlPrefix Scan()
        {
            var none = new XmlPrefix(_family, _bom, null, null, -1);
            foreach (char expected in "<?xml")
            {
                if (Next() != expected)
                {
                    return none;
                }
            }

            if (!IsSpace(Peek()))
            {
                return none;
            }

            string? version = null;
            string? encoding = null;
            int versionEnd = -1;
            while (true)
            {
                bool spaced = SkipSpace();
                char c = Peek();
                if (c == '?')
                {
                    _index++;
                    return Next() == '>' && version is not null
                        ? new XmlPrefix(_family, _bom, version, encoding, versionEnd < 0 ? -1 : ByteOffset(versionEnd))
                        : none;
                }

                if (!spaced || !TryReadPseudoAttribute(out string name, out string value, out int valueEnd))
                {
                    return none;
                }

                if (name == "version")
                {
                    version = value;
                    versionEnd = valueEnd;
                }
                else if (name == "encoding")
                {
                    encoding = value;
                }
            }
        }

        private static bool IsSpace(char c)
        {
            return c is ' ' or '\t' or '\r' or '\n';
        }

        private bool TryReadPseudoAttribute(out string name, out string value, out int valueEnd)
        {
            name = string.Empty;
            value = string.Empty;
            valueEnd = -1;
            int start = _index;
            while (Peek() is >= 'a' and <= 'z')
            {
                _index++;
            }

            if (_index == start)
            {
                return false;
            }

            name = Slice(start, _index);
            _ = SkipSpace();
            if (Next() != '=')
            {
                return false;
            }

            _ = SkipSpace();
            char quote = Next();
            if (quote is not ('"' or '\''))
            {
                return false;
            }

            int valueStart = _index;
            while (true)
            {
                char c = Next();
                if (c == quote)
                {
                    break;
                }

                if (c == '\0' || c == '<')
                {
                    return false;
                }
            }

            valueEnd = _index - 2;
            value = Slice(valueStart, _index - 1);
            return true;
        }

        private bool SkipSpace()
        {
            bool any = false;
            while (IsSpace(Peek()))
            {
                _index++;
                any = true;
            }

            return any;
        }

        private char Next()
        {
            char c = Peek();
            _index++;
            return c;
        }

        /// <summary>The ASCII character at the current index, or <c>'\0'</c> at the end of the prefix or for a non-ASCII unit.</summary>
        private readonly char Peek()
        {
            return CharAt(_index);
        }

        private readonly char CharAt(int index)
        {
            int unit = _family is XmlByteFamily.Utf16LittleEndian or XmlByteFamily.Utf16BigEndian ? 2 : 1;
            int offset = _bom + (index * unit);
            if (index < 0 || offset + unit > _bytes.Length || index >= PrefixLength)
            {
                return '\0';
            }

            int value = _family switch
            {
                XmlByteFamily.Utf16LittleEndian => _bytes[offset + 1] == 0 ? _bytes[offset] : 0x100,
                XmlByteFamily.Utf16BigEndian => _bytes[offset] == 0 ? _bytes[offset + 1] : 0x100,
                _ => _bytes[offset],
            };
            return value is > 0 and < 0x80 ? (char)value : '\0';
        }

        private readonly int ByteOffset(int index)
        {
            return _family switch
            {
                XmlByteFamily.Utf16LittleEndian => _bom + (index * 2),
                XmlByteFamily.Utf16BigEndian => _bom + (index * 2) + 1,
                _ => _bom + index,
            };
        }

        private readonly string Slice(int start, int end)
        {
            var builder = new StringBuilder(end - start);
            for (int i = start; i < end; i++)
            {
                builder.Append(CharAt(i));
            }

            return builder.ToString();
        }
    }

    /// <summary>A read-only stream that returns a prefix that was read ahead and then the rest of the wrapped stream, which it leaves open.</summary>
    private sealed class PrefixReplayStream : Stream
    {
        private readonly int _length;
        private readonly Stream _inner;
        private readonly long _sizeHint;
        private readonly bool _pooled;
        private byte[]? _prefix;
        private int _position;
        private long _delivered;

        public PrefixReplayStream(byte[] prefix, int length, Stream inner, long sizeHint, bool pooled)
        {
            _prefix = prefix;
            _length = length;
            _inner = inner;
            _sizeHint = sizeHint;
            _pooled = pooled;
        }

        public override bool CanRead => true;

        // The framework reader sizes its byte and character buffers from the length of a seekable stream (XmlReader.CalcBufferSize) and never
        // seeks: a stream of a short part of known length says that it can, so that the part is read in buffers of its own size. Seek and
        // Position are not supported, as before.
        public override bool CanSeek => _sizeHint >= 0;

        public override bool CanWrite => false;

        public override long Length => _sizeHint >= 0 ? _sizeHint : throw new NotSupportedException("The stream has no length.");

        // The bytes delivered so far: what a sequential stream that says it can seek has to answer to a caller that asks, such as Stream.CopyTo.
        public override long Position
        {
            get => _delivered;
            set => throw new NotSupportedException("The stream is not seekable.");
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            if (buffer.IsEmpty)
            {
                return 0;
            }

            if (_position < _length)
            {
                byte[] prefix = _prefix ?? throw new ObjectDisposedException(nameof(PrefixReplayStream));
                int count = Math.Min(buffer.Length, _length - _position);
                prefix.AsSpan(_position, count).CopyTo(buffer);
                _position += count;
                _delivered += count;
                return count;
            }

            int read = _inner.Read(buffer);
            _delivered += read;
            return read;
        }

        public override void Flush()
        {
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && _pooled && _prefix is { } prefix)
            {
                // The prefix buffer is the pool's again; the wrapped stream stays open, as it always did.
                _prefix = null;
                ArrayPool<byte>.Shared.Return(prefix);
            }

            base.Dispose(disposing);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException("The stream is not seekable.");
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException("The stream is read-only.");
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException("The stream is read-only.");
        }
    }
}
