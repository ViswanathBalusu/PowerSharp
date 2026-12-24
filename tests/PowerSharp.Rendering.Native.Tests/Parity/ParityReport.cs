// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Graphics.Testing.Parity;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Rendering.Native.Tests.Parity;

/// <summary>A pixel of a page, counted from 0.</summary>
internal sealed record ParityPixel(int X, int Y);

/// <summary>The comparison of one page in a <see cref="ParityReport"/>.</summary>
/// <param name="Corpus">Where the page is from: <c>scene:&lt;name&gt;</c>, or the tag of a deck of the corpus store.</param>
/// <param name="Page">The index of the page, from 0.</param>
/// <param name="Dpi">The resolution.</param>
/// <param name="ShareWithin2">The share of the pixels, 0 to 1, whose channels are all within 2/255.</param>
/// <param name="MaxDifference">The largest difference of a channel; 255 when the sizes differ.</param>
/// <param name="Ssim">The structural similarity; 0 when the sizes differ.</param>
/// <param name="FirstDifference">The first pixel that differs at all, row by row; <see langword="null"/> when none does.</param>
/// <param name="Passed">Whether the page is within the tolerance of spec 03 section 7.</param>
/// <param name="Message">What is wrong with a page that is not.</param>
internal sealed record ParityEntry(string Corpus, int Page, int Dpi, double ShareWithin2, int MaxDifference, double Ssim, ParityPixel? FirstDifference, bool Passed, string? Message);

/// <summary>
/// The report of a parity run (T26.13.03, RR-NAT-002, TR-NAT-004): <c>parity-report.json</c>, whose schema is parity-report.schema.json, <c>parity-report.md</c> with the
/// pages of the lowest SSIM first, and an amplified difference image for each page that fails.
/// </summary>
internal sealed class ParityReport(string rid, string commit)
{
    /// <summary>The factor of the difference images: the smallest difference that breaks the tolerance is easy to see.</summary>
    public const int Amplification = 16;

    // More rows than a summary of a pull request can show.
    private const int LargestSummary = 200;

    private static readonly JsonSerializerOptions s_json = new(JsonSerializerDefaults.Web) { WriteIndented = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

    private readonly List<ParityEntry> _pages = [];
    private readonly List<(string File, RgbaImage Image)> _images = [];

    /// <summary>Gets the pages in the order in which they were compared.</summary>
    public IReadOnlyList<ParityEntry> Pages => _pages;

    /// <summary>Creates a report for this process and the commit that the workflow or the build names.</summary>
    /// <returns>The empty report.</returns>
    public static ParityReport ForThisRun()
    {
        string? version = typeof(NativeRenderCore).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        string? built = version?.Contains('+', StringComparison.Ordinal) == true ? version[(version.IndexOf('+', StringComparison.Ordinal) + 1)..] : null;
        return new ParityReport(RuntimeInformation.RuntimeIdentifier, Environment.GetEnvironmentVariable("GITHUB_SHA") ?? built ?? "unknown");
    }

    /// <summary>Compares a page and adds it.</summary>
    /// <param name="corpus">Where the page is from.</param>
    /// <param name="page">The index of the page.</param>
    /// <param name="dpi">The resolution.</param>
    /// <param name="expected">The premultiplied pixels of the managed rasterizer.</param>
    /// <param name="actual">The premultiplied pixels of the core.</param>
    /// <returns>The entry.</returns>
    public ParityEntry Add(string corpus, int page, int dpi, RgbaImage expected, RgbaImage actual)
    {
        ParityResult result = ParityHarness.CompareImages(corpus, 1, expected, actual);
        var entry = new ParityEntry(
            corpus,
            page,
            dpi,
            result.Metrics is null ? 0 : 1 - result.Metrics.Pixels.ShareAbove2,
            result.Metrics?.Pixels.MaxChannelDifference ?? byte.MaxValue,
            result.Metrics?.Ssim ?? 0,
            result.Metrics is null ? new ParityPixel(0, 0) : FirstDifference(expected, actual),
            result.Passed,
            result.Message);
        _pages.Add(entry);
        if (!result.Passed && result.Metrics is not null)
        {
            _images.Add((FileName(entry), Amplify(expected, actual)));
        }

        return entry;
    }

    /// <summary>Gets the JSON text.</summary>
    /// <returns>The text.</returns>
    public string ToJson()
    {
        var file = new ReportFile(1, rid, commit, [.. _pages]);
        return JsonSerializer.Serialize(file, s_json).ReplaceLineEndings("\n") + "\n";
    }

    /// <summary>Gets the Markdown summary, with the lowest SSIM first and pages of the same SSIM in the order of their names.</summary>
    /// <returns>The text.</returns>
    public string ToMarkdown()
    {
        int failed = _pages.Count(static page => !page.Passed);
        var text = new StringBuilder();
        _ = text.Append(CultureInfo.InvariantCulture, $"# Native parity on {rid}\n\nCommit {commit}: {_pages.Count - failed} of {_pages.Count} pages passed, {failed} failed.\n\n");
        _ = text.Append("| Page | DPI | SSIM | Within 2/255 | Largest difference | First difference | Result |\n|---|---:|---:|---:|---:|---|---|\n");
        ParityEntry[] sorted =
        [
            .. _pages.OrderBy(static page => page.Ssim)
                .ThenBy(static page => page.Passed)
                .ThenBy(static page => page.Corpus, StringComparer.Ordinal)
                .ThenBy(static page => page.Page)
                .ThenBy(static page => page.Dpi),
        ];
        foreach (ParityEntry page in sorted.Take(LargestSummary))
        {
            string first = page.FirstDifference is { } pixel ? string.Create(CultureInfo.InvariantCulture, $"({pixel.X}, {pixel.Y})") : "none";
            _ = text.Append(
                CultureInfo.InvariantCulture,
                $"| {page.Corpus} {page.Page} | {page.Dpi} | {page.Ssim:F5} | {100 * page.ShareWithin2:F3} % | {page.MaxDifference} | {first} | {(page.Passed ? "pass" : "**fail**")} |\n");
        }

        if (sorted.Length > LargestSummary)
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"\n{sorted.Length - LargestSummary} more pages are in parity-report.json.\n");
        }

        return text.ToString();
    }

    /// <summary>Writes the files.</summary>
    /// <param name="folder">The folder, which is made when it is missing.</param>
    /// <returns>The paths.</returns>
    public IReadOnlyList<string> Write(string folder)
    {
        Directory.CreateDirectory(folder);
        List<string> files = [Path.Combine(folder, "parity-report.json"), Path.Combine(folder, "parity-report.md")];
        File.WriteAllText(files[0], ToJson());
        File.WriteAllText(files[1], ToMarkdown());
        foreach ((string file, RgbaImage image) in _images)
        {
            string path = Path.Combine(folder, file);
            File.WriteAllBytes(path, TestPng.Write(image));
            files.Add(path);
        }

        return files;
    }

    /// <summary>Gives each channel its difference times <see cref="Amplification"/>, opaque.</summary>
    /// <param name="expected">The first picture.</param>
    /// <param name="actual">The other one, of the same size.</param>
    /// <returns>The picture. A difference of the alpha channel alone is gray.</returns>
    public static RgbaImage Amplify(RgbaImage expected, RgbaImage actual)
    {
        var image = new RgbaImage(expected.Width, expected.Height);
        for (int i = 0; i < image.Pixels.Length; i += 4)
        {
            int alpha = Math.Abs(expected.Pixels[i + 3] - actual.Pixels[i + 3]);
            for (int channel = i; channel < i + 3; channel++)
            {
                int difference = Math.Max(Math.Abs(expected.Pixels[channel] - actual.Pixels[channel]), alpha);
                image.Pixels[channel] = (byte)Math.Min(difference * Amplification, byte.MaxValue);
            }

            image.Pixels[i + 3] = byte.MaxValue;
        }

        return image;
    }

    private static ParityPixel? FirstDifference(RgbaImage expected, RgbaImage actual)
    {
        int same = expected.Pixels.AsSpan().CommonPrefixLength(actual.Pixels);
        return same == expected.Pixels.Length ? null : new ParityPixel(same / 4 % expected.Width, same / 4 / expected.Width);
    }

    private static string FileName(ParityEntry entry)
    {
        string name = string.Concat(entry.Corpus.Select(static letter => char.IsAsciiLetterOrDigit(letter) || letter == '-' ? letter : '_'));
        return string.Create(CultureInfo.InvariantCulture, $"{name}-{entry.Page}-{entry.Dpi}-difference.png");
    }

    private sealed record ReportFile(int Version, string Rid, string Commit, ParityEntry[] Pages);
}
