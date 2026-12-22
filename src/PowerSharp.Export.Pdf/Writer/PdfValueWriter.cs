// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Globalization;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>How many decimals <see cref="PdfValueWriter"/> keeps in a real number (spec 27 FR-PDF-030).</summary>
internal enum PdfRealPrecision
{
    /// <summary>Rounded to 1/10,000, the precision of content streams and dictionaries.</summary>
    Standard,

    /// <summary>Rounded to 1/1,000,000, the precision of function and ICC data.</summary>
    Fine,
}

/// <summary>
/// Serializes PDF values (ISO 32000-2 section 7.3) as bytes into an <see cref="IBufferWriter{T}"/>: booleans, null, integers, real
/// numbers, names, literal and hexadecimal strings, text strings, dates, indirect references, arrays and dictionaries (spec 27
/// FR-PDF-030 to FR-PDF-034, IR-PDF-007).
/// </summary>
/// <remarks>
/// <para>
/// The output depends on the values only: numbers use ASCII digits and a full stop whatever the current culture is,
/// and nothing is read from the environment, so the same calls give the same bytes on every platform (FR-PDF-007).
/// </para>
/// <para>
/// The writer is compact and puts a space between two tokens only when they would otherwise run together: <c>[1 2 3]</c>,
/// <c>&lt;&lt;/Type/Page/Count 3/Parent 2 0 R&gt;&gt;</c>. It checks the structure it is given: a dictionary takes a name, then a value, and
/// <see cref="EndArray"/> and <see cref="EndDictionary"/> must match the container that is open; a violation is an
/// <see cref="InvalidOperationException"/>, a bug of the caller. Values that are out of range are <see cref="ArgumentException"/>s. The
/// profile limits of FR-PDF-043 (reals within ±32,767 and so on) are applied by the layer above, which knows the profile.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class PdfValueWriter
{
    /// <summary>The deepest nesting of arrays and dictionaries that one writer accepts.</summary>
    public const int MaxDepth = 64;

    /// <summary>Reals are written for magnitudes below this value; 1e12 at the finest precision still fits 64 bits.</summary>
    public const double MaxRealMagnitude = 1e12;

    /// <summary>The most bytes that <see cref="TryFormatReal"/> writes: a sign, twelve digits, a full stop and six decimals.</summary>
    public const int MaxRealLength = 1 + 12 + 1 + 6;

    private const string HexDigits = "0123456789ABCDEF";
    private const int StringChunk = 512;

    private readonly IBufferWriter<byte> _output;
    private ulong _isDictionary;
    private ulong _awaitingValue;
    private int _depth;
    private bool _needSpace;
    private IPdfEncryptionHook? _encryption;
    private int _encryptionObject;
    private ArrayBufferWriter<byte>? _plainScratch;
    private ArrayBufferWriter<byte>? _cipherScratch;

    /// <summary>Creates a writer.</summary>
    /// <param name="output">The destination; the writer neither flushes nor disposes it.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> is <see langword="null"/>.</exception>
    public PdfValueWriter(IBufferWriter<byte> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _output = output;
    }

    /// <summary>Gets the number of arrays and dictionaries that are open.</summary>
    public int Depth => _depth;

    /// <summary>Gets a value that tells whether the strings that are written now are encrypted (FR-PDF-370).</summary>
    public bool EncryptsStrings => _encryption is not null;

    /// <summary>Gets or sets what sees the values, or <see langword="null"/> for nothing.</summary>
    internal IPdfValueObserver? Observer { get; set; }

    /// <summary>Gets or sets the most bytes that a text string may have before escaping; longer texts are cut and counted (FR-PDF-043).</summary>
    internal int MaxTextStringBytes { get; set; } = int.MaxValue;

    /// <summary>Gets the number of text strings that were cut to <see cref="MaxTextStringBytes"/>, for <c>PS2706</c>.</summary>
    internal int ClampedStringCount { get; private set; }

    /// <summary>
    /// Turns the encryption of strings on for the object that is open, or off. While it is on, every literal string, text string, date and
    /// hexadecimal string is passed to the hook with the object number and written as the hexadecimal string of the result (FR-PDF-033,
    /// FR-PDF-370); <see cref="WriteHexString(ReadOnlySpan{byte}, bool)"/> can still write one string as it is. The object layer calls this
    /// at <see cref="PdfObjectWriter.BeginObject"/> and <see cref="PdfObjectWriter.EndObject"/>.
    /// </summary>
    /// <param name="hook">The encryption hook, or <see langword="null"/> to write strings as given.</param>
    /// <param name="objectNumber">The number of the open object.</param>
    internal void SetStringEncryption(IPdfEncryptionHook? hook, int objectNumber)
    {
        _encryption = hook;
        _encryptionObject = objectNumber;
    }

    /// <summary>Writes <c>true</c> or <c>false</c>.</summary>
    /// <param name="value">The value.</param>
    public void WriteBoolean(bool value)
    {
        BeginValue(isName: false, startsRegular: true);
        WriteAscii(value ? "true"u8 : "false"u8);
        EndValue(endsRegular: true);
        Observer?.OnNumber(value ? 1 : 0);
    }

    /// <summary>Writes <c>null</c>.</summary>
    public void WriteNull()
    {
        BeginValue(isName: false, startsRegular: true);
        WriteAscii("null"u8);
        EndValue(endsRegular: true);
        Observer?.OnOther();
    }

    /// <summary>Writes an integer without a plus sign and without leading zeros.</summary>
    /// <param name="value">The value.</param>
    public void WriteInteger(long value)
    {
        BeginValue(isName: false, startsRegular: true);
        WriteInteger64(value);
        EndValue(endsRegular: true);
        Observer?.OnNumber(value);
    }

    /// <summary>Writes a real number, rounded half away from zero, without exponent, trailing zeros or trailing full stop (spec 27 FR-PDF-030).</summary>
    /// <param name="value">The value; finite and below <see cref="MaxRealMagnitude"/> in magnitude.</param>
    /// <param name="precision">The number of decimals to keep.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite or is beyond <see cref="MaxRealMagnitude"/>, or <paramref name="precision"/> is not a defined value.</exception>
    public void WriteReal(double value, PdfRealPrecision precision = PdfRealPrecision.Standard)
    {
        Span<byte> text = stackalloc byte[MaxRealLength];
        if (!TryFormatReal(value, precision, text, out int length))
        {
            throw new InvalidOperationException("The real-number buffer is too short.");
        }

        BeginValue(isName: false, startsRegular: true);
        WriteAscii(text[..length]);
        EndValue(endsRegular: true);
        Observer?.OnNumber(value);
    }

    /// <summary>Writes a name from text, encoded as UTF-8 (see <see cref="PdfName"/>).</summary>
    /// <param name="name">The name without the solidus.</param>
    /// <exception cref="ArgumentException">The name is not valid text, contains U+0000 or is longer than <see cref="PdfName.MaxLength"/> bytes.</exception>
    public void WriteName(ReadOnlySpan<char> name)
    {
        Span<byte> utf8 = stackalloc byte[PdfName.MaxLength];
        int length = PdfName.Encode(name, utf8);
        WriteName(utf8[..length]);
    }

    /// <summary>Writes a name from its bytes (see <see cref="PdfName"/>). Inside a dictionary a name is a key when a key is due and a value otherwise.</summary>
    /// <param name="name">The bytes of the name without the solidus.</param>
    /// <exception cref="ArgumentException">The name is longer than <see cref="PdfName.MaxLength"/> bytes or contains a zero byte.</exception>
    public void WriteName(ReadOnlySpan<byte> name)
    {
        // Check the name before the structure is touched so that a rejected name leaves the writer unchanged.
        _ = PdfName.EncodedLength(name);
        BeginValue(isName: true, startsRegular: false);
        PdfName.Write(_output, name);
        EndValue(endsRegular: name.Length > 0);
        Observer?.OnName(name);
    }

    /// <summary>Writes a literal string: parentheses, <c>\</c>, <c>(</c> and <c>)</c> escaped, and bytes outside <c>0x20</c> to <c>0x7E</c> as three-digit octal escapes (spec 27 FR-PDF-033).</summary>
    /// <param name="value">The bytes of the string.</param>
    public void WriteLiteralString(ReadOnlySpan<byte> value)
    {
        if (_encryption is not null)
        {
            WriteEncryptedString(value);
            return;
        }

        BeginValue(isName: false, startsRegular: false);
        WriteByte((byte)'(');
        WriteLiteralBody(value);
        WriteByte((byte)')');
        EndValue(endsRegular: false);
        Observer?.OnString(value.Length);
    }

    /// <summary>Writes a hexadecimal string with uppercase digits, the form of identifiers, encrypted strings and signature contents (spec 27 FR-PDF-033).</summary>
    /// <param name="value">The bytes of the string.</param>
    /// <param name="encrypt">
    /// <see langword="false"/> to write the bytes as given even while the strings of the object are encrypted: the contents of a signature
    /// (FR-PDF-371). The <c>/ID</c> and the encryption dictionary are written outside the encryption altogether.
    /// </param>
    public void WriteHexString(ReadOnlySpan<byte> value, bool encrypt = true)
    {
        if (encrypt && _encryption is not null)
        {
            WriteEncryptedString(value);
            return;
        }

        WriteHexBody(value);
    }

    private void WriteHexBody(ReadOnlySpan<byte> value)
    {
        int length = value.Length;
        BeginValue(isName: false, startsRegular: false);
        WriteByte((byte)'<');
        while (!value.IsEmpty)
        {
            ReadOnlySpan<byte> chunk = value[..Math.Min(value.Length, StringChunk)];
            Span<byte> destination = _output.GetSpan(chunk.Length * 2);
            for (int index = 0; index < chunk.Length; index++)
            {
                destination[2 * index] = (byte)HexDigits[chunk[index] >> 4];
                destination[(2 * index) + 1] = (byte)HexDigits[chunk[index] & 0xF];
            }

            _output.Advance(chunk.Length * 2);
            value = value[chunk.Length..];
        }

        WriteByte((byte)'>');
        EndValue(endsRegular: false);
        Observer?.OnString(length);
    }

    /// <summary>
    /// Writes a text string (ISO 32000-2 section 7.9.2.2): a literal string when every character is printable ASCII (<c>0x20</c> to
    /// <c>0x7E</c>) and otherwise UTF-16BE with the byte-order mark <c>FE FF</c>, in every PDF version (spec 27 FR-PDF-032).
    /// </summary>
    /// <param name="value">The text. An unpaired surrogate is written as U+FFFD, the replacement character, because it is not a Unicode scalar value.</param>
    public void WriteTextString(ReadOnlySpan<char> value)
    {
        int kept = CountWithin(value, MaxTextStringBytes);
        if (kept < value.Length)
        {
            value = value[..kept];
            ClampedStringCount++;
        }

        int length = IsPrintableAscii(value) ? value.Length : 2 + (2 * value.Length);
        if (_encryption is not null)
        {
            ArrayBufferWriter<byte> plain = _plainScratch ??= new ArrayBufferWriter<byte>(256);
            plain.Clear();
            EncodeTextString(value, plain);
            WriteEncryptedString(plain.WrittenSpan);
            plain.Clear();
            return;
        }

        BeginValue(isName: false, startsRegular: false);
        WriteByte((byte)'(');
        if (IsPrintableAscii(value))
        {
            Span<byte> buffer = stackalloc byte[StringChunk];
            while (!value.IsEmpty)
            {
                int count = Math.Min(value.Length, buffer.Length);
                for (int index = 0; index < count; index++)
                {
                    buffer[index] = (byte)value[index];
                }

                WriteLiteralBody(buffer[..count]);
                value = value[count..];
            }
        }
        else
        {
            WriteUtf16BigEndianBody(value);
        }

        WriteByte((byte)')');
        EndValue(endsRegular: false);
        Observer?.OnString(length);
    }

    /// <summary>Writes a date as a literal string, <c>(D:20260102030405Z)</c> (spec 27 FR-PDF-034).</summary>
    /// <param name="value">The date and its offset from UTC.</param>
    /// <param name="form">The spelling of the offset: PDF 1.x or PDF 2.0.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="form"/> is not a defined value.</exception>
    public void WriteDate(DateTimeOffset value, PdfDateForm form)
    {
        Span<byte> text = stackalloc byte[PdfDate.MaxLength];
        if (!PdfDate.TryFormat(value, form, text, out int length))
        {
            throw new InvalidOperationException("The date buffer is too short.");
        }

        if (_encryption is not null)
        {
            WriteEncryptedString(text[..length]);
            return;
        }

        BeginValue(isName: false, startsRegular: false);
        WriteByte((byte)'(');
        WriteAscii(text[..length]);
        WriteByte((byte)')');
        EndValue(endsRegular: false);
        Observer?.OnString(length);
    }

    /// <summary>Writes an indirect reference, <c>n 0 R</c>; the generation is always 0 (spec 27 FR-PDF-022).</summary>
    /// <param name="objectNumber">The object number, 1 or more.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is below 1.</exception>
    public void WriteReference(int objectNumber)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(objectNumber, 1);
        BeginValue(isName: false, startsRegular: true);
        WriteInteger64(objectNumber);
        WriteAscii(" 0 R"u8);
        EndValue(endsRegular: true);
        Observer?.OnOther();
    }

    /// <summary>Opens an array, <c>[</c>.</summary>
    /// <exception cref="InvalidOperationException">A dictionary key is due, or the nesting is deeper than <see cref="MaxDepth"/>.</exception>
    public void BeginArray()
    {
        Begin(isDictionary: false);
    }

    /// <summary>Closes the array that is open, <c>]</c>.</summary>
    /// <exception cref="InvalidOperationException">The open container is not an array.</exception>
    public void EndArray()
    {
        End(isDictionary: false);
    }

    /// <summary>Opens a dictionary, <c>&lt;&lt;</c>.</summary>
    /// <exception cref="InvalidOperationException">A dictionary key is due, or the nesting is deeper than <see cref="MaxDepth"/>.</exception>
    public void BeginDictionary()
    {
        Begin(isDictionary: true);
    }

    /// <summary>Closes the dictionary that is open, <c>&gt;&gt;</c>.</summary>
    /// <exception cref="InvalidOperationException">The open container is not a dictionary, or a key has no value.</exception>
    public void EndDictionary()
    {
        End(isDictionary: true);
    }

    /// <summary>Writes a line feed outside any array or dictionary, for the framing of objects and file sections; the next value needs no separating space.</summary>
    /// <exception cref="InvalidOperationException">An array or dictionary is open.</exception>
    public void WriteLineFeed()
    {
        if (_depth != 0)
        {
            throw new InvalidOperationException("A line feed is written between values, not inside an array or a dictionary.");
        }

        WriteByte((byte)'\n');
        _needSpace = false;
    }

    /// <summary>Formats a real number without writing it anywhere, for content-stream writers that build operator text themselves.</summary>
    /// <param name="value">The value; finite and below <see cref="MaxRealMagnitude"/> in magnitude.</param>
    /// <param name="precision">The number of decimals to keep.</param>
    /// <param name="destination">Receives ASCII bytes; <see cref="MaxRealLength"/> bytes always suffice.</param>
    /// <param name="written">The number of bytes written, 0 when <paramref name="destination"/> is too short.</param>
    /// <returns><see langword="true"/> when the number fits; otherwise <see langword="false"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is not finite or is beyond <see cref="MaxRealMagnitude"/>, or <paramref name="precision"/> is not a defined value.</exception>
    internal static bool TryFormatReal(double value, PdfRealPrecision precision, Span<byte> destination, out int written)
    {
        int decimals;
        long scale;
        switch (precision)
        {
            case PdfRealPrecision.Standard:
                decimals = 4;
                scale = 10_000;
                break;
            case PdfRealPrecision.Fine:
                decimals = 6;
                scale = 1_000_000;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(precision), precision, "The real-number precision is not defined.");
        }

        if (!double.IsFinite(value) || Math.Abs(value) >= MaxRealMagnitude)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "A PDF real number must be finite and below 1e12 in magnitude.");
        }

        written = 0;
        if (destination.Length < MaxRealLength)
        {
            return false;
        }

        double magnitude = Math.Abs(value);
        ulong units = RoundToUnits(magnitude, decimals, scale);
        int position = 0;
        if (value < 0 && units != 0)
        {
            // A negative value that rounds to zero is "0", never "-0" (FR-PDF-030).
            destination[position++] = (byte)'-';
        }

        ulong whole = units / (ulong)scale;
        ulong fraction = units % (ulong)scale;
        _ = whole.TryFormat(destination[position..], out int digits, default, CultureInfo.InvariantCulture);
        position += digits;
        if (fraction != 0)
        {
            destination[position++] = (byte)'.';
            int fractionStart = position;
            for (int index = decimals - 1; index >= 0; index--)
            {
                destination[fractionStart + index] = (byte)('0' + (int)(fraction % 10));
                fraction /= 10;
            }

            position = fractionStart + decimals;
            while (destination[position - 1] == (byte)'0')
            {
                position--;
            }
        }

        written = position;
        return true;
    }

    // Rounds a non-negative magnitude to a whole number of 10^-decimals, with halves going up. The product magnitude * scale of a double
    // is exact enough to decide everything except values that sit within a hair of a half; those are decided on the decimal value of the
    // number (15 significant digits), so that 0.00005 and 1.00005 round up as the digits suggest even though the nearest double is a
    // little below the tie.
    private static ulong RoundToUnits(double magnitude, int decimals, long scale)
    {
        double scaled = magnitude * scale;
        if (scaled < 1e10)
        {
            double floor = Math.Floor(scaled);
            double fraction = scaled - floor;
            if (Math.Abs(fraction - 0.5) > 1e-4)
            {
                return (ulong)floor + (fraction > 0.5 ? 1UL : 0UL);
            }
        }

        decimal rounded = Math.Round((decimal)magnitude, decimals, MidpointRounding.AwayFromZero);
        return (ulong)(rounded * scale);
    }

    // FR-PDF-033 and FR-PDF-370: an encrypted string is the hexadecimal string of the ciphertext of the string's bytes.
    private void WriteEncryptedString(ReadOnlySpan<byte> plain)
    {
        ArrayBufferWriter<byte> cipher = _cipherScratch ??= new ArrayBufferWriter<byte>(256);
        cipher.Clear();
        _encryption!.EncryptString(_encryptionObject, plain, cipher);
        WriteHexBody(cipher.WrittenSpan);
        cipher.Clear();
    }

    // The bytes that WriteTextString would write between the parentheses before escaping: printable ASCII as it is, otherwise UTF-16BE
    // with the byte-order mark and U+FFFD for an unpaired surrogate.
    private static void EncodeTextString(ReadOnlySpan<char> value, ArrayBufferWriter<byte> destination)
    {
        if (IsPrintableAscii(value))
        {
            Span<byte> ascii = destination.GetSpan(value.Length);
            for (int index = 0; index < value.Length; index++)
            {
                ascii[index] = (byte)value[index];
            }

            destination.Advance(value.Length);
            return;
        }

        Span<byte> utf16 = destination.GetSpan(2 + (value.Length * 2));
        int count = 0;
        utf16[count++] = 0xFE;
        utf16[count++] = 0xFF;
        for (int index = 0; index < value.Length; index++)
        {
            char c = value[index];
            if (char.IsHighSurrogate(c) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                char low = value[++index];
                utf16[count++] = (byte)(c >> 8);
                utf16[count++] = (byte)c;
                utf16[count++] = (byte)(low >> 8);
                utf16[count++] = (byte)low;
                continue;
            }

            if (char.IsSurrogate(c))
            {
                c = '�';
            }

            utf16[count++] = (byte)(c >> 8);
            utf16[count++] = (byte)c;
        }

        destination.Advance(count);
    }

    /// <summary>Gets the number of characters of a text that fit a text string of a number of bytes, without half of a surrogate pair.</summary>
    /// <param name="value">The text.</param>
    /// <param name="maxBytes">The most bytes.</param>
    /// <returns>The number of characters.</returns>
    internal static int CountWithin(ReadOnlySpan<char> value, int maxBytes)
    {
        if (value.Length <= (maxBytes - 2) / 2 || (value.Length <= maxBytes && IsPrintableAscii(value)))
        {
            return value.Length;
        }

        int count = IsPrintableAscii(value) ? maxBytes : (maxBytes - 2) / 2;
        return char.IsHighSurrogate(value[count - 1]) ? count - 1 : count;
    }

    private static bool IsPrintableAscii(ReadOnlySpan<char> value)
    {
        foreach (char c in value)
        {
            if (c is < ' ' or > '~')
            {
                return false;
            }
        }

        return true;
    }

    // Structure tracking.
    private void BeginValue(bool isName, bool startsRegular)
    {
        if (_depth > 0)
        {
            ulong bit = 1UL << (_depth - 1);
            if ((_isDictionary & bit) != 0 && (_awaitingValue & bit) == 0 && !isName)
            {
                throw new InvalidOperationException("A dictionary key must be a name.");
            }
        }

        // Names start with a solidus and strings and containers with a delimiter, so they never run into the token before them. Numbers,
        // booleans, null and references start with a regular character and need a space after a token that ends with one.
        if (_needSpace && startsRegular)
        {
            WriteByte((byte)' ');
        }
    }

    private void EndValue(bool endsRegular)
    {
        _needSpace = endsRegular;
        if (_depth > 0)
        {
            ulong bit = 1UL << (_depth - 1);
            if ((_isDictionary & bit) != 0)
            {
                _awaitingValue ^= bit;
            }
        }
    }

    private void Begin(bool isDictionary)
    {
        if (_depth == MaxDepth)
        {
            throw new InvalidOperationException("Arrays and dictionaries are nested too deeply.");
        }

        BeginValue(isName: false, startsRegular: false);
        Observer?.OnBegin(isDictionary);
        if (isDictionary)
        {
            WriteAscii("<<"u8);
        }
        else
        {
            WriteByte((byte)'[');
        }

        ulong bit = 1UL << _depth;
        _depth++;
        _isDictionary = isDictionary ? _isDictionary | bit : _isDictionary & ~bit;
        _awaitingValue &= ~bit;
        _needSpace = false;
    }

    private void End(bool isDictionary)
    {
        if (_depth == 0)
        {
            throw new InvalidOperationException("No array or dictionary is open.");
        }

        ulong bit = 1UL << (_depth - 1);
        if (((_isDictionary & bit) != 0) != isDictionary)
        {
            throw new InvalidOperationException(isDictionary ? "The open container is an array, not a dictionary." : "The open container is a dictionary, not an array.");
        }

        if (isDictionary && (_awaitingValue & bit) != 0)
        {
            throw new InvalidOperationException("A dictionary key has no value.");
        }

        if (isDictionary)
        {
            WriteAscii(">>"u8);
        }
        else
        {
            WriteByte((byte)']');
        }

        _depth--;
        _isDictionary &= ~bit;
        _awaitingValue &= ~bit;
        EndValue(endsRegular: false);
        Observer?.OnEnd();
    }

    // Low-level output.
    private void WriteByte(byte value)
    {
        Span<byte> destination = _output.GetSpan(1);
        destination[0] = value;
        _output.Advance(1);
    }

    private void WriteAscii(ReadOnlySpan<byte> value)
    {
        Span<byte> destination = _output.GetSpan(value.Length);
        value.CopyTo(destination);
        _output.Advance(value.Length);
    }

    private void WriteInteger64(long value)
    {
        Span<byte> destination = _output.GetSpan(20);
        _ = value.TryFormat(destination, out int written, default, CultureInfo.InvariantCulture);
        _output.Advance(written);
    }

    private void WriteLiteralBody(ReadOnlySpan<byte> value)
    {
        while (!value.IsEmpty)
        {
            ReadOnlySpan<byte> chunk = value[..Math.Min(value.Length, StringChunk)];
            Span<byte> destination = _output.GetSpan(chunk.Length * 4);
            int position = 0;
            foreach (byte b in chunk)
            {
                if (b is (byte)'\\' or (byte)'(' or (byte)')')
                {
                    destination[position++] = (byte)'\\';
                    destination[position++] = b;
                }
                else if (b is < 0x20 or > 0x7E)
                {
                    destination[position++] = (byte)'\\';
                    destination[position++] = (byte)('0' + (b >> 6));
                    destination[position++] = (byte)('0' + ((b >> 3) & 7));
                    destination[position++] = (byte)('0' + (b & 7));
                }
                else
                {
                    destination[position++] = b;
                }
            }

            _output.Advance(position);
            value = value[chunk.Length..];
        }
    }

    private void WriteUtf16BigEndianBody(ReadOnlySpan<char> value)
    {
        Span<byte> buffer = stackalloc byte[StringChunk];
        int count = 0;
        buffer[count++] = 0xFE;
        buffer[count++] = 0xFF;
        for (int index = 0; index < value.Length; index++)
        {
            char c = value[index];
            if (char.IsHighSurrogate(c) && index + 1 < value.Length && char.IsLowSurrogate(value[index + 1]))
            {
                // Keep a surrogate pair together in one chunk.
                if (count + 4 > buffer.Length)
                {
                    WriteLiteralBody(buffer[..count]);
                    count = 0;
                }

                buffer[count++] = (byte)(c >> 8);
                buffer[count++] = (byte)c;
                char low = value[++index];
                buffer[count++] = (byte)(low >> 8);
                buffer[count++] = (byte)low;
                continue;
            }

            if (char.IsSurrogate(c))
            {
                c = '�';
            }

            if (count + 2 > buffer.Length)
            {
                WriteLiteralBody(buffer[..count]);
                count = 0;
            }

            buffer[count++] = (byte)(c >> 8);
            buffer[count++] = (byte)c;
        }

        WriteLiteralBody(buffer[..count]);
    }
}
