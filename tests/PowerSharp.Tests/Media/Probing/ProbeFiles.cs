// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Tests.Media.Probing;

/// <summary>Small container files made field by field from the layouts of ISO/IEC 14496-12, RIFF, ASF and the MPEG frame header.</summary>
internal static class ProbeFiles
{
    public static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static part => part)];
    }

    public static byte[] Ascii(string text)
    {
        return Encoding.ASCII.GetBytes(text);
    }

    public static byte[] U16(int value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        return bytes;
    }

    public static byte[] U32(long value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, (uint)value);
        return bytes;
    }

    public static byte[] U64(long value)
    {
        byte[] bytes = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(bytes, value);
        return bytes;
    }

    public static byte[] B16(int value)
    {
        byte[] bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
        return bytes;
    }

    public static byte[] B32(long value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)value);
        return bytes;
    }

    public static byte[] Box(string type, params byte[][] content)
    {
        byte[] data = Join(content);
        return Join(B32(data.Length + 8), Ascii(type), data);
    }

    // A movie of 5 s at 1000 units per second with a 640 by 360 video at 25 frames per second and stereo sound at 44100 Hz.
    public static byte[] Movie()
    {
        byte[] mvhd = Box("mvhd", B32(0), B32(0), B32(0), B32(1000), B32(5000), new byte[80]);
        byte[] video = Track(
            "vide",
            640,
            360,
            12800,
            Box("stsd", B32(0), B32(1), Box("avc1", new byte[6], B16(1), new byte[16], B16(640), B16(360), new byte[50])),
            Box("stts", B32(0), B32(1), B32(125), B32(512)));
        byte[] audio = Track("soun", 0, 0, 44100, Box("stsd", B32(0), B32(1), Box("mp4a", new byte[6], B16(1), new byte[8], B16(2), B16(16), new byte[4], B32(44100L << 16))));
        return Box("moov", mvhd, video, audio);
    }

    public static byte[] Track(string handler, int width, int height, int scale, params byte[][] tables)
    {
        byte[] tkhd = Box("tkhd", new byte[76], B32((long)width << 16), B32((long)height << 16));
        byte[] mdhd = Box("mdhd", B32(0), B32(0), B32(0), B32(scale), B32(scale), B32(0));
        byte[] hdlr = Box("hdlr", B32(0), B32(0), Ascii(handler), new byte[13]);
        return Box("trak", tkhd, Box("mdia", mdhd, hdlr, Box("minf", Box("stbl", tables))));
    }

    public static byte[] FileType()
    {
        return Box("ftyp", Ascii("isom"), B32(512), Ascii("isom"));
    }

    public static byte[] Chunk(string type, params byte[][] content)
    {
        byte[] data = Join(content);
        return Join(Ascii(type), U32(data.Length), data, new byte[data.Length & 1]);
    }

    public static byte[] Riff(string type, params byte[][] chunks)
    {
        return Chunk("RIFF", [Ascii(type), .. chunks]);
    }

    public static byte[] WaveFormat(int tag, int channels, int rate, int bytesPerSecond)
    {
        return Join(U16(tag), U16(channels), U32(rate), U32(bytesPerSecond), U16(4), U16(16), U16(0));
    }

    public static byte[] AsfObject(Guid id, params byte[][] content)
    {
        byte[] data = Join(content);
        return Join(id.ToByteArray(), U64(data.Length + 24), data);
    }

    // MPEG 1 layer III, 128 kbit/s, 44100 Hz, stereo: 144 * 128000 / 44100 = 417 bytes a frame.
    public static byte[] Mp3Frame()
    {
        byte[] frame = new byte[417];
        new byte[] { 0xFF, 0xFB, 0x90, 0x00 }.CopyTo(frame, 0);
        return frame;
    }
}
