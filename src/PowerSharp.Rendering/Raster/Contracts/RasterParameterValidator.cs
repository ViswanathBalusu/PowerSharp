// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Output;
using PowerSharp.Rendering.Raster.Output.Encoding;

namespace PowerSharp.Rendering.Raster.Contracts;

/// <summary>
/// Checks the raster options of an agent before anything is rendered (FR-RAS-401). Other than <see cref="RasterOptions.Validate"/>, which throws at the first problem, it finds all of them and says
/// what was expected.
/// </summary>
public static class RasterParameterValidator
{
    private const string SizeCode = "PSA2501";
    private const string PixelFormatCode = "PSA2502";
    private const string CompressionCode = "PSA2503";
    private const string BackgroundCode = "PSA2504";

    /// <summary>Checks options.</summary>
    /// <param name="options">The options, for example those of <see cref="RasterOptions.FromJson"/>.</param>
    /// <param name="pageSize">The size of the page in points.</param>
    /// <param name="strictPixelFormat">Whether a pixel format that the file format does not hold is an error; otherwise the export converts the pixels.</param>
    /// <param name="limits">The limits of the size, or <see langword="null"/> for <see cref="RasterLimits.Default"/>.</param>
    /// <returns>
    /// The errors, empty for options that can be used. <see cref="OpError.JsonPointer"/> is that of the member in the JSON of the options, for example <c>/width</c>: <c>PSA2501</c> for a size,
    /// scale or resolution that is out of range or gives too many pixels, <c>PSA2502</c> for the pixel format, <c>PSA2503</c> for the compression of TIFF, and <c>PSA2504</c> for the background colour.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A side of <paramref name="pageSize"/> is not positive and finite.</exception>
    public static IReadOnlyList<OpError> Validate(RasterOptions options, SizeF pageSize, bool strictPixelFormat = false, RasterLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!(pageSize.Width > 0 && pageSize.Height > 0 && double.IsFinite(pageSize.Width) && double.IsFinite(pageSize.Height)))
        {
            throw new ArgumentException("The page size must be positive and finite.", nameof(pageSize));
        }

        var errors = new List<OpError>();
        CheckSize(options, pageSize, limits ?? RasterLimits.Default, errors);
        CheckPixelFormat(options, strictPixelFormat, errors);
        CheckBackground(options, errors);
        return errors;
    }

    private static void CheckSize(RasterOptions options, SizeF pageSize, RasterLimits limits, List<OpError> errors)
    {
        int before = errors.Count;
        CheckSide(options.Width, "/width", limits, errors);
        CheckSide(options.Height, "/height", limits, errors);
        CheckSide(options.MaxLongEdge, "/maxLongEdge", limits, errors);
        CheckFactor(options.Scale, "/scale", errors);
        CheckFactor(options.Dpi, "/dpi", errors);
        if (errors.Count > before)
        {
            return;
        }

        (double width, double height) = RasterSizing.GetSides(pageSize.Width, pageSize.Height, options);
        width = Math.Max(1, Math.Round(width, MidpointRounding.AwayFromZero));
        height = Math.Max(1, Math.Round(height, MidpointRounding.AwayFromZero));
        if (Math.Max(width, height) > limits.MaxRenderDimension || width * height > limits.MaxRenderPixels)
        {
            string pointer = options.Width is not null ? "/width" : options.Height is not null ? "/height" : options.Scale is not null ? "/scale" : "/dpi";
            Add(
                errors,
                SizeCode,
                pointer,
                string.Create(CultureInfo.InvariantCulture, $"The page would get {width:0} by {height:0} pixels."),
                [string.Create(CultureInfo.InvariantCulture, $"at most {limits.MaxRenderDimension} pixels on a side and {limits.MaxRenderPixels} in all")],
                string.Create(CultureInfo.InvariantCulture, $"{width:0} x {height:0}"));
        }
    }

    private static void CheckSide(int? value, string pointer, RasterLimits limits, List<OpError> errors)
    {
        if (value is { } side && (side < 1 || side > limits.MaxRenderDimension))
        {
            string found = side.ToString(CultureInfo.InvariantCulture);
            Add(errors, SizeCode, pointer, null, [string.Create(CultureInfo.InvariantCulture, $"1 to {limits.MaxRenderDimension}")], found);
        }
    }

    private static void CheckFactor(float? value, string pointer, List<OpError> errors)
    {
        if (value is { } factor && !(factor > 0 && float.IsFinite(factor)))
        {
            Add(errors, SizeCode, pointer, null, ["a finite number above 0"], factor.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void CheckPixelFormat(RasterOptions options, bool isStrict, List<OpError> errors)
    {
        if (isStrict && !IsHeld(options.Format, options.PixelFormat))
        {
            var held = new List<string>();
            foreach (RasterPixelFormat candidate in Enum.GetValues<RasterPixelFormat>())
            {
                if (IsHeld(options.Format, candidate))
                {
                    held.Add(Name(candidate));
                }
            }

            Add(errors, PixelFormatCode, "/pixelFormat", $"The format is {Name(options.Format)}.", held, Name(options.PixelFormat));
        }

        if (options.TiffCompression == TiffOutputCompression.Default)
        {
            return;
        }

        if (options.Format != RasterFormat.Tiff)
        {
            Add(errors, CompressionCode, "/tiffCompression", $"Only TIFF has a compression, and the format is {Name(options.Format)}.", [Name(TiffOutputCompression.Default)], Name(options.TiffCompression));
        }
        else if (isStrict && options.PixelFormat != RasterPixelFormat.Indexed1
            && options.TiffCompression is TiffOutputCompression.CcittRle or TiffOutputCompression.CcittGroup3 or TiffOutputCompression.CcittGroup4)
        {
            Add(
                errors,
                CompressionCode,
                "/tiffCompression",
                $"This compression needs the pixel format {Name(RasterPixelFormat.Indexed1)}, and it is {Name(options.PixelFormat)}.",
                [Name(TiffOutputCompression.Default), Name(TiffOutputCompression.None), Name(TiffOutputCompression.PackBits), Name(TiffOutputCompression.Lzw), Name(TiffOutputCompression.Deflate)],
                Name(options.TiffCompression));
        }
    }

    // The transparency only decides what replaces a format that WebP does not hold.
    private static bool IsHeld(RasterFormat format, RasterPixelFormat pixels)
    {
        return PixelFormatCompatibility.Resolve(format, pixels, transparency: true) == pixels;
    }

    private static void CheckBackground(RasterOptions options, List<OpError> errors)
    {
        if (options.BackgroundColor is not { } color)
        {
            if (options.Background == RasterBackground.Color)
            {
                Add(errors, BackgroundCode, "/backgroundColor", "The background is a color, and none is given.", ["a color with r, g and b from 0 to 1"], null);
            }

            return;
        }

        CheckComponent(color.R, "/backgroundColor/r", errors);
        CheckComponent(color.G, "/backgroundColor/g", errors);
        CheckComponent(color.B, "/backgroundColor/b", errors);
        CheckComponent(color.A, "/backgroundColor/a", errors);
    }

    private static void CheckComponent(float value, string pointer, List<OpError> errors)
    {
        // Written so that NaN fails.
        if (!(value >= 0 && value <= 1))
        {
            Add(errors, BackgroundCode, pointer, null, ["0 to 1"], value.ToString(CultureInfo.InvariantCulture));
        }
    }

    private static void Add(List<OpError> errors, string code, string pointer, string? detail, IReadOnlyList<string> expected, string? found)
    {
        errors.Add(new OpError(code, null, null, pointer, PsaCodes.Format(code, detail), null, expected, found, null));
    }

    // The spelling of the JSON.
    private static string Name<T>(T value)
        where T : struct, Enum
    {
        return System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
    }
}
