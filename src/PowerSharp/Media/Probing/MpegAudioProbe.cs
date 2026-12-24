// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Media;

/// <summary>
/// MPEG audio (spec 15 section 6.2). ISO/IEC 11172-3 and 13818-3 are not at hand, so only what two public documents give is read, and everything else stays unknown:
/// <list type="bullet">
/// <item>ETSI EN 300 401 V1.4.1, clause 7.2.1.3 "Audio frame header": the four header bytes and their field order; table 18 (layer), tables 19 and 20 (Layer II bit rates at 48 and 24 kHz),
/// table 22 (those two sampling frequencies) and table 23 (mode, which gives the number of channels). Clause 3.1 "audio frame": a Layer II frame holds 1152 samples.</item>
/// <item>WHATWG MIME Sniffing Standard, section 6.2.3 "Signature for MP3 without ID3": the layer value of Layer III, the version bits, the tables mp3-rates, mp2.5-rates and sample-rate,
/// the halved and quartered rates of versions 2 and 2.5, and the size of a frame (bit rate times 144 or 72 over the sampling rate, plus the padding byte).</item>
/// <item>ID3 tags: id3.org, ID3v2.4.0 "Structure", sections 3.1 (header), 3.4 (footer) and 6.2 (synchsafe integers), and id3.org "ID3v1" (the last 128 bytes, starting with TAG).</item>
/// </list>
/// Section 6.2.3 divides the versions by one bit into version 1 and versions 2 and 2.5, with a rate table and a scale for each, but its conditions give each pair to the other half. The
/// names of the tables are followed: mp3-rates and 144 for version 1, mp2.5-rates and 72 for versions 2 and 2.5. A walk over the frames of encoded files of every bit rate only stays in
/// step that way. A frame of 72 bytes per bit rate and sampling rate has 576 samples. No permitted source gives the Xing and VBRI headers, so they are not read: the duration
/// comes from walking the frames, which also covers a variable bit rate.
/// </summary>
internal static class MpegAudioProbe
{
    private const int SamplesPerFrame = 1152;
    private const int SamplesPerHalfFrame = 576;

    // WHATWG MIME Sniffing section 6.2.3, "mp3-rates", in kbit/s: Layer III, version 1.
    private static readonly int[] s_layer3Version1 = [0, 32, 40, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320];

    // WHATWG MIME Sniffing section 6.2.3, "mp2.5-rates", in kbit/s: Layer III, versions 2 and 2.5.
    private static readonly int[] s_layer3Lower = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    // ETSI EN 300 401 table 19, in kbit/s: Layer II at 48 kHz.
    private static readonly int[] s_layer2At48 = [0, 32, 48, 56, 64, 80, 96, 112, 128, 160, 192, 224, 256, 320, 384];

    // ETSI EN 300 401 table 20, in kbit/s: Layer II at 24 kHz.
    private static readonly int[] s_layer2At24 = [0, 8, 16, 24, 32, 40, 48, 56, 64, 80, 96, 112, 128, 144, 160];

    // WHATWG MIME Sniffing section 6.2.3, "sample-rate": Layer III, version 1, in hertz.
    private static readonly int[] s_layer3SampleRates = [44100, 48000, 32000];

    internal static MediaProbeInfo Read(ProbeSource source)
    {
        Span<byte> bytes = stackalloc byte[10];
        long start = 0;
        while (source.TryRead(start, bytes) && bytes.StartsWith("ID3"u8) && ((bytes[6] | bytes[7] | bytes[8] | bytes[9]) & 0x80) == 0)
        {
            // Section 3.1: the size leaves out the header and the footer; flag 0x10 says that there is a footer.
            start += 10 + ((long)bytes[6] << 21 | (long)bytes[7] << 14 | (long)bytes[8] << 7 | bytes[9]) + ((bytes[5] & 0x10) != 0 ? 10 : 0);
        }

        long end = source.Length;
        if (end - start >= 128 && source.TryRead(end - 128, bytes[..3]) && bytes.StartsWith("TAG"u8))
        {
            end -= 128;
        }

        Span<byte> header = bytes[..4];
        if (start > end - 4 || !source.TryRead(start, header) || !TryParse(header, out Frame first))
        {
            return new MediaProbeInfo { IsPartial = true };
        }

        var info = new MediaProbeInfo
        {
            AudioCodec = first.Layer == 1 ? "mp1" : first.Layer == 2 ? "mp2" : "mp3",
            AudioChannels = first.Channels,
            AudioSampleRate = first.SampleRate,
        };
        if (first.Size == 0)
        {
            return info with { IsPartial = true };
        }

        long position = start;
        long frames = 0;
        bool oneRate = true;
        bool toTheEnd = false;
        while (true)
        {
            if (position > end - 4)
            {
                toTheEnd = true;
                break;
            }

            if (!source.TryRead(position, header) || !TryParse(header, out Frame frame)
                || frame.Version != first.Version || frame.Layer != first.Layer || frame.SampleRate != first.SampleRate || frame.Size == 0)
            {
                break;
            }

            if (position > end - frame.Size)
            {
                toTheEnd = true;
                break;
            }

            oneRate &= frame.BitRate == first.BitRate;
            position += frame.Size;
            frames++;
        }

        // Every frame was seen: their number gives the time, whatever their bit rates are.
        if (toTheEnd)
        {
            TimeSpan? counted = MediaProbe.Duration((double)frames * first.Samples, first.SampleRate!.Value);
            return info with { Duration = counted, IsPartial = counted is null || position != end };
        }

        // The walk stopped (other data, or the read budget ran out): size and bit rate serve only while the frames seen had one rate.
        return info with
        {
            Duration = frames >= 2 && oneRate ? MediaProbe.Duration((end - start) * 8d, first.BitRate) : null,
            IsPartial = true,
        };
    }

    // ETSI EN 300 401 clause 7.2.1.3: syncword, ID, layer, protection, bit rate index, sampling frequency, padding, private, mode.
    private static bool TryParse(ReadOnlySpan<byte> header, out Frame frame)
    {
        frame = default;

        // WHATWG section 6.2.3 "match an mp3 header": eleven set bits, which leaves two version bits.
        if (header[0] != 0xFF || (header[1] & 0xE0) != 0xE0)
        {
            return false;
        }

        int version = (header[1] & 0x18) >> 3;
        int layerBits = (header[1] & 0x06) >> 1;
        int rateIndex = header[2] >> 4;
        int frequencyIndex = (header[2] & 0x0C) >> 2;
        if (version == 1 || layerBits == 0 || rateIndex == 15 || frequencyIndex == 3)
        {
            return false;
        }

        int layer = 4 - layerBits;
        int? sampleRate = null;
        int bitRate = 0;
        if (layer == 3)
        {
            sampleRate = s_layer3SampleRates[frequencyIndex] / (version == 3 ? 1 : version == 2 ? 2 : 4);
            bitRate = (version == 3 ? s_layer3Version1 : s_layer3Lower)[rateIndex] * 1000;
        }
        else if (layer == 2 && version != 0 && frequencyIndex == 1)
        {
            // Table 22 gives this value alone: 48 kHz with ID 1, 24 kHz with ID 0.
            sampleRate = version == 3 ? 48000 : 24000;
            bitRate = (version == 3 ? s_layer2At48 : s_layer2At24)[rateIndex] * 1000;
        }

        int samples = layer == 3 && version != 3 ? SamplesPerHalfFrame : SamplesPerFrame;
        int size = bitRate == 0 ? 0 : (bitRate * (samples / 8) / sampleRate!.Value) + ((header[2] >> 1) & 1);
        frame = new Frame(version, layer, sampleRate, bitRate, size, samples, header[3] >> 6 == 3 ? 1 : 2);
        return true;
    }

    private readonly record struct Frame(int Version, int Layer, int? SampleRate, int BitRate, int Size, int Samples, int Channels);
}
