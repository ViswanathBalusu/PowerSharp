// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rehearsal;
using PowerSharp.Reporting;

namespace PowerSharp.AgentInterface.Contracts;

/// <summary>The times of a slide or of the whole talk in seconds: the parts and their sum.</summary>
internal abstract class RehearsalTimesContract
{
    public required double TotalSeconds { get; init; }

    public required double SpeakingSeconds { get; init; }

    public required double TransitionSeconds { get; init; }

    public required double AnimationSeconds { get; init; }

    public required double MediaSeconds { get; init; }

    // Milliseconds are more than an estimate has to say, and keep the numbers short.
    protected static double Seconds(TimeSpan time)
    {
        return Math.Round(time.TotalSeconds, 3, MidpointRounding.AwayFromZero);
    }
}

/// <summary>The JSON that <see cref="Tools.EstimateRehearsalTool"/> answers (spec 40 FR-ENH-280, FR-ENH-281). Its schema is published as <c>rehearsal-report</c>.</summary>
internal sealed class RehearsalReportContract : RehearsalTimesContract
{
    /// <summary>The name of the schema document.</summary>
    internal const string SchemaName = "rehearsal-report";

    public required double WordsPerMinute { get; init; }

    public required int HiddenSlides { get; init; }

    public required int UnknownMedia { get; init; }

    public required IReadOnlyList<RehearsalSlideContract> Slides { get; init; }

    public required IReadOnlyList<RehearsalFindingContract> Findings { get; init; }

    /// <summary>Estimates a deck. A hidden slide is listed with its times, which do not count for the talk.</summary>
    internal static RehearsalReportContract From(Presentation presentation, RehearsalOptions options)
    {
        (Slide Slide, SlideTimeEstimate Time)[] estimates = [.. presentation.Slides.Select(slide => (slide, SlideTimeEstimator.Estimate(slide, options)))];
        SlideTimeEstimate[] shown = [.. estimates.Where(static estimate => !estimate.Slide.Hidden).Select(static estimate => estimate.Time)];
        return new RehearsalReportContract
        {
            WordsPerMinute = options.WordsPerMinute,
            TotalSeconds = Sum(static time => time.Total),
            SpeakingSeconds = Sum(static time => time.SpeakingTime),
            TransitionSeconds = Sum(static time => time.TransitionTime),
            AnimationSeconds = Sum(static time => time.AnimationTime),
            MediaSeconds = Sum(static time => time.MediaTime),
            HiddenSlides = estimates.Length - shown.Length,
            UnknownMedia = shown.Sum(static time => time.Media.Count(static media => media.Duration is null)),
            Slides = [.. estimates.Select(static (estimate, index) => RehearsalSlideContract.From(estimate.Slide, estimate.Time, index + 1))],
            Findings = [.. NotesReadability.Check(presentation, options).Select(RehearsalFindingContract.From)],
        };

        double Sum(Func<SlideTimeEstimate, TimeSpan> part)
        {
            return Seconds(shown.Aggregate(TimeSpan.Zero, (sum, time) => sum + part(time)));
        }
    }

    /// <summary>Writes a report as compact JSON.</summary>
    internal static string ToJson(RehearsalReportContract report)
    {
        return JsonSerializer.Serialize(report, RehearsalReportJsonContext.Default.RehearsalReportContract);
    }

    /// <summary>Adds the descriptions of the schema.</summary>
    internal static SchemaConstraints AddTo(SchemaConstraints constraints)
    {
        return constraints.Combine(SchemaConstraints.Create(
            null,
            [
                Describe<RehearsalReportContract>("wordsPerMinute", "How many words the estimate takes for a minute of speech."),
                Describe<RehearsalTimesContract>("totalSeconds", "The sum of the parts. That of the talk counts all slides that are not hidden."),
                Describe<RehearsalReportContract>("hiddenSlides", "How many slides are hidden. They are in the list, but not in the sums."),
                Describe<RehearsalReportContract>("unknownMedia", "How many media of the slides that are shown have no known length. They count as nothing, so the talk is longer than the estimate."),
                Describe<RehearsalReportContract>("findings", "What the notes are like to read out, for each slide whose notes have words."),
                Describe<RehearsalSlideContract>("ref", "The slide."),
                Describe<RehearsalSlideContract>("number", "The place of the slide in the deck, from 1."),
                Describe<RehearsalSlideContract>("hidden", "true when the slide is hidden, and so not in the sums."),
                Describe<RehearsalTimesContract>("mediaSeconds", "What media play longer than the effects of their slide."),
                Describe<RehearsalSlideContract>("media", "The media that the slide starts itself, with their length when it is known."),
                Describe<RehearsalFindingContract>("ref", "The notes."),
                Describe<RehearsalFindingContract>("message", "The numbers in words, with advice when a limit is passed."),
            ]));
    }

    private static SchemaConstraint Describe<T>(string property, string description)
    {
        return new SchemaConstraint(typeof(T), property, "{ \"description\": \"" + description + "\" }");
    }
}

/// <summary>The times of a slide.</summary>
internal sealed class RehearsalSlideContract : RehearsalTimesContract
{
    public required string Ref { get; init; }

    public required int Number { get; init; }

    public bool? Hidden { get; init; }

    public IReadOnlyList<RehearsalMediaContract>? Media { get; init; }

    internal static RehearsalSlideContract From(Slide slide, SlideTimeEstimate time, int number)
    {
        return new RehearsalSlideContract
        {
            Ref = time.Ref.ToString(),
            Number = number,
            Hidden = slide.Hidden ? true : null,
            TotalSeconds = Seconds(time.Total),
            SpeakingSeconds = Seconds(time.SpeakingTime),
            TransitionSeconds = Seconds(time.TransitionTime),
            AnimationSeconds = Seconds(time.AnimationTime),
            MediaSeconds = Seconds(time.MediaTime),
            Media = time.Media.Count == 0
                ? null
                : [.. time.Media.Select(static media => new RehearsalMediaContract { Ref = media.Ref.ToString(), Seconds = media.Duration is { } duration ? Seconds(duration) : null })],
        };
    }
}

/// <summary>A sound or a video that a slide starts.</summary>
internal sealed class RehearsalMediaContract
{
    public required string Ref { get; init; }

    public double? Seconds { get; init; }
}

/// <summary>What the notes of a slide are like to read out.</summary>
internal sealed class RehearsalFindingContract
{
    public required string Rule { get; init; }

    public required string Severity { get; init; }

    public required string Ref { get; init; }

    public required string Message { get; init; }

    public required double Words { get; init; }

    public required double Sentences { get; init; }

    public required double AverageSentenceWords { get; init; }

    public required double LongestSentenceWords { get; init; }

    internal static RehearsalFindingContract From(Finding finding)
    {
        return new RehearsalFindingContract
        {
            Rule = finding.RuleId,
            Severity = "info",
            Ref = finding.Refs[0].ToString(),
            Message = finding.Message,
            Words = Value("words"),
            Sentences = Value("sentences"),
            AverageSentenceWords = Value("averageSentenceWords"),
            LongestSentenceWords = Value("longestSentenceWords"),
        };

        double Value(string name)
        {
            return finding.Properties.First(value => value.Name == name).Number!.Value;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(RehearsalReportContract))]
internal sealed partial class RehearsalReportJsonContext : JsonSerializerContext;
