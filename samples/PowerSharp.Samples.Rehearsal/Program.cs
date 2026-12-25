// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Estimates how long the talk for a deck takes, and finds notes that are hard to read aloud.

using System.Globalization;
using PowerSharp;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Rehearsal;
using PowerSharp.Reporting;

using var deck = Presentation.Create();
string[] notes =
[
    "Welcome. Today we look at three goals for the year.",
    "The first goal is growth, which we want to reach by opening two offices and by hiring people who know the local markets well and by changing how we price our services for them.",
];
foreach (string text in notes)
{
    deck.Slides.Add(deck.Layouts[0]).EnsureNotes().Text = text;
}

var options = new RehearsalOptions { WordsPerMinute = 100 };
TimeSpan total = TimeSpan.Zero;
foreach (Slide slide in deck.Slides)
{
    SlideTimeEstimate estimate = SlideTimeEstimator.Estimate(slide, options);
    total += estimate.Total;
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"slide {slide.Number}: {estimate.Total.TotalSeconds:0} seconds"));
}

Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"talk: {total.TotalSeconds:0} seconds"));

foreach (Finding finding in NotesReadability.Check(deck, options))
{
    Console.WriteLine($"{finding.RuleId}: {finding.Message}");
}

// The report that an agent gets, as JSON.
EstimateRehearsalResult result = EstimateRehearsalTool.Run(deck, wordsPerMinute: 100);
Console.WriteLine($"tool: error {result.ErrorCode ?? "none"}, report {(result.Report is null ? "missing" : "given")}");
