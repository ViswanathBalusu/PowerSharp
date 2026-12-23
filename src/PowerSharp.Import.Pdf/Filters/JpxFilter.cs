// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Codecs.Jpx;

namespace PowerSharp.Import.Pdf.Filters;

/// <summary>
/// Decodes the data of <c>JPXDecode</c> streams (ISO 32000-2 section 7.4.9; spec 31 FR-IMP-068): a JPEG 2000 file or codestream becomes interleaved colour
/// samples of 8 or 16 bits and, when the image asks for it, its opacity.
/// </summary>
internal static class JpxFilter
{
    // Annex C of ISO 32000-2: the most colorants of a DeviceN color space.
    private const int MaxColors = 32;

    /// <summary>Decodes a stream.</summary>
    /// <param name="input">The encoded bytes.</param>
    /// <param name="smaskInData">The value of <c>/SMaskInData</c>: 0 to ignore the opacity, 1 to return it, 2 when the colors are premultiplied with it.</param>
    /// <param name="rawSamples">Whether the samples are indices of the image's own color table: they are not scaled, and a palette in the data is not used.</param>
    /// <param name="output">Receives the rows of samples.</param>
    /// <param name="guard">The guard of the import.</param>
    /// <param name="limits">The limits of the import. A larger image is decoded at a lower resolution (PS3119).</param>
    /// <returns>
    /// The image, or <see langword="null"/> when nothing can be decoded or part 1 of JPEG 2000 does not cover it. What is invalid or missing is left out and
    /// marks the output as damaged (PS3106).
    /// </returns>
    public static PdfImageSamples? Decode(
        ReadOnlyMemory<byte> input,
        int smaskInData,
        bool rawSamples,
        FilterOutput output,
        LimitGuard guard,
        PdfImportLimits limits)
    {
        var work = new JpxWork(guard, limits);
        var boxes = JpxBoxes.Read(input);
        CodestreamHeader? header = boxes is null ? null : CodestreamHeader.Read(boxes.Codestream, work);
        JpxImage? image = null;
        bool damaged = true;
        (JpxChannel[] colors, JpxChannel? opacity) = ([], null);
        if (header is not null)
        {
            (colors, opacity) = ChooseChannels(boxes!, header, smaskInData, rawSamples);
            int[] needed = [.. colors.Append(opacity ?? colors[0]).Select(static channel => channel.Component).Distinct()];
            image = JpxDecoder.Decode(header, needed, work, out damaged);
        }

        if (work.IsExceeded)
        {
            new CodecDiagnostics(output, guard, limits).ReportLimit();
        }

        if (image is null || damaged || boxes!.IsDamaged)
        {
            output.MarkDamaged();
        }

        if (image is null)
        {
            return null;
        }

        bool isSycc = !rawSamples && boxes!.ColorSpace == JpxColorSpace.Sycc && colors.Length == 3;
        int bits = colors.Any(channel => PrecisionOf(channel, image, boxes!.Palette) > 8) ? 16 : 8;
        int height = WriteColors(image, colors, rawSamples ? null : boxes!.Palette, bits, scale: !rawSamples, isSycc, output);
        if (height == 0)
        {
            return null;
        }

        PdfSampleColor color = rawSamples
            ? PdfSampleColor.FromDictionary
            : (boxes!.ColorSpace, colors.Length) switch
            {
                (JpxColorSpace.Gray, 1) => PdfSampleColor.Gray,
                (JpxColorSpace.Srgb or JpxColorSpace.Sycc, 3) => PdfSampleColor.Srgb,
                (JpxColorSpace.Icc, _) => PdfSampleColor.Icc,
                _ => PdfSampleColor.FromDictionary,
            };
        return new PdfImageSamples(output.Complete(), image.Width, height, colors.Length, bits)
        {
            Color = color,
            IccProfile = color == PdfSampleColor.Icc ? boxes!.IccProfile : default,
            Alpha = opacity is { } channel ? ReadOpacity(image, channel, boxes!.Palette, height) : default,
            AlphaPremultiplied = opacity is not null && smaskInData == 2,
            ReducedBy = image.ReducedBy,
        };
    }

    // The channels with the colors in their order, and the one with the opacity (ITU-T T.800 sections I.5.3.5 and I.5.3.6).
    private static (JpxChannel[] Colors, JpxChannel? Opacity) ChooseChannels(JpxBoxes boxes, CodestreamHeader header, int smaskInData, bool rawSamples)
    {
        int columns = boxes.Palette?.Precisions.Length ?? 0;
        JpxChannel[] channels = [.. boxes.Channels.Where(channel => channel.Component < header.Components.Count && channel.Column < columns)];
        if (rawSamples || channels.Length == 0 || channels.Length < boxes.Channels.Count)
        {
            channels = [.. Enumerable.Range(0, header.Components.Count).Select(static index => new JpxChannel(index, -1))];
        }

        JpxDefinition[] definitions = [.. boxes.Definitions.Where(definition => definition.Channel < channels.Length)];
        JpxChannel? opacity = null;
        foreach (JpxDefinition definition in definitions)
        {
            if (definition.Type is 1 or 2 && smaskInData is 1 or 2)
            {
                opacity ??= channels[definition.Channel];
            }
        }

        JpxChannel[] colors =
        [
            .. definitions
                .Where(static definition => definition is { Type: 0, Association: > 0 and < 0xFFFF })
                .OrderBy(static definition => definition.Association)
                .Select(definition => channels[definition.Channel]),
        ];
        if (colors.Length == 0)
        {
            colors = channels;
        }

        // Channels that the color space has no use for are not described as such by every file.
        int most = rawSamples ? 1 : boxes.ColorSpace switch
        {
            JpxColorSpace.Gray => 1,
            JpxColorSpace.Srgb or JpxColorSpace.Sycc => 3,
            _ => MaxColors,
        };
        return (colors.Length > most ? colors[..most] : colors, opacity);
    }

    private static int PrecisionOf(JpxChannel channel, JpxImage image, JpxPalette? palette)
    {
        return channel.Column < 0 ? image.Planes[channel.Component]!.Component.Precision : palette!.Precisions[channel.Column];
    }

    // Returns the number of rows that the output took.
    private static int WriteColors(JpxImage image, JpxChannel[] colors, JpxPalette? palette, int bits, bool scale, bool isSycc, FilterOutput output)
    {
        ushort[] samples = new ushort[image.Width];
        ushort[] pixels = new ushort[image.Width * colors.Length];
        byte[] bytes = new byte[pixels.Length * bits / 8];
        for (int y = 0; y < image.Height; y++)
        {
            for (int i = 0; i < colors.Length; i++)
            {
                ReadChannel(image, colors[i], palette, scale ? bits : 0, y, samples);
                for (int x = 0; x < samples.Length; x++)
                {
                    pixels[(x * colors.Length) + i] = samples[x];
                }
            }

            if (isSycc)
            {
                ComponentTransforms.ConvertSycc(pixels, (1 << bits) - 1);
            }

            for (int i = 0; i < pixels.Length; i++)
            {
                if (bits == 8)
                {
                    bytes[i] = (byte)pixels[i];
                }
                else
                {
                    BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2 * i), pixels[i]);
                }
            }

            if (!output.Write(bytes))
            {
                return y;
            }
        }

        return image.Height;
    }

    private static byte[] ReadOpacity(JpxImage image, JpxChannel channel, JpxPalette? palette, int height)
    {
        byte[] opacity = new byte[image.Width * height];
        ushort[] samples = new ushort[image.Width];
        for (int y = 0; y < height; y++)
        {
            ReadChannel(image, channel, palette, 8, y, samples);
            for (int x = 0; x < samples.Length; x++)
            {
                opacity[(y * image.Width) + x] = (byte)samples[x];
            }
        }

        return opacity;
    }

    // Reads a row and scales it to a number of bits; 0 leaves the samples as they are.
    private static void ReadChannel(JpxImage image, JpxChannel channel, JpxPalette? palette, int bits, int y, ushort[] samples)
    {
        image.ReadRow(channel.Component, y, samples);
        int precision = image.Planes[channel.Component]!.Component.Precision;
        if (channel.Column >= 0)
        {
            int columns = palette!.Precisions.Length;
            for (int x = 0; x < samples.Length; x++)
            {
                samples[x] = (ushort)palette.Values[(Math.Min(samples[x], palette.Count - 1) * columns) + channel.Column];
            }

            precision = palette.Precisions[channel.Column];
        }

        if (bits != 0 && bits != precision)
        {
            for (int x = 0; x < samples.Length; x++)
            {
                samples[x] = ComponentTransforms.Scale(samples[x], precision, bits);
            }
        }
    }
}
