// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Imaging;

/// <summary>
/// What a decoder does with the ICC profile of a file (spec 14 FR-IMG-616, FR-IMG-617): it converts the decoded pixels to sRGB with
/// <see cref="ColorConversion.ToSrgb"/>, attaches the profile with <see cref="ColorConversion.KeepProfile"/>, and ignores a profile that
/// is damaged, not supported or for another colour space, with PS1407.
/// </summary>
internal static class DecoderColorManagement
{
    /// <summary>Applies the profile of a file to its decoded image.</summary>
    /// <param name="image">The image, whose pixels are as the file stores them.</param>
    /// <param name="profile">The bytes of the profile; empty when the file has none.</param>
    /// <param name="fileSpace">The colour space of the file, which can be another than that of the pixels: gray, RGB or CMYK.</param>
    /// <param name="request">The request of the decode.</param>
    /// <param name="location">The location of the diagnostic.</param>
    internal static void Apply(RasterImage image, ReadOnlyMemory<byte> profile, IccColorSpace fileSpace, DecodeRequest request, DiagnosticLocation location)
    {
        ColorConversion conversion = request.Options.Color;
        if (profile.IsEmpty || conversion == ColorConversion.None)
        {
            return;
        }

        bool applied = IccProfile.TryParse(profile.Span, out IccProfile? parsed, out _)
            && (conversion == ColorConversion.KeepProfile ? TryAttach(image, parsed) : parsed.ColorSpace == fileSpace && TryConvert(image, parsed, request));
        if (!applied)
        {
            request.Reporter.Report(DiagnosticDescriptors.IccProfileIgnored, location, deduplicationKey: "icc");
        }
    }

    /// <summary>
    /// Returns the transform with which a decoder converts the inks of a CMYK file to sRGB instead of the naive formula (FR-IMG-257), or <see langword="null"/> when no conversion is
    /// asked for, or the profile is not a CMYK one that can be used; <see cref="Apply"/> reports that.
    /// </summary>
    /// <param name="profile">The bytes of the profile; empty when the file has none.</param>
    /// <param name="request">The request of the decode.</param>
    /// <returns>The transform or <see langword="null"/>.</returns>
    internal static IccTransform? ChooseInks(ReadOnlyMemory<byte> profile, DecodeRequest request)
    {
        return !profile.IsEmpty
            && request.Options.Color == ColorConversion.ToSrgb
            && IccProfile.TryParse(profile.Span, out IccProfile? parsed, out _)
            && parsed.ColorSpace == IccColorSpace.Cmyk
            && IccTransform.TryToSrgb(parsed, null, out IccTransform? transform)
            ? transform
            : null;
    }

    private static bool TryAttach(RasterImage image, IccProfile profile)
    {
        IccColorSpace pixels = image.PixelFormat switch
        {
            PixelFormat.Gray8 or PixelFormat.Gray16 or PixelFormat.GrayAlpha16 => IccColorSpace.Gray,
            PixelFormat.Cmyk32 => IccColorSpace.Cmyk,
            _ => IccColorSpace.Rgb,
        };
        if (profile.ColorSpace != pixels)
        {
            return false;
        }

        image.SetProfile(profile);
        return true;
    }

    private static bool TryConvert(RasterImage image, IccProfile profile, DecodeRequest request)
    {
        if (!IccTransform.TryToSrgb(profile, null, out IccTransform? transform))
        {
            return false;
        }

        if (transform.IsIdentity)
        {
            return true;
        }

        for (int y = 0; y < image.Height; y++)
        {
            request.CancellationToken.ThrowIfCancellationRequested();
            if (!transform.TryConvertInPlace(image.GetRowSpan(y), image.PixelFormat, image.Width))
            {
                return false;
            }
        }

        return true;
    }
}
