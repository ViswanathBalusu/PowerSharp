// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>What the first usable colour specification of a JP2 file says (ITU-T T.800 section I.5.3.3).</summary>
internal enum JpxColorSpace
{
    /// <summary>There is none, or none of those that part 1 of JPEG 2000 defines.</summary>
    Unknown = 0,

    /// <summary>sRGB (16).</summary>
    Srgb,

    /// <summary>Greyscale (17).</summary>
    Gray,

    /// <summary>sYCC (18).</summary>
    Sycc,

    /// <summary>An ICC profile.</summary>
    Icc,
}

/// <summary>A palette (ITU-T T.800 section I.5.3.4).</summary>
/// <param name="Precisions">The number of bits of the values of each column.</param>
/// <param name="Values">The values, one entry after the other; signed values are shifted, so that all are unsigned.</param>
internal sealed record JpxPalette(int[] Precisions, int[] Values)
{
    /// <summary>Gets the number of entries.</summary>
    public int Count => Values.Length / Precisions.Length;
}

/// <summary>Where the samples of a channel come from (ITU-T T.800 section I.5.3.5).</summary>
/// <param name="Component">The index of the component.</param>
/// <param name="Column">The column of the palette that the component is looked up in, or -1.</param>
internal readonly record struct JpxChannel(int Component, int Column);

/// <summary>What a channel means (ITU-T T.800 section I.5.3.6).</summary>
/// <param name="Channel">The index of the channel.</param>
/// <param name="Type">0 for a colour, 1 for opacity, 2 for premultiplied opacity.</param>
/// <param name="Association">The number of the colour from 1 on, 0 for the whole image.</param>
internal readonly record struct JpxDefinition(int Channel, int Type, int Association);

/// <summary>
/// The parts of a JPEG 2000 file that an image needs: the codestream, and from the boxes of a JP2 file around it (ITU-T T.800 annex I) the colour space, the
/// palette, the channels and their meaning. PDF also has codestreams without a file around them (ISO 32000-2 section 7.4.9).
/// </summary>
internal sealed class JpxBoxes
{
    private const int StartOfCodestream = 0xFF4F;
    private const int MaxPaletteEntries = 1024;
    private const int MaxPaletteBits = 16;

    /// <summary>Gets the codestream.</summary>
    public ReadOnlyMemory<byte> Codestream { get; private set; }

    /// <summary>Gets the colour space.</summary>
    public JpxColorSpace ColorSpace { get; private set; }

    /// <summary>Gets the ICC profile when <see cref="ColorSpace"/> is <see cref="JpxColorSpace.Icc"/>.</summary>
    public ReadOnlyMemory<byte> IccProfile { get; private set; }

    /// <summary>Gets the palette, or <see langword="null"/>.</summary>
    public JpxPalette? Palette { get; private set; }

    /// <summary>Gets the channels, or nothing when each component is a channel.</summary>
    public IReadOnlyList<JpxChannel> Channels { get; private set; } = [];

    /// <summary>Gets the meanings of the channels, or nothing when they are the colours in their order.</summary>
    public IReadOnlyList<JpxDefinition> Definitions { get; private set; } = [];

    /// <summary>Gets a value that tells whether a box was invalid; it is left out.</summary>
    public bool IsDamaged { get; private set; }

    /// <summary>Reads a file or a codestream.</summary>
    /// <param name="data">The data.</param>
    /// <returns>The parts, or <see langword="null"/> when there is no codestream.</returns>
    public static JpxBoxes? Read(ReadOnlyMemory<byte> data)
    {
        var boxes = new JpxBoxes();
        if (new JpxReader(data).Word() == StartOfCodestream)
        {
            boxes.Codestream = data;
            return boxes;
        }

        boxes.ReadAll(data, inHeader: false);
        return boxes.Codestream.IsEmpty ? null : boxes;
    }

    // Section I.4. Boxes only nest in the JP2 header box, so the depth is two.
    private void ReadAll(ReadOnlyMemory<byte> data, bool inHeader)
    {
        var reader = new JpxReader(data);
        while (reader.Remaining > 0)
        {
            int start = reader.Position;
            long length = reader.Long();
            uint type = (uint)reader.Long();
            if (length == 1)
            {
                long high = reader.Long();
                length = high > int.MaxValue ? long.MaxValue : (high << 32) | reader.Long();
            }

            int header = reader.Position - start;
            if (reader.HasFailed || (length != 0 && length < header))
            {
                IsDamaged = true;
                return;
            }

            long content = length == 0 ? reader.Remaining : length - header;
            if (content > reader.Remaining)
            {
                IsDamaged = true;
                content = reader.Remaining;
            }

            ReadOnlyMemory<byte> box = reader.Take(content);
            if (inHeader)
            {
                ReadHeaderBox(type, new JpxReader(box));
            }
            else if (type == Type("jp2h"))
            {
                ReadAll(box, inHeader: true);
            }
            else if (type == Type("jp2c") && Codestream.IsEmpty)
            {
                Codestream = box;
            }
        }
    }

    private void ReadHeaderBox(uint type, JpxReader reader)
    {
        // The image header box repeats what the codestream says, and the codestream is right when they differ (section I.5.3.1).
        if (type == Type("colr"))
        {
            ReadColor(reader);
        }
        else if (type == Type("pclr"))
        {
            Palette ??= ReadPalette(reader);
            IsDamaged |= Palette is null;
        }
        else if (type == Type("cmap") && Channels.Count == 0)
        {
            var channels = new JpxChannel[reader.Remaining / 4];
            for (int i = 0; i < channels.Length; i++)
            {
                int component = reader.Word();
                int mapping = reader.Byte();
                int column = reader.Byte();
                channels[i] = new JpxChannel(component, mapping == 1 ? column : -1);
            }

            Channels = channels;
        }
        else if (type == Type("cdef") && Definitions.Count == 0)
        {
            var definitions = new JpxDefinition[Math.Min(reader.Word(), reader.Remaining / 6)];
            for (int i = 0; i < definitions.Length; i++)
            {
                definitions[i] = new JpxDefinition(reader.Word(), reader.Word(), reader.Word());
            }

            Definitions = definitions;
        }
    }

    private void ReadColor(JpxReader reader)
    {
        if (ColorSpace != JpxColorSpace.Unknown)
        {
            return;
        }

        int method = reader.Byte();
        _ = reader.Word();
        if (method == 1)
        {
            ColorSpace = reader.Long() switch
            {
                16 => JpxColorSpace.Srgb,
                17 => JpxColorSpace.Gray,
                18 => JpxColorSpace.Sycc,
                _ => JpxColorSpace.Unknown,
            };
        }
        else if (method == 2 && reader.Remaining > 0)
        {
            ColorSpace = JpxColorSpace.Icc;
            IccProfile = reader.Take(reader.Remaining);
        }
    }

    private static JpxPalette? ReadPalette(JpxReader reader)
    {
        int entries = reader.Word();
        int columns = reader.Byte();
        if (entries is 0 or > MaxPaletteEntries || columns == 0)
        {
            return null;
        }

        int[] precisions = new int[columns];
        bool[] signed = new bool[columns];
        for (int i = 0; i < columns; i++)
        {
            int depth = reader.Byte();
            precisions[i] = (depth & 0x7F) + 1;
            signed[i] = (depth & 0x80) != 0;
            if (precisions[i] > MaxPaletteBits)
            {
                return null;
            }
        }

        int[] values = new int[entries * columns];
        for (int i = 0; i < values.Length; i++)
        {
            int precision = precisions[i % columns];
            int value = precision > 8 ? reader.Word() : reader.Byte();
            int half = signed[i % columns] ? 1 << (precision - 1) : 0;
            values[i] = (value + half) & ((1 << precision) - 1);
        }

        return reader.HasFailed ? null : new JpxPalette(precisions, values);
    }

    private static uint Type(string name)
    {
        return ((uint)name[0] << 24) | ((uint)name[1] << 16) | ((uint)name[2] << 8) | name[3];
    }
}
