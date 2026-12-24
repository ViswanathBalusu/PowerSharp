// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Threading;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// Cuts a region out of a JPEG file without decoding it to pixels (FR-IMG-138): the quantized coefficients of the MCUs that the region
/// touches go to a new file, so the pixels of the region stay exactly as they were.
/// </summary>
/// <remarks>
/// The new image starts at an MCU, and is one MCU larger at an edge where the upsampling of the chroma would otherwise miss the samples
/// next to the region. Only the resolution, the ICC profile and the Adobe segment are kept: Exif data can hold a small copy of the whole
/// picture, with the parts that were cut off.
/// </remarks>
internal static class JpegLosslessCrop
{
    // The largest coefficients of 8-bit samples (T.81 F.1.2.1 and F.1.2.2); a file with larger ones is damaged.
    private const int MaxDc = 1024;
    private const int MaxAc = 1023;
    private const int MaxIccChunk = 65_519;

    /// <summary>Cuts a region.</summary>
    /// <param name="data">The JPEG file.</param>
    /// <param name="region">The region that has to stay; it lies inside the image.</param>
    /// <param name="request">The limits and the budget of the work, and its cancellation.</param>
    /// <param name="kept">
    /// The region that the new image has, in pixels of the old one; it contains <paramref name="region"/>. It is the whole image when there is nothing to cut off, and empty when the
    /// file cannot be cut this way: it is damaged, or lossless, or not of 8 bits.
    /// </param>
    /// <returns>The new file, or <see langword="null"/> when there is none.</returns>
    internal static byte[]? TryCrop(ReadOnlySpan<byte> data, PixelRect region, DecodeRequest request, out PixelRect kept)
    {
        ArgumentNullException.ThrowIfNull(request);
        kept = default;
        var reader = new JpegMarkerReader(data, request);
        JpegFrame frame = reader.Frame;
        if (frame.IsLossless || frame.IsDifferential || frame.Precision != 8)
        {
            return null;
        }

        if (region.X < 0 || region.Y < 0 || region.Width <= 0 || region.Height <= 0
            || region.X > frame.Width - region.Width || region.Y > frame.Height - region.Height)
        {
            throw new ArgumentException("The region lies outside the image.", nameof(region));
        }

        if (request.CheckSize(ImageFormat.Jpeg, frame.Width, frame.Height, PixelFormat.Rgb24).ReductionShift > 0)
        {
            return null;
        }

        PixelRect expanded = Expand(frame, region);
        if (expanded.Width == frame.Width && expanded.Height == frame.Height)
        {
            kept = expanded;
            return null;
        }

        using JpegCoefficients coefficients = JpegProgressiveDecoder.ReadCoefficients(data, ref reader, request);
        if (coefficients.Damage.Reason is not null)
        {
            return null;
        }

        JpegCoefficientImage image = CreateImage(frame, coefficients, expanded);
        if (!HasPlainValues(image, request.CancellationToken))
        {
            return null;
        }

        using var output = new MemoryStream();
        var writer = new JpegBitWriter(output);
        writer.WriteMarker(JpegMarker.Soi);
        WriteMetadata(writer, frame, reader.Metadata);
        if (frame.IsProgressive && image.Components.Length is 1 or 3)
        {
            JpegProgressiveEncoder.WriteProgressive(writer, image, 0, request.CancellationToken);
        }
        else
        {
            JpegProgressiveEncoder.WriteSequential(writer, image, request.CancellationToken);
        }

        writer.WriteMarker(JpegMarker.Eoi);
        writer.Flush();
        kept = expanded;
        return output.ToArray();
    }

    // The region outward to MCU boundaries, and to the edge of the image where the last MCU goes past it.
    private static PixelRect Expand(JpegFrame frame, PixelRect region)
    {
        bool horizontal = false;
        bool vertical = false;
        foreach (JpegComponent component in frame.Components)
        {
            horizontal |= component.HorizontalSampling != frame.MaxHorizontalSampling;
            vertical |= component.VerticalSampling != frame.MaxVerticalSampling;
        }

        (int left, int right) = Expand(region.X, region.X + region.Width, 8 * frame.MaxHorizontalSampling, frame.Width, horizontal ? 1 : 0);
        (int top, int bottom) = Expand(region.Y, region.Y + region.Height, 8 * frame.MaxVerticalSampling, frame.Height, vertical ? 1 : 0);
        return new PixelRect(left, top, right - left, bottom - top);
    }

    // The triangle filter of the upsampling reads one chroma sample beyond a pixel, which lies in the next MCU for the outermost pixel only.
    private static (int Start, int End) Expand(int start, int end, int mcu, int size, int margin)
    {
        int first = Math.Max(0, start - margin) / mcu * mcu;
        long last = ((long)Math.Min(size, end + margin) + mcu - 1) / mcu * mcu;
        return (first, (int)Math.Min(last, size));
    }

    private static JpegCoefficientImage CreateImage(JpegFrame frame, JpegCoefficients source, PixelRect kept)
    {
        int count = frame.Components.Length;
        var components = new JpegCoefficientComponent[count];
        int mcuColumn = kept.X / (8 * frame.MaxHorizontalSampling);
        int mcuRow = kept.Y / (8 * frame.MaxVerticalSampling);
        int[] columns = new int[count];
        int[] rows = new int[count];

        // A file can define a slot again between scans, so every component gets a slot of its own, or shares one with an equal table.
        ushort[]?[] quantization = new ushort[]?[4];
        for (int c = 0; c < count; c++)
        {
            JpegComponent component = frame.Components[c];
            ushort[] table = source.Quantization[c]!.Zigzag.ToArray();
            int slot = 0;
            while (quantization[slot] is { } other && !other.AsSpan().SequenceEqual(table))
            {
                slot++;
            }

            quantization[slot] = table;
            components[c] = new JpegCoefficientComponent(component.Id, component.HorizontalSampling, component.VerticalSampling, slot, c is 1 or 2 ? 1 : 0);
            columns[c] = mcuColumn * component.HorizontalSampling;
            rows[c] = mcuRow * component.VerticalSampling;
        }

        CoefficientBuffer buffer = source.Buffer;
        return new JpegCoefficientImage(
            kept.Width,
            kept.Height,
            components,
            quantization,
            (component, row) => buffer.GetRow(component, rows[component] + row)[(columns[component] * CoefficientBuffer.BlockLength)..]);
    }

    private static bool HasPlainValues(JpegCoefficientImage image, CancellationToken cancellationToken)
    {
        for (int c = 0; c < image.Components.Length; c++)
        {
            int rows = image.McusPerColumn * image.Components[c].Vertical;
            int blocks = image.McusPerLine * image.Components[c].Horizontal;
            for (int row = 0; row < rows; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                ReadOnlySpan<short> line = image.GetRow(c, row)[..(blocks * CoefficientBuffer.BlockLength)];
                for (int block = 0; block < blocks; block++)
                {
                    ReadOnlySpan<short> values = line.Slice(block * CoefficientBuffer.BlockLength, CoefficientBuffer.BlockLength);
                    if (values[0] is < -MaxDc or > MaxDc || values[1..].ContainsAnyExceptInRange((short)-MaxAc, (short)MaxAc))
                    {
                        return false;
                    }
                }
            }
        }

        return true;
    }

    private static void WriteMetadata(JpegBitWriter writer, JpegFrame frame, JpegMetadata metadata)
    {
        // JFIF and Exif can both give the resolution, so the new file states the one that is in force. A JFIF segment also says that three
        // components are YCbCr, so an image of another colour model does not get one that it did not have.
        metadata.GetDpi(out double? dpiX, out double? dpiY);
        bool fits = JpegColorConverter.Choose(frame, metadata, null, out _) is JpegColorTransform.Gray or JpegColorTransform.YCbCr;
        if (metadata.HasJfif || (fits && dpiX is not null))
        {
            bool dense = dpiX is not null && dpiY is not null;
            Span<byte> segment = stackalloc byte[18];
            segment.Clear();
            segment[0] = 0xFF;
            segment[1] = JpegMarker.App0;
            segment[3] = 16;
            "JFIF\0"u8.CopyTo(segment[4..]);
            segment[9] = 1;
            segment[10] = 2;
            segment[11] = dense ? (byte)1 : (byte)0;
            BinaryPrimitives.WriteUInt16BigEndian(segment[12..], dense ? Density(dpiX!.Value) : Ratio(metadata.JfifDensityX));
            BinaryPrimitives.WriteUInt16BigEndian(segment[14..], dense ? Density(dpiY!.Value) : Ratio(metadata.JfifDensityY));
            writer.WriteRaw(segment);
        }

        if (metadata.HasAdobe)
        {
            writer.WriteRaw([0xFF, JpegMarker.App14, 0, 14, .. "Adobe"u8, 0, 100, 0, 0, 0, 0, (byte)metadata.AdobeTransform]);
        }

        ReadOnlySpan<byte> profile = metadata.IccProfile.Span;
        int chunks = (profile.Length + MaxIccChunk - 1) / MaxIccChunk;
        for (int chunk = 0; chunk < chunks && chunks <= 255; chunk++)
        {
            ReadOnlySpan<byte> part = profile[(chunk * MaxIccChunk)..];
            part = part[..Math.Min(part.Length, MaxIccChunk)];
            int length = part.Length + 16;
            writer.WriteRaw([0xFF, JpegMarker.App2, (byte)(length >> 8), (byte)length, .. "ICC_PROFILE\0"u8, (byte)(chunk + 1), (byte)chunks]);
            writer.WriteRaw(part);
        }
    }

    private static ushort Density(double dpi)
    {
        return (ushort)Math.Clamp(Math.Round(dpi, MidpointRounding.AwayFromZero), 1, ushort.MaxValue);
    }

    private static ushort Ratio(int value)
    {
        return (ushort)Math.Clamp(value, 1, ushort.MaxValue);
    }
}
