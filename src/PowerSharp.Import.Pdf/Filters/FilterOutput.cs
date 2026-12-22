// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// The bounded buffer that a filter writes to (spec 31 FR-IMP-073). It checks the limits of section 8.2 before it grows: the decoded size of a stream
/// and the decompression ratio cut the data with PS3119, and the decoded size of the whole import throws.
/// </summary>
/// <remarks>
/// The ratio is measured against the encoded data of the stream, not against the input of the filter, so a chain of filters cannot multiply it. A filter
/// stops when a write returns <see langword="false"/>.
/// </remarks>
internal sealed class FilterOutput
{
    private const int InitialCapacity = 4096;

    // The bytes that may be written before they are charged against MaxTotalDecodedBytes.
    private const int ChargeStep = 64 * 1024;

    private readonly LimitGuard _guard;
    private readonly PdfImportLimits _limits;
    private readonly long _encodedLength;
    private readonly int _maxLength;
    private readonly bool _boundByRatio;
    private byte[] _buffer = [];
    private int _length;
    private int _charged;

    /// <summary>Initializes an empty buffer for one filter.</summary>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="encodedLength">The length of the encoded data of the stream, which the ratio is measured against.</param>
    /// <param name="checkRatio"><see langword="false"/> for an image filter, whose output is bounded by the pixel limit instead.</param>
    public FilterOutput(LimitGuard guard, PdfImportLimits limits, long encodedLength, bool checkRatio = true)
    {
        _guard = guard;
        _limits = limits;
        _encodedLength = Math.Max(1, encodedLength);
        long byRatio = Math.Max(PdfImportLimits.DecompressionRatioThresholdBytes, _encodedLength * limits.MaxDecompressionRatio);
        long bySize = Math.Min(limits.MaxStreamDecodedBytes, Array.MaxLength);
        _boundByRatio = checkRatio && byRatio < bySize;
        _maxLength = (int)(_boundByRatio ? byRatio : bySize);
    }

    /// <summary>Gets the number of bytes written.</summary>
    public int Length => _length;

    /// <summary>Gets a value that tells whether a limit cut the data (PS3119).</summary>
    public bool IsCut { get; private set; }

    /// <summary>Gets a value that tells whether the filter met corrupt or truncated data (PS3106).</summary>
    public bool IsDamaged { get; private set; }

    /// <summary>Gets the bytes written so far, for a filter that works on its own output.</summary>
    public Span<byte> Written => _buffer.AsSpan(0, _length);

    /// <summary>Appends bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns><see langword="false"/> when a limit cut them; the bytes up to the limit are kept.</returns>
    public bool Write(ReadOnlySpan<byte> bytes)
    {
        int count = Reserve(bytes.Length);
        bytes[..count].CopyTo(_buffer.AsSpan(_length));
        return Advance(count) && count == bytes.Length;
    }

    /// <summary>Appends one byte.</summary>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="false"/> when a limit cut it.</returns>
    public bool WriteByte(byte value)
    {
        if (_length == _buffer.Length && Reserve(1) == 0)
        {
            return false;
        }

        _buffer[_length] = value;
        return Advance(1);
    }

    /// <summary>Appends one byte several times.</summary>
    /// <param name="value">The byte.</param>
    /// <param name="count">How often.</param>
    /// <returns><see langword="false"/> when a limit cut the run.</returns>
    public bool Fill(byte value, int count)
    {
        int room = Reserve(count);
        _buffer.AsSpan(_length, room).Fill(value);
        return Advance(room) && room == count;
    }

    /// <summary>Shortens the output, after a predictor removed bytes from it in place.</summary>
    /// <param name="length">The new length; at most <see cref="Length"/>.</param>
    public void Truncate(int length)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)length, (uint)_length, nameof(length));
        ChargeRest();
        _length = length;
        _charged = length;
    }

    /// <summary>Records corrupt or truncated data; the first call reports PS3106.</summary>
    public void MarkDamaged()
    {
        if (!IsDamaged)
        {
            IsDamaged = true;
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfDecodeError);
        }
    }

    /// <summary>Charges what is left to charge and gets the data.</summary>
    /// <returns>The bytes written; they are not copied, so nothing may be written afterwards.</returns>
    public ReadOnlyMemory<byte> Complete()
    {
        ChargeRest();
        return _buffer.AsMemory(0, _length);
    }

    private bool Advance(int count)
    {
        _length += count;
        if (_length - _charged >= ChargeStep)
        {
            ChargeRest();
        }

        return !IsCut;
    }

    private void ChargeRest()
    {
        if (_length > _charged)
        {
            _ = _guard.Charge(_limits[PdfLimitKind.MaxTotalDecodedBytes], _length - _charged);
            _charged = _length;
        }
    }

    // Makes room for up to the number of bytes and returns how many fit below the limits; reports the limit when not all do.
    private int Reserve(int count)
    {
        int room = _maxLength - _length;
        if (count > room)
        {
            count = room;
            if (!IsCut)
            {
                IsCut = true;
                long observed = (long)_maxLength + 1;
                _ = _boundByRatio
                    ? _guard.Check(_limits[PdfLimitKind.MaxDecompressionRatio], ((observed - 1) / _encodedLength) + 1)
                    : _guard.Check(_limits[PdfLimitKind.MaxStreamDecodedBytes], Math.Max(observed, Math.Min(_limits.MaxStreamDecodedBytes, long.MaxValue - 1) + 1));
            }
        }

        int needed = _length + count;
        if (needed > _buffer.Length)
        {
            long doubled = Math.Max(InitialCapacity, _buffer.Length * 2L);
            Array.Resize(ref _buffer, (int)Math.Min(_maxLength, Math.Max(needed, doubled)));
        }

        return count;
    }
}
