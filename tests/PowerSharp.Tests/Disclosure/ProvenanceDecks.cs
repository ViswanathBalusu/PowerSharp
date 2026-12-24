// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Disclosure;

/// <summary>Decks with content of a model, and small whole PNG and JPEG files.</summary>
internal static class ProvenanceDecks
{
    public static readonly DateTimeOffset Time = new(2026, 12, 24, 10, 30, 0, TimeSpan.Zero);

    /// <summary>A one-pixel PNG file with the given chunks behind its header.</summary>
    public static byte[] Png(params (string Type, byte[] Data)[] chunks)
    {
        var file = new List<byte> { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
        Add("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0]);
        foreach ((string type, byte[] data) in chunks)
        {
            Add(type, data);
        }

        // zlib: one stored block with the filter byte and one gray pixel.
        Add("IDAT", [0x78, 0x01, 0x01, 2, 0, 0xFD, 0xFF, 0, 0x80, 0, 0x82, 0, 0x81]);
        Add("IEND", []);
        return [.. file];

        void Add(string type, byte[] data)
        {
            byte[] length = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, data.Length);
            byte[] body = [.. Encoding.ASCII.GetBytes(type), .. data];
            byte[] crc = new byte[4];
            BinaryPrimitives.WriteUInt32BigEndian(crc, Crc(body));
            file.AddRange([.. length, .. body, .. crc]);
        }
    }

    /// <summary>The segments of a JPEG file up to its scan, and some bytes that stand for the scan.</summary>
    public static byte[] Jpeg(params (byte Marker, byte[] Data)[] segments)
    {
        var file = new List<byte> { 0xFF, 0xD8 };
        Add(0xE0, [0x4A, 0x46, 0x49, 0x46, 0, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        foreach ((byte marker, byte[] data) in segments)
        {
            Add(marker, data);
        }

        Add(0xC0, [8, 0, 1, 0, 1, 1, 1, 0x11, 0]);
        Add(0xDA, [1, 1, 0, 0, 63, 0]);
        file.AddRange([0x12, 0x34, 0xFF, 0x00, 0x56, 0xFF, 0xD9]);
        return [.. file];

        void Add(byte marker, byte[] data)
        {
            int length = data.Length + 2;
            file.AddRange([0xFF, marker, (byte)(length >> 8), (byte)length, .. data]);
        }
    }

    public static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int i = 0; i < 8; i++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    public static AiChangeSet Set(params AiChange[] changes)
    {
        return new AiChangeSet("generateDeck", "model-1", Time, changes);
    }

    /// <summary>A deck of two slides, of which a model made the text on the first.</summary>
    public static Presentation Generated()
    {
        Presentation deck = ScanDecks.Create();
        _ = deck.Slides.Add(deck.Layouts[^1]);
        AutoShape text = deck.Slides[0].Shapes.Shapes.AddTextBox(ScanDecks.Box, "Sales grew");
        _ = deck.Slides[1].Shapes.Shapes.AddTextBox(ScanDecks.Box, "By a person");
        _ = AiContentMarking.Mark(deck, Set(new AiChange(ElementRef.Of(text), AiChangeKind.Generated)));
        return deck;
    }

    public static PictureFrame Picture(Presentation deck, byte[] image)
    {
        return deck.Slides[0].Shapes.Shapes.AddPicture(deck.Images.Add(image).Reference, ScanDecks.Box);
    }

    public static byte[] FileOf(PictureFrame frame)
    {
        return frame.Fill.Blip.Image!.Value.Resolve(frame.Presentation!).ReadAllBytes().ToArray();
    }
}
