// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs.Jpeg;

/// <summary>
/// The JPEG decoder (ITU-T T.81, JFIF, Adobe APP14; spec 14 section 4.12): <see cref="JpegScanDecoder"/> decodes the scans into one
/// sample plane per component, <see cref="JpegUpsampler"/> brings every component to the resolution of the image (FR-IMG-252) and
/// <see cref="JpegColorConverter"/> turns the samples into pixels (FR-IMG-255..257), row by row.
/// </summary>
/// <remarks>
/// <para>
/// <b>Pixels.</b> Gray frames give <see cref="PixelFormat.Gray8"/>; frames of three components and the four-component frames (CMYK and
/// YCCK, converted by the naive formulas) give <see cref="PixelFormat.Rgb24"/>, as <see cref="DecodeOptions.PreferredFormat"/> allows
/// also <see cref="PixelFormat.Rgba32"/> (opaque) for every frame, <see cref="PixelFormat.Gray8"/> for gray frames and
/// <see cref="PixelFormat.Cmyk32"/> for four components (ink amounts; the Adobe inversion is undone). Another preferred format is
/// reported once with PS1404 and not given (FR-IMG-192).
/// </para>
/// <para>
/// <b>Metadata.</b> The resolution is set from JFIF or Exif (FR-IMG-262); the comments, the orientation and the ICC profile go to
/// <see cref="RasterImage.Metadata"/>. With <see cref="ColorConversion.KeepProfile"/> a profile whose colour space matches the pixels is
/// attached to the image. Converting pixels through a profile is not available yet: with <see cref="ColorConversion.ToSrgb"/> (and for a
/// profile that does not match the pixels) the profile is ignored with PS1407 and the pixels stay as decoded.
/// </para>
/// <para>
/// <b>Damage and limits.</b> Damaged data, the limits, the budget and cancellation are those of <see cref="JpegScanDecoder"/>; the
/// output image is checked against the limits and the budget before it is created, and the rows are looked at for cancellation by
/// <see cref="DecodeContext"/>. A stream is read into memory first, up to <c>MaxInputBytes</c>. The decoder is stateless and safe to use
/// from several threads at once (NFR-IMG-012).
/// </para>
/// <para>
/// <b>DCT scaling</b> (FR-IMG-259). With <see cref="DecodeOptions.TargetSize"/> the image is decoded at 1/2, 1/4 or 1/8 of its size, the
/// smallest of the four scales that keeps both dimensions at least the target (<see cref="ScaledIdct.ChooseShift"/>), and an image above
/// the limits with action <c>Clamp</c> at the scale that brings it within them, up to 1/8; the planes are scaled by the reduced IDCTs
/// of <see cref="ScaledIdct"/>, and the image is the stated size divided by the scale, rounded up. Its resolution is scaled by the
/// same ratio, so that it keeps its size on the page. The other metadata is unchanged.
/// </para>
/// </remarks>
internal sealed class JpegDecoder : IImageDecoder
{
    private const int InitialBufferBytes = 64 * 1024;
    private const int IccColorSpaceOffset = 16;
    private const int IccHeaderBytes = 128;

    private static DiagnosticLocation Location { get; } = new(PartName: nameof(ImageFormat.Jpeg));

    /// <inheritdoc />
    public ImageFormat Format => ImageFormat.Jpeg;

    /// <inheritdoc />
    public RasterImage Decode(Stream data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);

        // The marker reader works on the whole file in memory; MaxInputBytes bounds what a stream may bring.
        long limit = Math.Min(request.Limits.ToResourceLimits().MaxInputBytes, Array.MaxLength);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(InitialBufferBytes);
        int length = 0;
        try
        {
            using (var limited = new LimitedReadStream(data, limit, LimitIds.MaxInputBytes, request.Reporter, Location, leaveOpen: true))
            {
                while (true)
                {
                    request.CancellationToken.ThrowIfCancellationRequested();
                    if (length == buffer.Length)
                    {
                        if (length >= Array.MaxLength)
                        {
                            break;
                        }

                        byte[] larger = ArrayPool<byte>.Shared.Rent((int)Math.Min((long)length * 2, Array.MaxLength));
                        buffer.AsSpan(0, length).CopyTo(larger);
                        ArrayPool<byte>.Shared.Return(buffer);
                        buffer = larger;
                    }

                    int read = limited.Read(buffer, length, buffer.Length - length);
                    if (read == 0)
                    {
                        break;
                    }

                    length += read;
                }
            }

            return Decode(buffer.AsSpan(0, length), request);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <inheritdoc />
    public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        using JpegDecodedFrame decoded = JpegScanDecoder.Decode(data, request);
        JpegFrame frame = decoded.Frame;
        JpegMetadata metadata = decoded.Metadata;
        int componentCount = frame.Components.Length;
        JpegColorTransform transform = JpegColorConverter.Choose(frame, metadata, out bool adobeInvalid);
        if (adobeInvalid)
        {
            request.Reporter.Report(
                DiagnosticDescriptors.ImageFeatureUnsupported,
                Location,
                deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"adobe-transform:{metadata.AdobeTransform}"));
        }

        // JpegScanDecoder checked the stated size against the limits and chose the DCT scale; the image has the size of the scaled planes.
        PixelFormat format = ChooseFormat(componentCount, request);
        int outputWidth = decoded.OutputWidth;
        int outputHeight = decoded.OutputHeight;
        var size = new DecodeSize(outputWidth, outputHeight, decoded.ScaleShift, (long)outputWidth * outputHeight * format.GetBytesPerPixel());
        using var context = new DecodeContext(request, ImageFormat.Jpeg, size, format);
        ConvertRows(decoded, transform, format, context);
        if (decoded.DamageReason is { } reason)
        {
            // JpegScanDecoder reported PS1402 already; Finish reports it under the same key, which the reporter does not repeat.
            context.Damaged(reason, decoded.DamageOffset);
        }

        RasterImage image = context.Finish();
        try
        {
            Attach(image, request, metadata, format, frame, decoded.ScaleShift);
            return image;
        }
        catch
        {
            image.Dispose();
            throw;
        }
    }

    // The pixel format of the image: the preferred one when the frame can give it, otherwise the nearest (FR-IMG-192).
    private static PixelFormat ChooseFormat(int componentCount, DecodeRequest request)
    {
        PixelFormat nearest = componentCount == 1 ? PixelFormat.Gray8 : PixelFormat.Rgb24;
        if (request.Options.PreferredFormat is not { } preferred)
        {
            return nearest;
        }

        bool possible = preferred switch
        {
            PixelFormat.Rgb24 or PixelFormat.Rgba32 => true,
            PixelFormat.Gray8 => componentCount == 1,
            PixelFormat.Cmyk32 => componentCount == 4,
            _ => false,
        };

        if (possible)
        {
            return preferred;
        }

        request.Reporter.Report(
            DiagnosticDescriptors.ImageFeatureUnsupported,
            Location,
            deduplicationKey: string.Create(CultureInfo.InvariantCulture, $"preferred:{preferred}"));
        return nearest;
    }

    // Upsamples the components of every row to the size of the image and converts them to pixels.
    private static void ConvertRows(JpegDecodedFrame decoded, JpegColorTransform transform, PixelFormat format, DecodeContext context)
    {
        JpegFrame frame = decoded.Frame;
        int count = frame.Components.Length;
        int width = decoded.OutputWidth;
        var upsamplers = new JpegUpsampler[count];
        for (int c = 0; c < count; c++)
        {
            upsamplers[c] = new JpegUpsampler(decoded.GetScaledComponent(c), frame.MaxHorizontalSampling, frame.MaxVerticalSampling, width);
        }

        bool adobe = decoded.Metadata.HasAdobe;
        byte[] rows = ArrayPool<byte>.Shared.Rent(count * width);
        try
        {
            for (int y = 0; y < decoded.OutputHeight; y++)
            {
                for (int c = 0; c < count; c++)
                {
                    upsamplers[c].ReadRow(decoded.GetPlane(c), y, rows.AsSpan(c * width, width));
                }

                JpegColorConverter.ConvertRow(
                    transform,
                    adobe,
                    rows.AsSpan(0, width),
                    count > 1 ? rows.AsSpan(width, width) : default,
                    count > 1 ? rows.AsSpan(2 * width, width) : default,
                    count > 3 ? rows.AsSpan(3 * width, width) : default,
                    format,
                    context.GetRow(y));
                context.CompleteRow();
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rows);
        }
    }

    // Puts the resolution, the profile and the metadata of the stream on the decoded image. A DCT-scaled image has fewer pixels for the
    // same size on the page, so its resolution is scaled by the ratio of the sizes, as the resampler does.
    private static void Attach(RasterImage image, DecodeRequest request, JpegMetadata metadata, PixelFormat format, JpegFrame frame, int scaleShift)
    {
        metadata.GetDpi(out double? dpiX, out double? dpiY);
        if (dpiX is not null || dpiY is not null)
        {
            double horizontal = scaleShift == 0 ? 1.0 : (double)image.Width / frame.Width;
            double vertical = scaleShift == 0 ? 1.0 : (double)image.Height / frame.Height;
            image.SetDpi((dpiX * horizontal) ?? double.NaN, (dpiY * vertical) ?? double.NaN);
        }

        ReadOnlyMemory<byte> profile = metadata.IccProfile;
        ColorConversion conversion = request.Options.Color;
        if (!profile.IsEmpty && conversion != ColorConversion.None)
        {
            if (conversion == ColorConversion.KeepProfile && MatchesPixels(profile.Span, format))
            {
                image.SetProfile(profile);
            }
            else
            {
                // The conversion through the profile arrives with S14.14, and a profile of another colour space than the pixels cannot be attached.
                request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, Location, deduplicationKey: "icc");
            }
        }

        IReadOnlyList<string> comments = metadata.Comments;
        if (comments.Count == 0 && metadata.Orientation == ExifOrientation.Unspecified && profile.IsEmpty)
        {
            return;
        }

        var text = new List<ImageTextEntry>(comments.Count);
        foreach (string comment in comments)
        {
            text.Add(new ImageTextEntry("Comment", comment));
        }

        image.SetMetadata(new ImageMetadata
        {
            Orientation = metadata.Orientation,
            IccProfile = profile,
            TextEntries = text,
        });
    }

    // The data colour space of an ICC profile (header bytes 16 to 19) against the pixels that were decoded.
    private static bool MatchesPixels(ReadOnlySpan<byte> profile, PixelFormat format)
    {
        if (profile.Length < IccHeaderBytes)
        {
            return false;
        }

        ReadOnlySpan<byte> space = profile.Slice(IccColorSpaceOffset, 4);
        return format switch
        {
            PixelFormat.Gray8 => space.SequenceEqual("GRAY"u8),
            PixelFormat.Rgb24 or PixelFormat.Rgba32 => space.SequenceEqual("RGB "u8),
            PixelFormat.Cmyk32 => space.SequenceEqual("CMYK"u8),
            _ => false,
        };
    }
}
