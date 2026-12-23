// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Text;
using System.Threading;

namespace PowerSharp.Media;

/// <summary>
/// Reads the headers of audio and video containers (spec 15 section 6.2): ISO base media, RIFF (WAVE, AVI), ASF and MPEG audio. Every read is taken from a budget of <see cref="MaxBytes"/>
/// (FR-MED-081); damaged data gives partial information and never an exception.
/// </summary>
internal static class MediaProbe
{
    /// <summary><c>MaxMediaProbeBytes</c> of spec 15 section 8.</summary>
    internal const int MaxBytes = MediaLimits.MaxMediaProbeBytes;

    /// <summary>Probes a seekable stream from position 0.</summary>
    /// <param name="content">The media.</param>
    /// <param name="cancellationToken">A token that cancels the call.</param>
    /// <returns>What was found.</returns>
    internal static MediaProbeInfo Read(Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        var source = new ProbeSource(content, cancellationToken);
        Span<byte> start = stackalloc byte[16];
        start.Clear();
        int length = (int)Math.Min(start.Length, source.Length);
        if (length < 4 || !source.TryRead(0, start[..length]))
        {
            return new MediaProbeInfo { IsPartial = true };
        }

        if (length >= 12 && (start[4..8].SequenceEqual("ftyp"u8) || start[4..8].SequenceEqual("moov"u8) || start[4..8].SequenceEqual("mdat"u8)))
        {
            return IsoBmffProbe.Read(source);
        }

        if (length >= 12 && start.StartsWith("RIFF"u8))
        {
            return RiffProbe.Read(source);
        }

        if (length >= 16 && start.SequenceEqual(AsfProbe.HeaderObject))
        {
            return AsfProbe.Read(source);
        }

        return start.StartsWith("ID3"u8) || (start[0] == 0xFF && (start[1] & 0xE0) == 0xE0) ? MpegAudioProbe.Read(source) : new MediaProbeInfo { IsPartial = true };
    }

    /// <summary>Makes a duration of a count of ticks of a clock; <see langword="null"/> for a clock of zero and for values beyond a <see cref="TimeSpan"/>.</summary>
    /// <param name="units">The count.</param>
    /// <param name="perSecond">The ticks per second.</param>
    /// <returns>The duration.</returns>
    internal static TimeSpan? Duration(double units, double perSecond)
    {
        double seconds = units / perSecond;
        return perSecond > 0 && seconds > 0 && seconds < TimeSpan.MaxValue.TotalSeconds / 2 ? TimeSpan.FromTicks((long)Math.Round(seconds * TimeSpan.TicksPerSecond)) : null;
    }

    /// <summary>Makes text of a four-character code; other bytes than printable ASCII give a number.</summary>
    /// <param name="code">Four bytes.</param>
    /// <returns>The code.</returns>
    internal static string FourCc(ReadOnlySpan<byte> code)
    {
        foreach (byte value in code[..4])
        {
            if (value is < 0x20 or > 0x7E)
            {
                return "0x" + Convert.ToHexString(code[..4]);
            }
        }

        return Encoding.ASCII.GetString(code[..4]);
    }

    /// <summary>Makes the codec identifier of a wave format tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns>The identifier.</returns>
    internal static string FormatTag(ushort tag)
    {
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"0x{tag:x4}");
    }

    /// <summary>Reads the start of a <c>WAVEFORMATEX</c> into the information: tag, channels and sampling rate.</summary>
    /// <param name="info">The information so far.</param>
    /// <param name="format">At least the first eight bytes.</param>
    /// <returns>The information with the audio values.</returns>
    internal static MediaProbeInfo WithWaveFormat(MediaProbeInfo info, ReadOnlySpan<byte> format)
    {
        ushort channels = BinaryPrimitives.ReadUInt16LittleEndian(format[2..]);
        uint rate = BinaryPrimitives.ReadUInt32LittleEndian(format[4..]);
        return info with
        {
            AudioCodec = FormatTag(BinaryPrimitives.ReadUInt16LittleEndian(format)),
            AudioChannels = channels > 0 ? channels : null,
            AudioSampleRate = rate is > 0 and <= int.MaxValue ? (int)rate : null,
        };
    }

    /// <summary>A dimension of a picture, or <see langword="null"/> for zero and for values that do not fit.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The dimension.</returns>
    internal static int? Size(uint value)
    {
        return value is > 0 and <= int.MaxValue ? (int)value : null;
    }
}

/// <summary>A seekable media stream whose reads are bounded by <see cref="MediaProbe.MaxBytes"/> in total.</summary>
internal sealed class ProbeSource
{
    private readonly Stream _content;
    private readonly CancellationToken _cancellationToken;
    private int _budget = MediaProbe.MaxBytes;

    internal ProbeSource(Stream content, CancellationToken cancellationToken)
    {
        _content = content;
        _cancellationToken = cancellationToken;
        Length = content.Length;
    }

    /// <summary>Gets the length of the media.</summary>
    public long Length { get; }

    /// <summary>Gets the number of bytes that were read.</summary>
    public int BytesRead => MediaProbe.MaxBytes - _budget;

    /// <summary>Reads exactly the bytes at a position.</summary>
    /// <param name="offset">The position.</param>
    /// <param name="buffer">What to fill.</param>
    /// <returns><see langword="false"/> when the bytes are beyond the end or the budget.</returns>
    public bool TryRead(long offset, Span<byte> buffer)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        if (offset < 0 || buffer.Length > _budget || offset > Length - buffer.Length)
        {
            return false;
        }

        _budget -= buffer.Length;
        _content.Position = offset;
        return _content.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false) == buffer.Length;
    }
}
