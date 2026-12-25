// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Testing.Imaging;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// The pages of an export in one viewer against the managed rasterizer (RR-PDF-001, RR-XPS-001): the scores of the pages, the rules for their median and fifth percentile, a table of all
/// pages and a picture of each page that is below the fifth percentile the rule asks for.
/// </summary>
public sealed class ViewerReport
{
    private readonly string _title;
    private readonly string _folder;
    private readonly List<(string Page, double Ssim)> _scores = [];
    private readonly List<(string Page, string Note)> _notes = [];

    /// <summary>Initializes an empty report.</summary>
    /// <param name="title">What is compared.</param>
    /// <param name="folder">The folder of <c>ssim.md</c> and the pictures, which is made when it is not there.</param>
    public ViewerReport(string title, string folder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(folder);
        _title = title;
        _folder = Directory.CreateDirectory(folder).FullName;
    }

    /// <summary>Gets the thresholds of RR-PDF-001 and RR-XPS-001: a median of 0.98 and a fifth percentile of 0.95.</summary>
    public static Thresholds Limits { get; } = new() { TruthMedian = 0.98, TruthFifthPercentile = 0.95 };

    /// <summary>Gets the scores, in the order in which the pages were compared.</summary>
    public IReadOnlyList<(string Page, double Ssim)> Scores => _scores;

    /// <summary>Compares a page. A viewer may round a page that is no whole number of pixels to the other side, so one column and one row may differ.</summary>
    /// <param name="page">The name of the page.</param>
    /// <param name="expected">The page of the managed rasterizer.</param>
    /// <param name="actual">The page of the viewer.</param>
    /// <returns>The structural similarity.</returns>
    /// <exception cref="AssertFailedException">The sizes differ by more than one pixel.</exception>
    public double Compare(string page, RgbaImage expected, RgbaImage actual)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        Assert.IsTrue(
            Math.Abs(expected.Width - actual.Width) <= 1 && Math.Abs(expected.Height - actual.Height) <= 1,
            $"{page}: {expected.Width} x {expected.Height} pixels expected, {actual.Width} x {actual.Height} drawn.");
        int width = Math.Min(expected.Width, actual.Width);
        int height = Math.Min(expected.Height, actual.Height);
        RgbaImage left = expected.Crop(0, 0, width, height);
        RgbaImage right = actual.Crop(0, 0, width, height);
        double ssim = ImageComparer.Compare(left, right).Ssim;
        _scores.Add((page, ssim));
        if (ssim < Limits.TruthFifthPercentile)
        {
            File.WriteAllBytes(System.IO.Path.Combine(_folder, FileName(page)), TestPng.Write(SideBySide.Compose(left, right, Heatmap.Draw(left, right))));
        }

        return ssim;
    }

    /// <summary>Adds a note to a page, such as another resolution and why.</summary>
    /// <param name="page">The name of the page.</param>
    /// <param name="note">The note.</param>
    public void Note(string page, string note)
    {
        _notes.Add((page, note));
    }

    /// <summary>Writes <c>ssim.md</c>.</summary>
    /// <returns>Its text.</returns>
    public string Write()
    {
        CultureInfo invariant = CultureInfo.InvariantCulture;
        var text = new StringBuilder();
        _ = text.Append(invariant, $"# {_title}\n\n");
        if (_scores.Count != 0)
        {
            _ = text.Append(invariant, $"{_scores.Count} pages, median {Median():F4}, fifth percentile {FifthPercentile():F4}.\n\n| Page | SSIM |\n|---|---|\n");
            foreach ((string page, double ssim) in _scores.OrderBy(static score => score.Ssim))
            {
                _ = text.Append(invariant, $"| {page} | {ssim:F4} |\n");
            }
        }

        if (_notes.Count != 0)
        {
            _ = text.Append("\n| Page | Note |\n|---|---|\n");
            foreach ((string page, string note) in _notes)
            {
                _ = text.Append(invariant, $"| {page} | {note} |\n");
            }
        }

        File.WriteAllText(System.IO.Path.Combine(_folder, "ssim.md"), text.ToString());
        return text.ToString();
    }

    /// <summary>Fails the test when no page was compared or the pages miss <see cref="Limits"/>.</summary>
    /// <exception cref="AssertFailedException">A rule does not hold.</exception>
    public void AssertLimits()
    {
        Assert.IsNotEmpty(_scores, _title + ": no page was compared.");
        double median = Median();
        double fifth = FifthPercentile();
        Assert.IsTrue(
            median >= Limits.TruthMedian && fifth >= Limits.TruthFifthPercentile,
            string.Create(CultureInfo.InvariantCulture, $"{_title}: median {median:F4} (at least {Limits.TruthMedian}), fifth percentile {fifth:F4} (at least {Limits.TruthFifthPercentile}). See {_folder}."));
    }

    private static string FileName(string page)
    {
        return string.Concat(page.Select(static c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' ? c : '_')) + ".png";
    }

    private double Median()
    {
        return Thresholds.Median(_scores.Select(static score => score.Ssim));
    }

    private double FifthPercentile()
    {
        return Thresholds.FifthPercentile(_scores.Select(static score => score.Ssim));
    }
}
