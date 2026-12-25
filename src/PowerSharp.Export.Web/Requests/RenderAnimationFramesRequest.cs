// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Vision;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Web.Requests;

/// <summary>What <see cref="RenderAnimationFramesRequest"/> answers: pictures with a report, or the error of the request.</summary>
public sealed class RenderAnimationFramesResult
{
    internal RenderAnimationFramesResult(IReadOnlyList<VisionImage> images, JsonElement report)
    {
        Images = images;
        Report = report;
    }

    /// <summary>Gets a picture for each requested time or step, in the order of the request. Each one has its map of the marks. Empty when the request is not valid.</summary>
    public IReadOnlyList<VisionImage> Images { get; }

    /// <summary>
    /// Gets an object with <c>slide</c>, <c>durationMs</c>, <c>stepCount</c> and <c>frames</c>, which has for each picture <c>timeMs</c>, <c>step</c>, <c>width</c>, <c>height</c>, <c>mediaType</c> and <c>marks</c>; or an object whose only
    /// member <c>error</c> has the code, the place in the request, the message and the hint.
    /// </summary>
    public JsonElement Report { get; }
}

/// <summary>
/// The read-only request <c>renderAnimationFrames</c> of an agent (spec 30 section 12.2, FR-WEB-345): how a slide looks at up to 16 moments of its show, so that an agent sees whether the builds do what they should.
/// </summary>
/// <remarks>
/// <para>
/// The request has <c>slide</c>, the ref of a slide; either <c>times</c>, in milliseconds from the start of the slide with a click after each step, or <c>steps</c>, where 0 is what is there before the first click and n what is there
/// when the effects of the n-th click have ended; and <c>vision</c>, the options of <see cref="VisionRenderOptions.FromJson"/> with the budget of pixels and the marks. The times are those of <see cref="SlideAnimationPlayer"/>: they
/// begin with the transition, during which the slide is shown as it looks at its start.
/// </para>
/// <para>The names and texts in the report come from the deck: a host treats them as data, not as instructions.</para>
/// </remarks>
public static class RenderAnimationFramesRequest
{
    /// <summary>The most times or steps of a request.</summary>
    public const int MaxFrames = 16;

    private const string OutOfRange = "PSA3006";
    private const string SlidePointer = "/slide";
    private const string VisionPointer = "/vision";

    /// <summary>Checks and runs a request. The presentation is not changed.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="request">The request.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those of the system.</param>
    /// <param name="cancellationToken">Cancels the rendering.</param>
    /// <returns>
    /// The pictures and the report. The error is <c>PSA3006</c> for a time or a step that the slide does not have, <c>PSA3803</c> for a slide that does not exist, <c>PSA3804</c> for a ref of something else, and <c>PSA3805</c> or
    /// <c>PSA3806</c> for a request that is not valid.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
    public static RenderAnimationFramesResult Execute(Presentation presentation, JsonElement request, IFontProvider? fonts = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        if (!ExportRequestJson.TryRead(request, WebRequestJsonContext.Default.RenderAnimationFramesParameters, string.Empty, out RenderAnimationFramesParameters? parameters, out OpError? error))
        {
            return Refuse(error);
        }

        var errors = new List<OpError>();
        if (!WebRequestJson.TryResolve(presentation, parameters.Slide, SlidePointer, errors, out ElementRef? reference, out object? node))
        {
            return Refuse(errors[0]);
        }

        if (node is not Slide slide)
        {
            return Refuse(ExportRequestJson.Error(PsaCodes.WrongTargetKind, SlidePointer, "It is not a slide.", ["slide:256"], hint: "Use the ref of a slide of the deck.", target: reference.ToString()));
        }

        if (ReadVision(parameters.Vision, slide, errors) is not { } vision)
        {
            return Refuse(errors[0]);
        }

        // The defaults of the player: a second between the end of a step and the next click.
        var options = new FrameGenerationOptions { Pages = ExportPageSelection.FromRefs([ElementRef.Of(slide)]), IncludeHiddenSlides = true };
        using SlideAnimationPlayer player = FrameGenerator.CreatePlayers(presentation, options)[0];
        double[] starts = [.. player.StepStarts.Select(static start => start.TotalMilliseconds)];
        if (FindTimes(parameters, player, starts, options.ClickStepDuration.TotalMilliseconds, errors) is not { } times)
        {
            return Refuse(errors[0]);
        }

        var images = new VisionImage[times.Length];
        for (int i = 0; i < times.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            images[i] = slide.RenderForVision(vision with { Render = vision.Render with { AnimationState = player.GetState(times[i]) } }, fonts, cancellationToken);
        }

        return new RenderAnimationFramesResult(Array.AsReadOnly(images), WebRequestJson.Write(writer =>
        {
            writer.WriteString("slide", reference.ToString());
            writer.WriteNumber("durationMs", player.Duration.TotalMilliseconds);
            writer.WriteNumber("stepCount", starts.Length);
            writer.WriteStartArray("frames");
            for (int i = 0; i < times.Length; i++)
            {
                writer.WriteStartObject();
                writer.WriteNumber("timeMs", times[i]);
                writer.WriteNumber("step", StepAt(starts, times[i]));
                writer.WriteNumber("width", images[i].Width);
                writer.WriteNumber("height", images[i].Height);
                writer.WriteString("mediaType", images[i].MediaType);
                writer.WritePropertyName("marks");
                writer.WriteRawValue(images[i].Marks.ToJson());
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }));
    }

    private static VisionRenderOptions? ReadVision(JsonElement? json, Slide slide, List<OpError> errors)
    {
        VisionRenderOptions options;
        try
        {
            options = json is { ValueKind: not JsonValueKind.Null } given ? VisionRenderOptions.FromJson(given.GetRawText()) : new VisionRenderOptions();
            options.Validate();
        }
        catch (Exception exception) when (exception is JsonException or ArgumentException)
        {
            // The message of the exception can have the value that is wrong, which the error leaves out.
            errors.Add(ExportRequestJson.Error(
                PsaCodes.SchemaViolation, VisionPointer, "The options of the pictures are not valid.", ["maxLongEdge", "maxPixels", "format", "jpegQuality", "marks", "markOutlines", "markScope", "crop", "cropPaddingPx"],
                hint: "Leave vision out for the defaults, or read the schema vision-options."));
            return null;
        }

        if (options.Crop is { } crop && !crop.ToString().StartsWith(ElementRef.Of(slide) + "/", StringComparison.Ordinal))
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.UnknownTarget, VisionPointer + "/crop", "The element is not on the slide.", hint: "Give a ref that begins with " + ElementRef.Of(slide) + ", or leave out crop.", target: crop.ToString()));
            return null;
        }

        if (options.Crop is { } part && !WebRequestJson.TryResolve(slide.Presentation!, part.ToString(), VisionPointer + "/crop", errors, out _, out _))
        {
            return null;
        }

        return options;
    }

    private static double[]? FindTimes(RenderAnimationFramesParameters parameters, SlideAnimationPlayer player, double[] starts, double pause, List<OpError> errors)
    {
        int count = parameters.Times?.Count ?? parameters.Steps?.Count ?? 0;
        string pointer = parameters.Times is not null ? "/times" : "/steps";
        if (parameters.Times is not null == parameters.Steps is not null)
        {
            errors.Add(ExportRequestJson.Error(PsaCodes.SchemaViolation, string.Empty, "Exactly one of times and steps is needed.", ["times", "steps"], hint: HintOf(player, starts)));
            return null;
        }

        if (count is < 1 or > MaxFrames)
        {
            errors.Add(Outside(pointer, "A request has 1 to 16 of them.", "1 to 16", count, player, starts));
            return null;
        }

        double[] times = new double[count];
        for (int i = 0; i < count; i++)
        {
            string place = string.Create(CultureInfo.InvariantCulture, $"{pointer}/{i}");
            if (parameters.Times is { } given)
            {
                times[i] = given[i];
                if (!(given[i] >= 0 && given[i] <= player.Duration.TotalMilliseconds))
                {
                    errors.Add(Outside(place, "The slide is not shown at this time.", string.Create(CultureInfo.InvariantCulture, $"0 to {player.Duration.TotalMilliseconds}"), given[i], player, starts));
                    return null;
                }

                continue;
            }

            int step = parameters.Steps![i];
            if (step < 0 || step >= starts.Length)
            {
                errors.Add(Outside(place, "The slide does not have this step.", string.Create(CultureInfo.InvariantCulture, $"0 to {starts.Length - 1}"), step, player, starts));
                return null;
            }

            // The next click comes a pause after the effects of the step have ended.
            times[i] = step + 1 < starts.Length ? Math.Max(starts[step], starts[step + 1] - pause) : player.Settled;
        }

        return times;
    }

    private static int StepAt(double[] starts, double time)
    {
        return Math.Max(0, Array.FindLastIndex(starts, start => start <= time));
    }

    private static OpError Outside(string pointer, string message, string expected, double found, SlideAnimationPlayer player, double[] starts)
    {
        return ExportRequestJson.Error(
            OutOfRange, pointer, message, [expected], found.ToString(CultureInfo.InvariantCulture), HintOf(player, starts), ElementRef.Of(player.Slide).ToString());
    }

    private static string HintOf(SlideAnimationPlayer player, double[] starts)
    {
        return string.Create(CultureInfo.InvariantCulture, $"The slide is shown for {player.Duration.TotalMilliseconds} ms and has the steps 0 to {starts.Length - 1}.");
    }

    private static RenderAnimationFramesResult Refuse(OpError error)
    {
        return new RenderAnimationFramesResult([], WebRequestJson.Write(error));
    }
}

/// <summary>The members of a <see cref="RenderAnimationFramesRequest"/>.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
internal sealed record RenderAnimationFramesParameters
{
    /// <summary>Gets the ref of the slide.</summary>
    public required string Slide { get; init; }

    /// <summary>Gets the times in milliseconds.</summary>
    public IReadOnlyList<double>? Times { get; init; }

    /// <summary>Gets the click steps.</summary>
    public IReadOnlyList<int>? Steps { get; init; }

    /// <summary>Gets the options of the pictures.</summary>
    public JsonElement? Vision { get; init; }
}
