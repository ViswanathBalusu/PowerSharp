// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using PowerSharp.Packaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Xml;

/// <summary>
/// Recovers an XML part that contains characters XML 1.0 forbids (spec 06 section 6.15, FR-PKG-444): the part is read again with
/// character checking off through a filter that replaces each forbidden character with U+FFFD, and PS0692 reports how many were replaced.
/// </summary>
/// <remarks>
/// <para>
/// The framework reader always checks the characters of the markup it parses, whatever <see cref="XmlReaderSettings.CheckCharacters"/>
/// says, so the filter sits between the decoded text and the reader and replaces the characters before the reader sees them: the control
/// characters other than tab, line feed and carriage return, U+FFFE and U+FFFF, and unpaired surrogates. Numeric character references to
/// such characters (<c>&amp;#1;</c>) are replaced too, because with character checking off the reader would hand them on as they are. The
/// filter does not track markup, so a reference of that kind inside a comment or a CDATA section, where it is literal text, is replaced as
/// well.
/// </para>
/// <para>
/// <see cref="LimitedXmlReader"/> uses an instance when its reader fails on such a character. The instance opens the part again (a
/// seekable input is read from the position it had; otherwise the opener of the reader factory provides a fresh stream), rebuilds the
/// reader over it and moves it past the nodes that the consumer has already seen, which are the same because the characters before the
/// failure were valid. Without recovery (the option is off, the input cannot be read again, or the encoding cannot be decoded here), the
/// failure is a <see cref="CorruptDocumentException"/>.
/// </para>
/// <para>
/// An <see cref="XmlException"/> is taken for a forbidden character by its message, because the framework gives no other way to tell. The
/// resources of the XML reader are not localized in the shared framework, so the message is English; a message of another wording is
/// not recognized and the <see cref="XmlException"/> reaches the caller as it is.
/// </para>
/// </remarks>
internal sealed class InvalidCharacterRecovery : IDisposable
{
    private readonly Stream? _seekableInput;
    private readonly long _origin;
    private readonly Func<Stream>? _open;
    private readonly SafeXmlReaderOptions _options;
    private readonly OperationScope _scope;
    private readonly DiagnosticLocation? _location;
    private Stream? _owned;
    private ReplacingTextReader? _filter;
    private bool _completed;
    private bool _disposed;

    private InvalidCharacterRecovery(
        Stream? seekableInput,
        Func<Stream>? open,
        Stream? first,
        SafeXmlReaderOptions options,
        OperationScope scope,
        string? partName)
    {
        _seekableInput = seekableInput;
        _origin = seekableInput?.Position ?? 0;
        _open = open;
        _owned = first;
        _options = options;
        _scope = scope;
        _location = partName is null ? null : new DiagnosticLocation(PartName: partName);
    }

    /// <summary>Creates the recovery of a reader over a seekable stream, which is read again from the position it has now.</summary>
    /// <param name="input">The seekable input; it stays the caller's.</param>
    /// <param name="options">The reader options.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="partName">The part name for diagnostics, or <see langword="null"/>.</param>
    /// <returns>The recovery.</returns>
    public static InvalidCharacterRecovery ForSeekable(Stream input, SafeXmlReaderOptions options, OperationScope scope, string? partName)
    {
        return new InvalidCharacterRecovery(input, null, null, options, scope, partName);
    }

    /// <summary>Creates the recovery of a reader whose part is opened by a function.</summary>
    /// <param name="open">Opens the part. Every stream it returns belongs to the recovery, which disposes it.</param>
    /// <param name="first">The stream that the reader reads first, from <paramref name="open"/>.</param>
    /// <param name="options">The reader options.</param>
    /// <param name="scope">The operation.</param>
    /// <param name="partName">The part name for diagnostics, or <see langword="null"/>.</param>
    /// <returns>The recovery.</returns>
    public static InvalidCharacterRecovery ForOpener(Func<Stream> open, Stream first, SafeXmlReaderOptions options, OperationScope scope, string? partName)
    {
        return new InvalidCharacterRecovery(null, open, first, options, scope, partName);
    }

    /// <summary>Tells whether an XML error is about a character that XML 1.0 forbids.</summary>
    /// <param name="exception">The error of the framework reader.</param>
    /// <returns><see langword="true"/> for an invalid character or an invalid surrogate pair; a character that cannot be part of a name is not one.</returns>
    public static bool IsInvalidCharacterError(XmlException exception)
    {
        string message = exception.Message;
        return message.Contains("is an invalid character", StringComparison.Ordinal)
            || message.Contains("surrogate", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Reads the part again with the forbidden characters replaced and returns a reader that stands where the failed one stood.
    /// </summary>
    /// <param name="cause">The failure of the first reader.</param>
    /// <param name="nodesRead">How many nodes the failed reader moved to before it failed.</param>
    /// <returns>The new reader, positioned on the last of those nodes; <see langword="null"/> when recovery is off or not possible.</returns>
    public XmlReader? Recover(XmlException cause, long nodesRead)
    {
        ArgumentNullException.ThrowIfNull(cause);
        if (!_options.RecoverInvalidCharacters || _filter is not null)
        {
            return null;
        }

        Stream? stream = OpenFresh();
        if (stream is null)
        {
            return null;
        }

        var limited = new LimitedReadStream(stream, _scope.Budget, LimitIds.MaxXmlPartBytes, _location, leaveOpen: true);
        XmlEncodingPolicy.PreparedInput prepared = XmlEncodingPolicy.Prepare(limited, _options, null, _location);
        TextReader? text = prepared.Text ?? Decode(prepared);
        if (text is null)
        {
            return null;
        }

        _filter = new ReplacingTextReader(text);
        XmlReaderSettings settings = SafeXml.CreateReaderSettings(_options, _scope.Limits);

        // FR-PKG-444: the part is read with character checking off. The filter has taken the forbidden characters out of the text.
        settings.CheckCharacters = false;
        var fresh = XmlReader.Create(_filter, settings);
        try
        {
            for (long node = 0; node < nodesRead; node++)
            {
                if (!fresh.Read())
                {
                    fresh.Dispose();
                    return null;
                }
            }
        }
        catch (XmlException)
        {
            // The nodes before the failure were read once without trouble; if they are not now, the part is not recoverable.
            fresh.Dispose();
            return null;
        }

        return fresh;
    }

    /// <summary>
    /// Reports PS0692 with the number of characters that were replaced, once, when the reader has read the part to its end or is closed.
    /// Does nothing when nothing was replaced.
    /// </summary>
    public void Complete()
    {
        if (_completed || _filter is null)
        {
            return;
        }

        _completed = true;
        long count = _filter.ReplacedCount;
        if (count > 0)
        {
            _scope.Diagnostics.Report(
                DiagnosticDescriptors.InvalidXmlCharactersReplaced,
                _location,
                [new KeyValuePair<string, string>("count", MessageText.Invariant(count))]);
        }
    }

    /// <summary>Fails with <see cref="CorruptDocumentException"/> for a part whose characters cannot be recovered, after reporting it.</summary>
    /// <param name="diagnostics">The reporter of the operation.</param>
    /// <param name="partName">The part name, or <see langword="null"/>.</param>
    /// <param name="cause">The failure of the framework reader.</param>
    /// <param name="recoveryAttempted">Whether recovery was possible and did not help, instead of being off or impossible.</param>
    /// <exception cref="CorruptDocumentException">Always.</exception>
    [DoesNotReturn]
    public static void ThrowCorrupt(DiagnosticsReporter diagnostics, string? partName, XmlException cause, bool recoveryAttempted)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        ArgumentNullException.ThrowIfNull(cause);
        int line = cause.LineNumber;
        int position = cause.LinePosition;
        var location = new DiagnosticLocation(
            PartName: partName,
            Line: line > 0 ? line : null,
            Column: line > 0 && position > 0 ? position : null);
        string where = line > 0 ? string.Create(CultureInfo.InvariantCulture, $" (line {line}, position {position})") : string.Empty;
        string reason = recoveryAttempted
            ? "The XML part contains a character that XML 1.0 forbids and it could not be replaced" + where + "."
            : "The XML part contains a character that XML 1.0 forbids" + where + ".";

        // The code of PS0692 stands for the forbidden characters of a part in both outcomes, replaced and failed; no code of its own is
        // registered for the failure (spec gap), so the diagnostic is the error form of PS0692.
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.InvalidXmlCharactersReplaced;
        var diagnostic = new Diagnostic
        {
            Code = descriptor.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.SourceCorruption,
            Message = reason,
            Location = location,
        };
        diagnostics.ReportAndThrow(diagnostic, new CorruptDocumentException(descriptor.Code, reason, location, cause));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _filter?.Dispose();
        _owned?.Dispose();
        _owned = null;
    }

    // A fresh stream of the part, or null when the input cannot be read again.
    private Stream? OpenFresh()
    {
        if (_seekableInput is not null)
        {
            _seekableInput.Position = _origin;
            return _seekableInput;
        }

        if (_open is null)
        {
            return null;
        }

        _owned?.Dispose();
        _owned = null;
        _owned = _open();
        return _owned;
    }

    // The text of bytes that the framework reader would decode itself (UTF-8, UTF-16); the filter needs the text. A byte order mark is
    // skipped by the encodings. UTF-32 and EBCDIC are not decoded here.
    private static StreamReader? Decode(XmlEncodingPolicy.PreparedInput prepared)
    {
        Encoding? encoding = prepared.Family switch
        {
            XmlByteFamily.Utf8Bom or XmlByteFamily.AsciiCompatible => Encoding.UTF8,
            XmlByteFamily.Utf16LittleEndian => Encoding.Unicode,
            XmlByteFamily.Utf16BigEndian => Encoding.BigEndianUnicode,
            _ => null,
        };
        if (encoding is null || prepared.Stream is null)
        {
            return null;
        }

        return new StreamReader(prepared.Stream, encoding, detectEncodingFromByteOrderMarks: false, bufferSize: 4096, leaveOpen: true);
    }

    /// <summary>
    /// A text reader that replaces forbidden characters (and numeric references to them) with U+FFFD and counts them. Valid text passes
    /// unchanged.
    /// </summary>
    private sealed class ReplacingTextReader : TextReader
    {
        private const int BufferSize = 4096;

        // The longest numeric character reference that is looked at: "&#x" or "&#", digits (leading zeros are allowed) and ";".
        private const int MaxReferenceLength = 24;

        private readonly TextReader _inner;
        private readonly char[] _buffer = new char[BufferSize + MaxReferenceLength];
        private int _start;
        private int _end;
        private bool _inputEnded;
        private char _carry;

        public ReplacingTextReader(TextReader inner)
        {
            _inner = inner;
        }

        /// <summary>Gets the number of characters and references that were replaced so far.</summary>
        public long ReplacedCount { get; private set; }

        public override int Read()
        {
            Span<char> one = stackalloc char[1];
            return Read(one) == 0 ? -1 : one[0];
        }

        public override int Read(char[] buffer, int index, int count)
        {
            ArgumentNullException.ThrowIfNull(buffer);
            return Read(buffer.AsSpan(index, count));
        }

        public override int Read(Span<char> buffer)
        {
            int written = 0;
            if (_carry != '\0' && !buffer.IsEmpty)
            {
                buffer[written++] = _carry;
                _carry = '\0';
            }

            while (written < buffer.Length && EnsureAvailable(1))
            {
                char c = _buffer[_start];
                if (c == '&')
                {
                    if (!TryReplaceReference(buffer, ref written))
                    {
                        buffer[written++] = c;
                        _start++;
                    }

                    continue;
                }

                if (IsValidCharacter(c))
                {
                    buffer[written++] = c;
                    _start++;
                    continue;
                }

                if (char.IsHighSurrogate(c))
                {
                    _ = EnsureAvailable(2);
                    if (_end - _start >= 2 && char.IsLowSurrogate(_buffer[_start + 1]))
                    {
                        buffer[written++] = c;
                        char low = _buffer[_start + 1];
                        _start += 2;
                        if (written < buffer.Length)
                        {
                            buffer[written++] = low;
                        }
                        else
                        {
                            _carry = low;
                        }

                        continue;
                    }
                }

                // A control character, U+FFFE or U+FFFF, or a surrogate without its partner.
                buffer[written++] = '�';
                _start++;
                ReplacedCount++;
            }

            return written;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }

        // The characters that the Char production of XML 1.0 allows, except surrogates, which the caller pairs.
        private static bool IsValidCharacter(char c)
        {
            return c is '\t' or '\n' or '\r' or (>= ' ' and <= '퟿') or (>= '' and <= '�');
        }

        private static bool IsValidCodePoint(long value)
        {
            return value is 0x9 or 0xA or 0xD or (>= 0x20 and <= 0xD7FF) or (>= 0xE000 and <= 0xFFFD) or (>= 0x10000 and <= 0x10FFFF);
        }

        // Makes at least the given number of characters available at the start of the buffer, unless the input ends first.
        private bool EnsureAvailable(int needed)
        {
            while (_end - _start < needed && !_inputEnded)
            {
                if (_start > 0)
                {
                    Array.Copy(_buffer, _start, _buffer, 0, _end - _start);
                    _end -= _start;
                    _start = 0;
                }

                int read = _inner.Read(_buffer, _end, _buffer.Length - _end);
                if (read <= 0)
                {
                    _inputEnded = true;
                }
                else
                {
                    _end += read;
                }
            }

            return _end - _start >= needed;
        }

        // At "&": a numeric character reference to a character that XML 1.0 forbids becomes U+FFFD. Anything else is left to the reader.
        private bool TryReplaceReference(Span<char> destination, ref int written)
        {
            _ = EnsureAvailable(MaxReferenceLength);
            ReadOnlySpan<char> text = _buffer.AsSpan(_start, _end - _start);
            if (text.Length < 4 || text[1] != '#')
            {
                return false;
            }

            int index = 2;
            int radix = 10;
            if (text[index] == 'x')
            {
                radix = 16;
                index++;
            }

            long value = 0;
            int digits = 0;
            while (index < text.Length)
            {
                int digit = DigitValue(text[index], radix);
                if (digit < 0)
                {
                    break;
                }

                if (value <= 0x10FFFF)
                {
                    value = (value * radix) + digit;
                }

                digits++;
                index++;
            }

            if (digits == 0 || index >= text.Length || text[index] != ';' || IsValidCodePoint(value))
            {
                return false;
            }

            destination[written++] = '�';
            _start += index + 1;
            ReplacedCount++;
            return true;
        }

        private static int DigitValue(char c, int radix)
        {
            int value = c switch
            {
                >= '0' and <= '9' => c - '0',
                >= 'a' and <= 'f' => c - 'a' + 10,
                >= 'A' and <= 'F' => c - 'A' + 10,
                _ => -1,
            };
            return value < radix ? value : -1;
        }
    }
}
