// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Formats.Odf.Flat;

/// <summary>What became of the content of an <c>office:binary-data</c> element.</summary>
internal enum Base64BlobStatus
{
    /// <summary>The content was decoded into a blob of the store.</summary>
    Stored,

    /// <summary>The element has no content (or only white space), so there is nothing to store.</summary>
    Empty,

    /// <summary>The content is not valid base64; nothing was stored.</summary>
    Invalid,
}

/// <summary>The outcome of decoding one <c>office:binary-data</c> element.</summary>
/// <param name="Status">What became of the content.</param>
/// <param name="Id">The id of the blob in the store; <c>default</c> unless <paramref name="Status"/> is <see cref="Base64BlobStatus.Stored"/>.</param>
/// <param name="Length">The number of decoded bytes.</param>
/// <param name="Prefix">The first bytes of the decoded content (at most <see cref="Base64BlobDecoder.PrefixLength"/>), which name its kind.</param>
internal readonly record struct Base64BlobResult(Base64BlobStatus Status, BlobId Id, long Length, ReadOnlyMemory<byte> Prefix);

/// <summary>
/// Decodes the base64 content of an <c>office:binary-data</c> element of a flat OpenDocument file into a blob, in a streaming way
/// (FR-ODP-021): the text is read from the XML reader in chunks of a few thousand characters, decoded into a small buffer and handed to the blob
/// store as a stream, so that neither the text nor the decoded bytes of an element are ever held whole in memory (the store keeps them in memory
/// only up to its budget, and in a temporary file beyond it).
/// </summary>
/// <remarks>
/// <para>
/// The reader must be on the <c>office:binary-data</c> start element. When <see cref="Decode"/> returns, the reader is on the last node of the
/// element: its end element, or the element itself when it is empty. A content that is not valid base64 is not an error of the document:
/// <see cref="Base64BlobStatus.Invalid"/> comes back, the reader has been moved to the end of the element, and the caller decides what to report.
/// </para>
/// <para>
/// The decoded size of one element is bounded by <see cref="OdpLimits.MaxBase64PayloadBytes"/> (FR-ODP-450, one GiB by default) and by <c>MaxEntryUncompressedBytes</c> of the
/// operation, whichever is smaller; the limit is checked while decoding, so a huge payload fails at the limit and not after it was stored.
/// </para>
/// </remarks>
internal static class Base64BlobDecoder
{
    /// <summary>The most decoded bytes of one element: 1 GiB (FR-ODP-450).</summary>
    public const long MaxDecodedBytes = OdpLimits.DefaultMaxBase64PayloadBytes;

    /// <summary>The number of leading bytes of the content that <see cref="Base64BlobResult.Prefix"/> keeps.</summary>
    public const int PrefixLength = 512;

    /// <summary>Decodes the content of the <c>office:binary-data</c> element that the reader is on into a blob.</summary>
    /// <param name="reader">The reader, on the start element.</param>
    /// <param name="blobs">The store that receives the blob.</param>
    /// <param name="scope">The operation: limits, cancellation, diagnostics.</param>
    /// <param name="limits">The ODP limits, or <see langword="null"/> for those that the limits of the operation give.</param>
    /// <returns>The outcome.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The decoded content is larger than <see cref="MaxDecodedBytes"/> or the entry limit of the operation (PS0511).</exception>
    public static Base64BlobResult Decode(XmlReader reader, BlobStore blobs, OperationScope scope, OdpLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(scope);

        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            return new Base64BlobResult(Base64BlobStatus.Empty, default, 0, ReadOnlyMemory<byte>.Empty);
        }

        using var content = new ContentStream(reader, scope, limits ?? OdpLimits.From(scope.Limits));
        try
        {
            if (!content.Prime())
            {
                return new Base64BlobResult(Base64BlobStatus.Empty, default, 0, ReadOnlyMemory<byte>.Empty);
            }

            BlobId id = blobs.Add(content, scope.Cancellation);
            return new Base64BlobResult(Base64BlobStatus.Stored, id, content.Total, content.GetPrefix());
        }
        catch (InvalidDataException)
        {
            SkipToEnd(reader, depth);
            return new Base64BlobResult(Base64BlobStatus.Invalid, default, 0, ReadOnlyMemory<byte>.Empty);
        }
    }

    // Moves the reader to the end element of the element that started at the given depth (no move when it is there already).
    private static void SkipToEnd(XmlReader reader, int depth)
    {
        while (reader.Depth > depth || reader.NodeType != XmlNodeType.EndElement)
        {
            if (!reader.Read())
            {
                return;
            }
        }
    }

    /// <summary>
    /// A read-only stream over the decoded content of the element: each read takes more characters from the XML reader when the decoded buffer
    /// is used up. It fails with <see cref="InvalidDataException"/> (never leaving this file) on content that is not base64.
    /// </summary>
    private sealed class ContentStream : Stream
    {
        private const int CharChunk = 8192;

        private readonly XmlReader _reader;
        private readonly OperationScope _scope;
        private readonly long _maxBytes;
        private readonly LimitId _limit;
        private readonly char[] _chars = ArrayPool<char>.Shared.Rent(CharChunk);
        private readonly byte[] _bytes = ArrayPool<byte>.Shared.Rent(CharChunk);
        private readonly byte[] _prefix = new byte[PrefixLength];
        private Base64Decoder _decoder;
        private CancellationCheckpoint _checkpoint;
        private string? _text;
        private int _textPosition;
        private bool _inText;
        private int _bytesPosition;
        private int _bytesLength;
        private int _prefixLength;
        private bool _ended;
        private bool _disposed;

        public ContentStream(XmlReader reader, OperationScope scope, OdpLimits limits)
        {
            _reader = reader;
            _scope = scope;
            _maxBytes = limits.GetBase64PayloadBound(scope.Limits, out _limit);
            _checkpoint = scope.CreateCheckpoint(16);
        }

        public long Total { get; private set; }

        public override bool CanRead => !_disposed;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        /// <summary>Decodes the first piece, so that an element without content is told from one with content before a blob is made for it.</summary>
        /// <returns><see langword="true"/> when there is at least one decoded byte.</returns>
        public bool Prime()
        {
            while (_bytesPosition >= _bytesLength && !_ended)
            {
                Fill();
            }

            return _bytesPosition < _bytesLength;
        }

        public ReadOnlyMemory<byte> GetPrefix()
        {
            return _prefix.AsMemory(0, _prefixLength);
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            ValidateBufferArguments(buffer, offset, count);
            return Read(buffer.AsSpan(offset, count));
        }

        public override int Read(Span<byte> buffer)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (buffer.IsEmpty)
            {
                return 0;
            }

            while (_bytesPosition >= _bytesLength)
            {
                if (_ended)
                {
                    return 0;
                }

                Fill();
            }

            int count = Math.Min(buffer.Length, _bytesLength - _bytesPosition);
            _bytes.AsSpan(_bytesPosition, count).CopyTo(buffer);
            _bytesPosition += count;
            return count;
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_disposed)
            {
                _disposed = true;
                ArrayPool<char>.Shared.Return(_chars);
                ArrayPool<byte>.Shared.Return(_bytes);
            }

            base.Dispose(disposing);
        }

        // Decodes the next piece of the element's text into the byte buffer; at the end of the element it checks that the text was complete.
        private void Fill()
        {
            _checkpoint.Tick();
            int count = NextChars();
            _bytesPosition = 0;
            _bytesLength = 0;
            if (count == 0)
            {
                _ended = true;
                if (!_decoder.IsComplete)
                {
                    throw new InvalidDataException("The base64 text ends inside a group.");
                }

                return;
            }

            OperationStatus status = _decoder.Decode(_chars.AsSpan(0, count), _bytes, false, out _, out int written);
            if (status != OperationStatus.Done)
            {
                // The byte buffer has a byte for every character, so only invalid data can stop the decoder.
                throw new InvalidDataException("The text is not base64.");
            }

            Total += written;
            if (Total > _maxBytes)
            {
                ThrowTooLarge();
            }

            int room = PrefixLength - _prefixLength;
            if (room > 0 && written > 0)
            {
                int take = Math.Min(room, written);
                _bytes.AsSpan(0, take).CopyTo(_prefix.AsSpan(_prefixLength));
                _prefixLength += take;
            }

            _bytesLength = written;
        }

        // Gives the next characters of the element's text (comments and processing instructions are skipped); 0 at the end element.
        private int NextChars()
        {
            while (true)
            {
                if (_inText)
                {
                    int count = ReadText();
                    if (count > 0)
                    {
                        return count;
                    }

                    _inText = false;
                }

                if (!_reader.Read())
                {
                    return 0;
                }

                switch (_reader.NodeType)
                {
                    case XmlNodeType.Text:
                    case XmlNodeType.CDATA:
                    case XmlNodeType.Whitespace:
                    case XmlNodeType.SignificantWhitespace:
                        _inText = true;
                        _text = null;
                        _textPosition = 0;
                        break;
                    case XmlNodeType.EndElement:
                        return 0;
                    case XmlNodeType.Element:
                        throw new InvalidDataException("An element inside the base64 content.");
                    default:
                        break;
                }
            }
        }

        // The characters of the current text node: in chunks from the reader, or from its value when it cannot give chunks.
        private int ReadText()
        {
            if (_reader.CanReadValueChunk)
            {
                return _reader.ReadValueChunk(_chars, 0, _chars.Length);
            }

            _text ??= _reader.Value;
            int count = Math.Min(_chars.Length, _text.Length - _textPosition);
            _text.CopyTo(_textPosition, _chars, 0, count);
            _textPosition += count;
            return count;
        }

        [DoesNotReturn]
        private void ThrowTooLarge()
        {
            DiagnosticLocation? location = null;
            if (_reader is IXmlLineInfo info && info.HasLineInfo())
            {
                location = new DiagnosticLocation(Line: info.LineNumber, Column: info.LinePosition);
            }

            _scope.Diagnostics.ThrowLimitExceeded(_limit, _maxBytes, Total, location);
        }
    }
}
