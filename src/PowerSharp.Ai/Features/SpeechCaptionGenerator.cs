// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.AI;
using PowerSharp.Media;

namespace PowerSharp.Ai;

/// <summary>
/// Makes captions with a speech-to-text client of the caller (spec 39 FR-AIS-212, T39.10.04). Give it to <see cref="CaptionTrackCollection.GenerateAsync"/>. The client gets the media of the
/// video as it is, so it has to accept its format, and it has to say when each piece of text is spoken.
/// </summary>
/// <remarks>This type is experimental as long as <see cref="ISpeechToTextClient"/> is: when that changes, this one follows also in a minor version.</remarks>
/// <param name="client">The client, which is not disposed, or <see langword="null"/> when the program has none; making captions then fails.</param>
/// <param name="options">The settings that every call starts from, such as the model, or <see langword="null"/>. The object itself is not changed.</param>
/// <example>
/// <code>
/// await video.Captions.GenerateAsync(new SpeechCaptionGenerator(client), new CaptionGenerationRequest { Label = "English", Language = "en-US" });
/// </code>
/// </example>
[Experimental("PSEXP001")]
public sealed class SpeechCaptionGenerator(ISpeechToTextClient? client, SpeechToTextOptions? options = null) : ICaptionGenerator
{
    internal const string Feature = "captions";

    /// <summary>Has the client transcribe a media stream.</summary>
    /// <param name="media">The media, to be read from its start.</param>
    /// <param name="contentType">The content type of the media. The client finds out the format itself.</param>
    /// <param name="request">The language that is spoken, and the longest cue.</param>
    /// <param name="ct">Cancels the call.</param>
    /// <returns>A WebVTT file, without cues when nothing is spoken.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="media"/> or <paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">There is no client.</exception>
    /// <exception cref="PowerSharpAiException">The client failed, or it gave text without times.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public async ValueTask<string> GenerateWebVttAsync(Stream media, string contentType, CaptionGenerationRequest request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(media);
        ArgumentNullException.ThrowIfNull(request);
        if (client is null)
        {
            throw new InvalidOperationException("Captions need a speech-to-text client. Give one to SpeechCaptionGenerator.");
        }

        using Activity? activity = AiTelemetry.StartFeature(Feature);
        long start = Stopwatch.GetTimestamp();
        SpeechToTextOptions settings = options?.Clone() ?? new SpeechToTextOptions();
        settings.SpeechLanguage = request.Language ?? settings.SpeechLanguage;
        var spoken = new List<SpeechToTextResponseUpdate>();
        bool hasErrors = false;
        try
        {
            await foreach (SpeechToTextResponseUpdate update in client.GetStreamingTextAsync(media, settings, ct).ConfigureAwait(false))
            {
                if (update.Kind == SpeechToTextResponseUpdateKind.Error)
                {
                    hasErrors = true;
                }
                else if (!string.IsNullOrWhiteSpace(update.Text))
                {
                    spoken.Add(update);
                }
            }
        }
        catch (Exception exception) when (!ct.IsCancellationRequested)
        {
            throw Fail(AiFailureCause.Client, [], exception);
        }

        // Silence is no error, but a client that says that it failed has not heard silence. It does not block the text that did come.
        if (hasErrors && spoken.Count == 0)
        {
            throw Fail(AiFailureCause.Client, ["The client reported an error and gave no text."], null);
        }

        // A client can send a sentence while it still listens, and the whole of it when it is over. Only the second one counts then.
        if (spoken.Any(static update => update.Kind == SpeechToTextResponseUpdateKind.TextUpdated))
        {
            _ = spoken.RemoveAll(static update => update.Kind != SpeechToTextResponseUpdateKind.TextUpdated);
        }

        return spoken.All(static update => update.StartTime is not null && update.EndTime is not null)
            ? Write(spoken.OrderBy(static update => update.StartTime), request.MaxCueLength)
            : throw Fail(AiFailureCause.InvalidAnswer, ["The client gave text without a start and an end time, which captions need."], null);

        PowerSharpAiException Fail(AiFailureCause cause, IReadOnlyList<string> errors, Exception? inner)
        {
            var failure = new PowerSharpAiException(Feature, cause, new UsageSummary { Calls = 1, Duration = Stopwatch.GetElapsedTime(start) }, errors: errors, innerException: inner);
            _ = AiTelemetry.Fail(activity, inner ?? failure);
            return failure;
        }
    }

    private static string Write(IEnumerable<SpeechToTextResponseUpdate> spoken, int? maxLength)
    {
        var file = new StringBuilder("WEBVTT\n");
        foreach (SpeechToTextResponseUpdate update in spoken)
        {
            string text = string.Join(' ', FeatureSettings.WithoutControls(update.Text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            TimeSpan begin = update.StartTime!.Value < TimeSpan.Zero ? TimeSpan.Zero : update.StartTime.Value;

            // A cue ends after it begins, also when the client gives a moment only.
            double length = Math.Max((update.EndTime!.Value - begin).TotalMilliseconds, 1);
            int done = 0;
            foreach (string cue in Cut(text, maxLength ?? int.MaxValue))
            {
                // The words of a long segment are spoken about evenly.
                double from = length * done / text.Length;
                done += cue.Length;
                double to = length * done / text.Length;
                _ = file.Append('\n').Append(Time(begin, from)).Append(" --> ").Append(Time(begin, Math.Max(to, from + 1))).Append('\n').Append(Escape(cue.Trim())).Append('\n');
            }
        }

        return file.ToString();
    }

    // Each piece keeps the space that follows it, so that the lengths add up to the whole.
    private static IEnumerable<string> Cut(string text, int maxLength)
    {
        while (text.Length > maxLength)
        {
            int space = text.LastIndexOf(' ', maxLength);
            int length = space > 0 ? space + 1 : maxLength > 1 && char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
            yield return text[..length];
            text = text[length..];
        }

        if (text.Length > 0)
        {
            yield return text;
        }
    }

    private static string Time(TimeSpan begin, double milliseconds)
    {
        TimeSpan time = begin + TimeSpan.FromMilliseconds(Math.Round(milliseconds));
        return string.Create(CultureInfo.InvariantCulture, $"{(long)time.TotalHours:00}:{time.Minutes:00}:{time.Seconds:00}.{time.Milliseconds:000}");
    }

    // What the client heard is text and not markup.
    private static string Escape(string text)
    {
        return text.Replace("&", "&amp;", StringComparison.Ordinal).Replace("<", "&lt;", StringComparison.Ordinal).Replace(">", "&gt;", StringComparison.Ordinal);
    }
}
