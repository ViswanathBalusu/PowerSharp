// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Media;

namespace PowerSharp.Tests.Media.Probing;

[TestClass]
public sealed class MpegAudioProbeTests
{
    // FF FB 90 00: version 1, Layer III, 128 kbit/s, 44100 Hz, stereo; 144 * 128000 / 44100 = 417 bytes.
    [TestMethod]
    public void Layer_three_duration_is_the_number_of_frames()
    {
        MediaProbeInfo info = Probe(Frames(10, 0x90, 417));

        Assert.AreEqual("mp3", info.AudioCodec);
        Assert.AreEqual(44100, info.AudioSampleRate);
        Assert.AreEqual(2, info.AudioChannels);
        Assert.AreEqual(10 * 1152 / 44100.0, info.Duration!.Value.TotalSeconds, 1e-6);
        Assert.IsFalse(info.IsPartial);
    }

    // 0xE0 in the third byte is 320 kbit/s: 1044 bytes. The frames of both rates last as long.
    [TestMethod]
    public void A_variable_bit_rate_is_counted_frame_by_frame()
    {
        byte[] content = [.. Frames(3, 0x90, 417), .. Frames(3, 0xE0, 1044)];

        Assert.AreEqual(6 * 1152 / 44100.0, Probe(content).Duration!.Value.TotalSeconds, 1e-6);
    }

    [TestMethod]
    public void Id3_tags_at_both_ends_are_left_out()
    {
        byte[] head = new byte[10 + 200 + 10];
        "ID3"u8.CopyTo(head);
        head[3] = 4;
        head[5] = 0x10; // footer present
        head[8] = 1;
        head[9] = 72; // synchsafe 200
        byte[] tail = new byte[128];
        "TAG"u8.CopyTo(tail);

        MediaProbeInfo info = Probe([.. head, .. Frames(5, 0x90, 417), .. tail]);

        Assert.AreEqual(5 * 1152 / 44100.0, info.Duration!.Value.TotalSeconds, 1e-6);
        Assert.IsFalse(info.IsPartial);
    }

    // Trailing data stops the walk: 4 * 417 + 300 bytes at 128000 bit/s.
    [TestMethod]
    public void Other_data_after_frames_of_one_rate_gives_size_over_bit_rate()
    {
        MediaProbeInfo info = Probe([.. Frames(4, 0x90, 417), .. new byte[300]]);

        Assert.AreEqual(((4 * 417) + 300) * 8 / 128000.0, info.Duration!.Value.TotalSeconds, 1e-6);
        Assert.IsTrue(info.IsPartial);
    }

    [TestMethod]
    public void Other_data_after_frames_of_two_rates_gives_no_duration()
    {
        MediaProbeInfo info = Probe([.. Frames(2, 0x90, 417), .. Frames(2, 0xE0, 1044), .. new byte[300]]);

        Assert.IsNull(info.Duration);
        Assert.IsTrue(info.IsPartial);
    }

    // ETSI EN 300 401 tables 19 and 20: index 8 is 128 kbit/s at 48 kHz and 64 kbit/s at 24 kHz; a frame lasts 24 or 48 ms and both sizes are 384 bytes.
    [TestMethod]
    [DataRow((byte)0xFD, 48000, 0.24)]
    [DataRow((byte)0xF5, 24000, 0.48)]
    public void Layer_two_at_the_broadcast_rates(byte second, int rate, double seconds)
    {
        MediaProbeInfo info = Probe(Frames(10, 0x84, 384, second, 0xC0));

        Assert.AreEqual("mp2", info.AudioCodec);
        Assert.AreEqual(rate, info.AudioSampleRate);
        Assert.AreEqual(1, info.AudioChannels);
        Assert.AreEqual(seconds, info.Duration!.Value.TotalSeconds, 1e-6);
    }

    // Version 2 (FF F3) and 2.5 (FF E3) Layer III: the sampling rates are 44100 / 2 and / 4, index 8 is 64 kbit/s, a frame has 576 samples and 72 * 64000 / rate bytes.
    [TestMethod]
    [DataRow((byte)0xF3, (byte)0x80, 22050, 208)]
    [DataRow((byte)0xE3, (byte)0x80, 11025, 417)]
    [DataRow((byte)0xF3, (byte)0xE4, 24000, 480)]
    [DataRow((byte)0xF3, (byte)0x1A, 16000, 37)]
    [DataRow((byte)0xE3, (byte)0x48, 8000, 288)]
    public void Lower_versions_have_half_as_many_samples(byte second, byte third, int rate, int size)
    {
        MediaProbeInfo info = Probe(Frames(6, third, size, second));

        Assert.AreEqual("mp3", info.AudioCodec);
        Assert.AreEqual(rate, info.AudioSampleRate);
        Assert.AreEqual(6 * 576.0 / rate, info.Duration!.Value.TotalSeconds, 1e-6);
        Assert.IsFalse(info.IsPartial);
    }

    // Index 1 is 8 kbit/s and index 14 is 160 kbit/s in the versions 2 and 2.5.
    [TestMethod]
    public void A_variable_bit_rate_of_a_lower_version_is_counted_frame_by_frame()
    {
        byte[] content = [.. Frames(3, 0x14, 24, 0xF3), .. Frames(2, 0xE4, 480, 0xF3)];

        Assert.AreEqual(5 * 576 / 24000.0, Probe(content).Duration!.Value.TotalSeconds, 1e-6);
    }

    [TestMethod]
    [DataRow((byte)0xFF, "mp1", null)]
    [DataRow((byte)0xFD, "mp2", null)]
    public void Unlisted_layers_and_rates_keep_only_what_is_known(byte second, string codec, int? rate)
    {
        MediaProbeInfo info = Probe(Frames(2, 0x90, 417, second));

        Assert.AreEqual(codec, info.AudioCodec);
        Assert.AreEqual(rate, info.AudioSampleRate);
        Assert.IsNull(info.Duration);
    }

    [TestMethod]
    public void Damaged_input_is_partial_and_does_not_throw()
    {
        foreach (byte[] content in new[] { new byte[] { 0xFF, 0xFB, 0xF0, 0, 0 }, "ID3\u0004\0\0\u007F\u007F\u007F\u007F"u8.ToArray(), [0xFF, 0xFB, 0x90, 0] })
        {
            MediaProbeInfo info = Probe(content);

            Assert.IsNull(info.Duration);
            Assert.IsTrue(info.IsPartial);
        }
    }

    private static byte[] Frames(int count, byte third, int size, byte second = 0xFB, byte fourth = 0)
    {
        byte[] content = new byte[count * size];
        for (int at = 0; at < content.Length; at += size)
        {
            content[at] = 0xFF;
            content[at + 1] = second;
            content[at + 2] = third;
            content[at + 3] = fourth;
        }

        return content;
    }

    private static MediaProbeInfo Probe(byte[] content)
    {
        return MediaProbe.Read(new MemoryStream(content));
    }
}
