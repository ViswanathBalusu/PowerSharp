// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Reporting;
using FilePath = System.IO.Path;

namespace PowerSharp.Graphics.Testing.Parity;

/// <summary>A rasterizer under comparison.</summary>
public interface IParityBackend
{
    /// <summary>Gets the name for messages, with the RID when it is native code.</summary>
    string Name { get; }

    /// <summary>Renders a page.</summary>
    /// <param name="page">The page.</param>
    /// <param name="dpi">The resolution.</param>
    /// <returns>The surface, with its pixels as the rasterizer left them: premultiplied.</returns>
    RgbaImage Render(DisplayList page, float dpi);
}

/// <summary>The comparison of two backends on one page, island or resampled image.</summary>
/// <param name="Name">What was rendered.</param>
/// <param name="Scale">The scale, one of <see cref="ParityScales.All"/>.</param>
/// <param name="Metrics">The metrics, or <see langword="null"/> when the images have different sizes.</param>
/// <param name="RuleId">The rule that is broken, one of <see cref="HarnessRules.Parity"/>, or <see langword="null"/> when the backends agree.</param>
/// <param name="Message">What differs, or <see langword="null"/>.</param>
/// <param name="Command">The first command whose output differs, or <see langword="null"/> (FR-TST-262).</param>
public sealed record ParityResult(string Name, int Scale, ImageComparison? Metrics, string? RuleId, string? Message, DifferingCommand? Command = null)
{
    /// <summary>Gets a value that tells whether the backends agree within the tolerance.</summary>
    public bool Passed => RuleId is null;

    /// <inheritdoc/>
    public override string ToString()
    {
        string text = string.Create(CultureInfo.InvariantCulture, $"{Name} at {Scale}x: {Message ?? Metrics?.ToString()}");
        return Command is null ? text : text + Environment.NewLine + Command;
    }

    /// <summary>Gets the finding for the report.</summary>
    /// <param name="rid">The runtime identifier of the native build, which every report names.</param>
    /// <returns>The finding, or <see langword="null"/> when the backends agree.</returns>
    public HarnessFinding? ToFinding(string rid)
    {
        if (RuleId is null)
        {
            return null;
        }

        SortedDictionary<string, double> metrics = new(StringComparer.Ordinal) { ["scale"] = Scale };
        if (Metrics is not null)
        {
            metrics["ssim"] = Metrics.Ssim;
            metrics["shareAbove2"] = Metrics.Pixels.ShareAbove2;
            metrics["maxDifference"] = Metrics.Pixels.MaxChannelDifference;
        }

        return new HarnessFinding(RuleId, ToString(), "scenes", Name, Metrics: metrics, Details: new Dictionary<string, string> { ["rid"] = rid });
    }
}

/// <summary>
/// Compares two rasterizers by the criteria of spec 03 section 7 (T36.07.01, FR-TST-260): at least 99.9% of the pixels within 2/255 per channel, none above 16/255, and an
/// SSIM of at least 0.995.
/// </summary>
public static class ParityHarness
{
    /// <summary>The largest share of the pixels that may differ by more than 2/255.</summary>
    public const double MaxShareAbove2 = 0.001;

    /// <summary>The largest difference of any channel.</summary>
    public const int MaxDifference = 16;

    /// <summary>The lowest SSIM.</summary>
    public const double MinSsim = 0.995;

    /// <summary>Renders a page with both backends and compares the surfaces. When they differ, finds the command that does it.</summary>
    /// <param name="name">The name of the page.</param>
    /// <param name="page">The page.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="reference">The backend whose output is right, the managed one.</param>
    /// <param name="candidate">The other backend.</param>
    /// <param name="outputDirectory">The folder for the pictures of a failure, or <see langword="null"/>.</param>
    /// <returns>The result.</returns>
    public static ParityResult Compare(string name, DisplayList page, int scale, IParityBackend reference, IParityBackend candidate, string? outputDirectory = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(candidate);
        float dpi = ParityScales.Dpi(scale);
        RgbaImage expected = reference.Render(page, dpi);
        RgbaImage actual = candidate.Render(page, dpi);
        ParityResult result = CompareImages(name, scale, expected, actual);
        if (result.Passed)
        {
            return result;
        }

        if (outputDirectory is not null)
        {
            Directory.CreateDirectory(outputDirectory);
            RgbaImage[] pictures = result.Metrics is null ? [Straight(expected), Straight(actual)] : [Straight(expected), Straight(actual), Heatmap.Draw(expected, actual)];
            string file = string.Create(CultureInfo.InvariantCulture, $"{name.Replace('/', '_')}-{scale}x.png");
            File.WriteAllBytes(FilePath.Combine(outputDirectory, file), TestPng.Write(SideBySide.Compose(pictures)));
        }

        return result with { Command = CommandBisector.FindFirst(page, dpi, reference, candidate) };
    }

    /// <summary>Compares two surfaces, raster islands or resampled images.</summary>
    /// <param name="name">What they show.</param>
    /// <param name="scale">The scale.</param>
    /// <param name="expected">The premultiplied pixels of the reference.</param>
    /// <param name="actual">The premultiplied pixels of the other backend.</param>
    /// <returns>The result, without a command.</returns>
    public static ParityResult CompareImages(string name, int scale, RgbaImage expected, RgbaImage actual)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        if (expected.Width != actual.Width || expected.Height != actual.Height)
        {
            return new ParityResult(name, scale, null, "PSH-PA-002", $"The sizes differ: {expected.Width} x {expected.Height} and {actual.Width} x {actual.Height}.");
        }

        // The rule is about what the rasterizers write, so the channels are compared premultiplied; straight values of nearly transparent pixels would exaggerate the last bit.
        var pixels = PixelMetrics.Compute(expected, actual);
        double ssim = Ssim.Compute(AtLeastTheWindow(Straight(expected)), AtLeastTheWindow(Straight(actual)));
        ImageComparison metrics = new(ssim, pixels);
        string? rule = pixels.ShareAbove2 > MaxShareAbove2 ? "PSH-PA-001"
            : pixels.MaxChannelDifference > MaxDifference ? "PSH-PA-002"
            : ssim < MinSsim ? "PSH-PA-003"
            : null;
        return new ParityResult(name, scale, metrics, rule, rule is null ? null : metrics.ToString());
    }

    private static RgbaImage Straight(RgbaImage premultiplied)
    {
        return RgbaImage.FromPremultiplied(premultiplied.Width, premultiplied.Height, premultiplied.Pixels);
    }

    // An island can be smaller than the window of the SSIM. A transparent border on both sides makes it large enough.
    private static RgbaImage AtLeastTheWindow(RgbaImage image)
    {
        if (image.Width >= Ssim.WindowSize && image.Height >= Ssim.WindowSize)
        {
            return image;
        }

        RgbaImage larger = new(Math.Max(image.Width, Ssim.WindowSize), Math.Max(image.Height, Ssim.WindowSize));
        ReadOnlySpan<uint> source = MemoryMarshal.Cast<byte, uint>(image.Pixels);
        Span<uint> target = MemoryMarshal.Cast<byte, uint>(larger.Pixels.AsSpan());
        for (int y = 0; y < image.Height; y++)
        {
            source.Slice(y * image.Width, image.Width).CopyTo(target[(y * larger.Width)..]);
        }

        return larger;
    }
}
