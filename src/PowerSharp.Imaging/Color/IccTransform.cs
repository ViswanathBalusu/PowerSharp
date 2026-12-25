// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging;

/// <summary>
/// Converts colours from the data colour space of an ICC profile to sRGB (spec 14 FR-IMG-619, FR-IMG-620). Transforms are immutable,
/// safe to share between threads and cached, so that asking again for the same profile and intent is cheap.
/// </summary>
/// <remarks>
/// A profile with a lookup table to its connection space (the tags A2B0 to A2B2) converts through the table of the intent, whatever its colour space: gray, RGB, CMYK, CIELAB, XYZ or
/// two to fifteen inks. Other profiles are supported when they are RGB matrix/TRC or gray TRC. Colours outside the sRGB gamut are clipped. Without tables the intents give the same
/// colours. <see cref="IccRenderingIntent.IccAbsoluteColorimetric"/> of a profile that is neither gray nor for a display keeps the colour of the media white.
/// </remarks>
public sealed class IccTransform
{
    private readonly MatrixTrcTransform? _transform;
    private readonly LutTransform? _table;

    private IccTransform(MatrixTrcTransform? transform, LutTransform? table, int componentCount, IccRenderingIntent intent, bool isIdentity)
    {
        _transform = transform;
        _table = table;
        ComponentCount = componentCount;
        Intent = intent;
        IsIdentity = isIdentity;
    }

    /// <summary>Gets a value that tells whether the profile is equivalent to sRGB, so that components are returned as they are.</summary>
    public bool IsIdentity { get; }

    /// <summary>Gets the intent that the transform was built for.</summary>
    internal IccRenderingIntent Intent { get; }

    /// <summary>Gets the number of components of a colour.</summary>
    internal int ComponentCount { get; }

    /// <summary>Returns the transform of a profile to sRGB.</summary>
    /// <param name="source">The profile.</param>
    /// <param name="intent">The rendering intent, or <see langword="null"/> for that of the header, which also replaces an intent that the profile does not support.</param>
    /// <returns>The transform.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    /// <exception cref="IccProfileException">The profile has no usable lookup table and is neither an RGB matrix/TRC nor a gray TRC profile.</exception>
    public static IccTransform ToSrgb(IccProfile source, IccRenderingIntent? intent = null)
    {
        if (TryToSrgb(source, intent, out IccTransform? transform))
        {
            return transform;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.IccProfileIgnored;
        new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
            descriptor,
            new IccProfileException(descriptor.Code, "It has no usable lookup table and is neither an RGB matrix/TRC nor a gray TRC profile."));
        return null!;
    }

    /// <summary>Returns the transform of a profile to sRGB, if the profile is of a supported kind.</summary>
    /// <param name="source">The profile.</param>
    /// <param name="intent">The rendering intent, or <see langword="null"/> for that of the header, which also replaces an intent that the profile does not support.</param>
    /// <param name="transform">Receives the transform, or <see langword="null"/>.</param>
    /// <returns>Whether the profile is supported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is <see langword="null"/>.</exception>
    public static bool TryToSrgb(IccProfile source, IccRenderingIntent? intent, [NotNullWhen(true)] out IccTransform? transform)
    {
        ArgumentNullException.ThrowIfNull(source);
        transform = null;
        IccRenderingIntent used = source.DefaultIntent;
        if (intent is { } requested)
        {
            foreach (IccRenderingIntent supported in source.SupportedIntents)
            {
                used = supported == requested ? requested : used;
            }
        }

        transform = IccTransformCache.Shared.GetOrCreate(source, used, Create);
        return transform is not null;
    }

    /// <summary>Converts one colour.</summary>
    /// <param name="components">The components in [0, 1], as many as the profile has; values outside are clipped.</param>
    /// <returns>The sRGB colour, opaque.</returns>
    /// <exception cref="ArgumentException">The number of components is not that of the profile.</exception>
    public ColorF ConvertColor(ReadOnlySpan<float> components)
    {
        if (components.Length != ComponentCount)
        {
            throw new ArgumentException("The colour must have as many components as the profile.", nameof(components));
        }

        if (IsIdentity)
        {
            float red = Clip(components[0]);
            return ComponentCount == 1 ? new ColorF(red, red, red, 1f) : new ColorF(red, Clip(components[1]), Clip(components[2]), 1f);
        }

        (float r, float g, float b) = _table is not null ? _table.Convert(components) : _transform!.Convert(components);
        return new ColorF(r, g, b, 1f);
    }

    /// <summary>Converts pixels without padding between them. Alpha is kept, or 1 when the source has none.</summary>
    /// <param name="source">The pixels in the colour space of the profile: a gray format for a gray profile, an RGB format for an RGB profile, <see cref="PixelFormat.Cmyk32"/> for a CMYK profile.</param>
    /// <param name="sourceFormat">The format of <paramref name="source"/>.</param>
    /// <param name="destination">Receives the sRGB pixels. It may start where <paramref name="source"/> starts if its pixels are not larger.</param>
    /// <param name="destinationFormat">The format of <paramref name="destination"/>: an RGB format, or a gray one for a gray profile.</param>
    /// <param name="pixelCount">The number of pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pixelCount"/> is negative.</exception>
    /// <exception cref="ArgumentException">A format does not fit the profile, or a span is too short.</exception>
    public void ConvertPixels(ReadOnlySpan<byte> source, PixelFormat sourceFormat, Span<byte> destination, PixelFormat destinationFormat, int pixelCount)
    {
        if (!TryGetLayout(sourceFormat, out PixelLayout from) || from.Colors != ComponentCount)
        {
            throw new ArgumentException("The source format does not fit the colour space of the profile.", nameof(sourceFormat));
        }

        Convert(source, from, destination, destinationFormat, pixelCount);
    }

    /// <summary>Converts pixels of 16-bit components, which are in the byte order of the machine, to <see cref="PixelFormat.Rgba32"/>.</summary>
    /// <param name="source">The interleaved components.</param>
    /// <param name="componentsPerPixel">The components of a pixel: those of the profile, or one more for a straight alpha.</param>
    /// <param name="destinationRgba">Receives the sRGB pixels with straight alpha. It must not overlap <paramref name="source"/>.</param>
    /// <param name="pixelCount">The number of pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pixelCount"/> is negative.</exception>
    /// <exception cref="ArgumentException"><paramref name="componentsPerPixel"/> does not fit the profile, or a span is too short.</exception>
    public void ConvertPixels16(ReadOnlySpan<ushort> source, int componentsPerPixel, Span<byte> destinationRgba, int pixelCount)
    {
        if (componentsPerPixel != ComponentCount && componentsPerPixel != ComponentCount + 1)
        {
            throw new ArgumentException("The components of a pixel must be those of the profile, or one more for alpha.", nameof(componentsPerPixel));
        }

        var from = new PixelLayout(ComponentCount, componentsPerPixel != ComponentCount, true, BitConverter.IsLittleEndian);
        Convert(MemoryMarshal.AsBytes(source), from, destinationRgba, PixelFormat.Rgba32, pixelCount);
    }

    /// <summary>
    /// Converts pixels in place. A gray profile also converts pixels whose red, green and blue are equal, which is how a decoder gives
    /// a gray file in an RGB format.
    /// </summary>
    /// <returns><see langword="false"/> when the format has no gray or RGB samples or does not fit the profile; the pixels are unchanged then.</returns>
    internal bool TryConvertInPlace(Span<byte> pixels, PixelFormat format, int pixelCount)
    {
        if (!TryGetLayout(format, out PixelLayout layout) || layout.Colors > 3 || layout.Colors < ComponentCount)
        {
            return false;
        }

        if (!IsIdentity)
        {
            Convert(pixels, layout, pixels, format, pixelCount);
        }

        return true;
    }

    private static IccTransform? Create(IccProfile profile, IccRenderingIntent intent)
    {
        // The media white of a display profile is that of the connection space (ICC.1:2022 section 9.2.36); older ones state the
        // unadapted white, to which the viewer is adapted.
        IccXyz? white = intent == IccRenderingIntent.IccAbsoluteColorimetric && profile.ComponentCount > 1 && profile.Class != IccProfileClass.Display
            ? profile.MediaWhitePoint
            : null;
        bool identity = white is null && (profile.IsSrgbEquivalent || SrgbDetector.IsSrgbGray(profile));
        if (!identity && LutTransform.TryCreate(profile, intent, white) is { } table)
        {
            return new IccTransform(null, table, table.ComponentCount, intent, false);
        }

        return MatrixTrcTransform.TryCreate(profile, white) is { } matrix ? new IccTransform(matrix, null, matrix.ComponentCount, intent, identity) : null;
    }

    private static bool TryGetLayout(PixelFormat format, out PixelLayout layout)
    {
        layout = format switch
        {
            PixelFormat.Gray8 => new PixelLayout(1, false, false),
            PixelFormat.Gray16 => new PixelLayout(1, false, true),
            PixelFormat.GrayAlpha16 => new PixelLayout(1, true, false),
            PixelFormat.Rgb24 => new PixelLayout(3, false, false),
            PixelFormat.Rgb48 => new PixelLayout(3, false, true),
            PixelFormat.Rgba32 => new PixelLayout(3, true, false),
            PixelFormat.Rgba64 => new PixelLayout(3, true, true),
            PixelFormat.Rgba32Premultiplied => new PixelLayout(3, true, false, Premultiplied: true),
            PixelFormat.Bgra32Premultiplied => new PixelLayout(3, true, false, Premultiplied: true, Bgr: true),
            PixelFormat.Cmyk32 => new PixelLayout(4, false, false),
            _ => default,
        };
        return layout.Colors != 0;
    }

    private void Convert(ReadOnlySpan<byte> source, PixelLayout from, Span<byte> destination, PixelFormat destinationFormat, int pixelCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(pixelCount);
        if (!TryGetLayout(destinationFormat, out PixelLayout to) || to.Colors > 3 || (to.Colors == 1 && ComponentCount != 1))
        {
            throw new ArgumentException("The destination format cannot hold the colours of the profile.", nameof(destinationFormat));
        }

        if (source.Length < (long)pixelCount * from.Bytes)
        {
            throw new ArgumentException("The source is shorter than the pixels.", nameof(source));
        }

        if (destination.Length < (long)pixelCount * to.Bytes)
        {
            throw new ArgumentException("The destination is shorter than the pixels.", nameof(destination));
        }

        Span<float> color = stackalloc float[IccLut.MaxChannels];
        color.Clear();
        Span<float> last = stackalloc float[IccLut.MaxChannels];
        last.Fill(-1f);
        (float R, float G, float B) lastResult = default;
        int components = ComponentCount;
        for (int i = 0; i < pixelCount; i++)
        {
            ReadOnlySpan<byte> pixel = source.Slice(i * from.Bytes, from.Bytes);
            float alpha = from.Alpha ? Read(pixel, from, from.Colors) : 1f;
            for (int c = 0; c < components; c++)
            {
                int sample = from.Bgr ? from.Colors - 1 - c : c;
                if (_transform is not null && !IsIdentity && !from.Wide && !from.Premultiplied)
                {
                    color[c] = _transform.Linear(c, pixel[sample]);
                    continue;
                }

                float value = Read(pixel, from, sample);
                if (from.Premultiplied)
                {
                    value = alpha > 0 ? Math.Min(value / alpha, 1f) : 0;
                }

                color[c] = IsIdentity || _transform is null ? value : _transform.Linear(c, value);
            }

            float r, g, b;
            if (IsIdentity)
            {
                (r, g, b) = components == 1 ? (color[0], color[0], color[0]) : (color[0], color[1], color[2]);
            }
            else if (_table is null)
            {
                (r, g, b) = _transform!.FromLinear(color[0], color[1], color[2]);
            }
            else
            {
                // Pixels often repeat, and a table costs more than the comparison.
                if (!color[..components].SequenceEqual(last[..components]))
                {
                    color[..components].CopyTo(last);
                    (r, g, b) = _table.ToLinear(color);
                    lastResult = (MatrixTrcTransform.Encode(r), MatrixTrcTransform.Encode(g), MatrixTrcTransform.Encode(b));
                }

                (r, g, b) = lastResult;
            }

            Span<byte> output = destination.Slice(i * to.Bytes, to.Bytes);
            float scale = to.Premultiplied ? alpha : 1f;
            if (to.Colors == 1)
            {
                Write(output, to, 0, r);
            }
            else
            {
                Write(output, to, to.Bgr ? 2 : 0, r * scale);
                Write(output, to, 1, g * scale);
                Write(output, to, to.Bgr ? 0 : 2, b * scale);
            }

            if (to.Alpha)
            {
                Write(output, to, to.Colors, alpha);
            }
        }
    }

    private static float Read(ReadOnlySpan<byte> pixel, PixelLayout layout, int sample)
    {
        if (!layout.Wide)
        {
            return pixel[sample] / 255f;
        }

        ReadOnlySpan<byte> at = pixel[(sample * 2)..];
        return (layout.LittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(at) : BinaryPrimitives.ReadUInt16BigEndian(at)) / 65535f;
    }

    private static void Write(Span<byte> pixel, PixelLayout layout, int sample, float value)
    {
        if (layout.Wide)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(pixel[(sample * 2)..], (ushort)((value * 65535f) + 0.5f));
        }
        else
        {
            pixel[sample] = (byte)((value * 255f) + 0.5f);
        }
    }

    private static float Clip(float value)
    {
        return value > 0 ? Math.Min(value, 1f) : 0;
    }

    private readonly record struct PixelLayout(int Colors, bool Alpha, bool Wide, bool LittleEndian = true, bool Premultiplied = false, bool Bgr = false)
    {
        internal int Bytes => (Colors + (Alpha ? 1 : 0)) * (Wide ? 2 : 1);
    }
}
