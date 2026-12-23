// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using PowerSharp.Rendering.Tests.Visual;
using PowerSharp.Testing.Imaging;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Tests.Charts.Visual;

/// <summary>One chart of the visual corpus: a slide of a deck of <c>corpus/charts/manifest.json</c>.</summary>
internal sealed record ChartCorpusSlide(string Deck, int Slide, string Type, string Kind, string Variant)
{
    public override string ToString()
    {
        return $"{Deck} {Slide} {Type} {Variant}";
    }
}

/// <summary>What a kind of chart, or one slide, reaches when it is not what the spec asks for, and why.</summary>
internal sealed record ChartCorpusException(string Subject, double Median, string Reason);

/// <summary>The visual corpus of charts (T17.27.01). Its decks and renders are in the corpus store with the tags <c>feature:&lt;deck&gt;</c> and <c>feature:&lt;deck&gt;-reference</c>.</summary>
internal static class ChartCorpus
{
    /// <summary>The decks with one slide for each preset.</summary>
    public static readonly string[] PresetDecks = ["charts-default", "charts-labels", "charts-axes"];

    // The frame of every chart: 60, 30, 840 x 480 points.
    private const int Left = 80;
    private const int Top = 40;
    private const int Width = 1120;
    private const int Height = 640;

    private static readonly Lazy<ChartCorpusSlide[]> s_slides = new(static () => JsonSerializer.Deserialize<Manifest>(Read("manifest.json"), JsonSerializerOptions.Web)!.Slides);
    private static readonly Lazy<Dictionary<string, Dictionary<int, JsonElement>>> s_boxes = new(static () => JsonSerializer.Deserialize<JsonElement>(Read("reference-boxes.json"))
        .GetProperty("decks").EnumerateObject().ToDictionary(static deck => deck.Name, static deck => deck.Value.EnumerateArray().ToDictionary(static item => item.GetProperty("slide").GetInt32())));

    private static readonly Lazy<ThresholdFile> s_thresholds = new(static () => JsonSerializer.Deserialize<ThresholdFile>(
        File.ReadAllText(Path.Combine(Root, "tests", "PowerSharp.Rendering.Tests", "Charts", "Visual", "thresholds.json")), JsonSerializerOptions.Web)!);

    /// <summary>Gets the charts that have a picture of PowerPoint; region maps have none, because PowerPoint asks a map service for them.</summary>
    public static IEnumerable<ChartCorpusSlide> Slides => s_slides.Value.Where(static slide => slide.Type != "RegionMap");

    public static ThresholdFile Thresholds => s_thresholds.Value;

    private static string Root => ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory);

    /// <summary>The boxes that PowerPoint's object model reports.</summary>
    public static JsonElement Boxes(ChartCorpusSlide slide)
    {
        return s_boxes.Value[slide.Deck][slide.Slide];
    }

    /// <summary>Compares our pictures of charts with PowerPoint's, inside the frames of the charts.</summary>
    public static (ChartCorpusSlide Slide, double Ssim)[] Compare(IEnumerable<ChartCorpusSlide> slides)
    {
        List<(ChartCorpusSlide, double)> scores = [];
        foreach (IGrouping<string, ChartCorpusSlide> group in slides.GroupBy(static slide => slide.Deck))
        {
            using Presentation deck = PowerPointRenders.Deck(group.Key);
            scores.AddRange(group.Select(slide => (slide, Ssim.Compute(Crop(PowerPointRenders.Reference(slide.Deck, slide.Slide)), Crop(PowerPointRenders.Render(deck.Slides[slide.Slide - 1]))))));
        }

        return [.. scores];
    }

    public static RgbaImage Crop(RgbaImage image)
    {
        var crop = new RgbaImage(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            image.Pixels.AsSpan(4 * ((image.Width * (y + Top)) + Left), 4 * Width).CopyTo(crop.Pixels.AsSpan(4 * Width * y));
        }

        return crop;
    }

    private static string Read(string name)
    {
        return File.ReadAllText(Path.Combine(Root, "corpus", "charts", name));
    }

    internal sealed record ThresholdFile(double Median, ChartCorpusException[] Kinds, ChartCorpusException[] Views, BoxException[] Boxes);

    internal sealed record BoxException(string Deck, int Slide, string Reason);

    private sealed record Manifest(ChartCorpusSlide[] Slides);
}
