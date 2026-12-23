// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Export.Web.Html;

namespace PowerSharp.Export.Web.Html5;

/// <summary>What the player of a page plays (spec 30 section 6.13, FR-WEB-162). The properties are written in the order in which they are declared, and the numbers are rounded before.</summary>
/// <param name="Version">The version of the format.</param>
/// <param name="Player">What the player does.</param>
/// <param name="Slides">The slides in the order of the page.</param>
internal sealed record TimelineDocument(int Version, TimelinePlayer Player, IReadOnlyList<TimelineSlide> Slides)
{
    /// <summary>The version that is written.</summary>
    public const int CurrentVersion = 1;

    /// <summary>The ID of the script element.</summary>
    public const string ElementId = "ps-timeline";

    /// <summary>Gets the JSON text, in which nothing can end the script element that it is in.</summary>
    public string ToJson()
    {
        return HtmlEscaper.HardenJson(JsonSerializer.Serialize(this, TimelineJsonContext.Default.TimelineDocument));
    }

    /// <summary>Writes the script element. It is data, which no browser runs.</summary>
    /// <param name="writer">The writer.</param>
    public void Write(HtmlWriter writer)
    {
        _ = writer.JsonScript(ElementId, ToJson()).NewLine();
    }

    /// <summary>Rounds a number and leaves no negative zero.</summary>
    /// <param name="value">The number.</param>
    /// <param name="decimals">How many decimals stay.</param>
    /// <returns>The number that is written.</returns>
    public static double Round(double value, int decimals = 3)
    {
        double rounded = Math.Round(value, decimals, MidpointRounding.AwayFromZero);
        return rounded == 0 || !double.IsFinite(rounded) ? 0 : rounded;
    }
}

/// <summary>The options of the player.</summary>
/// <param name="Keyboard">Whether keys move the show.</param>
/// <param name="Hash">Whether the place in the show is in the address of the page.</param>
/// <param name="AutoPlay">Whether the show goes on by itself.</param>
/// <param name="Loop">Whether the first slide comes after the last.</param>
/// <param name="ReducedMotion">Whether a viewer who asks for less motion gets less.</param>
internal sealed record TimelinePlayer(bool Keyboard, bool Hash, bool AutoPlay, bool Loop, bool ReducedMotion);

/// <summary>A slide (SR-WEB-040).</summary>
/// <param name="Id">The ID of the slide.</param>
/// <param name="Number">Its place in the deck, which its section and its layers are named after.</param>
/// <param name="Advance">What moves the show on.</param>
/// <param name="Transition">How the slide comes, or <see langword="null"/> for a cut.</param>
/// <param name="Initial">What looks different from the drawing before the first step.</param>
/// <param name="Steps">What each click starts; the first step runs without a click.</param>
/// <param name="Triggers">What clicks on shapes start.</param>
internal sealed record TimelineSlide(
    uint Id, int Number, TimelineAdvance Advance, TimelineTransition? Transition, IReadOnlyList<TimelineInitial> Initial, IReadOnlyList<TimelineStepData> Steps, IReadOnlyList<TimelineTrigger> Triggers);

/// <summary>What moves the show to the next slide.</summary>
/// <param name="OnClick">Whether a click does.</param>
/// <param name="AfterMs">The time after which it goes on by itself, or <see langword="null"/>.</param>
internal sealed record TimelineAdvance(bool OnClick, double? AfterMs);

/// <summary>A transition. The names are those of the player and never come from the deck.</summary>
/// <param name="Type">The kind.</param>
/// <param name="DurationMs">How long it takes.</param>
/// <param name="Direction">The direction, or <see langword="null"/>.</param>
/// <param name="Variant">The form, or <see langword="null"/>.</param>
/// <param name="Seed">The number that random parts start from, as text because it has more digits than a JavaScript number, or <see langword="null"/>.</param>
internal sealed record TimelineTransition(
    string Type, double DurationMs, string? Direction, string? Variant, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Seed = null);

/// <summary>The value of a property before the first step.</summary>
/// <param name="Target">The layer.</param>
/// <param name="Property">The property.</param>
/// <param name="V">The value.</param>
/// <param name="On">Whether a color is that of the <c>shape</c> or of the <c>text</c>.</param>
internal sealed record TimelineInitial(string Target, string Property, string V, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? On = null);

/// <summary>The effects that one click starts (SR-WEB-041).</summary>
/// <param name="Effects">The effects.</param>
internal sealed record TimelineStepData(IReadOnlyList<TimelineEffect> Effects);

/// <summary>The effects that a click on a shape starts (SR-WEB-041). Entries of the same target belong to one click after the other.</summary>
/// <param name="Target">The ID of the element that is clicked.</param>
/// <param name="Repeats">Whether the clicks start again from the first entry after the last.</param>
/// <param name="Effects">The effects.</param>
internal sealed record TimelineTrigger(string Target, bool Repeats, IReadOnlyList<TimelineEffect> Effects);

/// <summary>An effect on a layer (SR-WEB-042).</summary>
/// <param name="Target">The layer.</param>
/// <param name="Class">The class: entrance, exit, emphasis, path or media.</param>
/// <param name="Preset">The name of the preset in the catalog, or <see langword="null"/>.</param>
/// <param name="DelayMs">When it starts, since the start of the step.</param>
/// <param name="DurationMs">How long its tracks take. They hold every pass of an effect that ends.</param>
/// <param name="Repeat">How often the effect runs, or <see langword="null"/> without an end: then the tracks are played again and again.</param>
/// <param name="AutoReverse">Whether each pass runs back, which the tracks have.</param>
/// <param name="Restart">When it may start again.</param>
/// <param name="Fill">Whether its result stays; the last values of the tracks are those after the end.</param>
/// <param name="After">What becomes of the target later: <c>hide</c>, a color, or <see langword="null"/>.</param>
/// <param name="Tracks">The changes.</param>
/// <param name="Command">The command to a sound or video, or <see langword="null"/>.</param>
/// <param name="AtMs">Where the media start, or <see langword="null"/>.</param>
internal sealed record TimelineEffect(
    string Target,
    string Class,
    string? Preset,
    double DelayMs,
    double DurationMs,
    double? Repeat,
    bool AutoReverse,
    string Restart,
    string Fill,
    string? After,
    IReadOnlyList<TimelineTrack> Tracks,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Command = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? AtMs = null);

/// <summary>The change of a property (SR-WEB-043).</summary>
/// <param name="Property">The property: opacity, transform, visibility, clipPath, fill or stroke.</param>
/// <param name="Keyframes">The values, relative to the effect.</param>
/// <param name="On">Whether a color is that of the <c>shape</c> or of the <c>text</c>.</param>
internal sealed record TimelineTrack(string Property, IReadOnlyList<TimelineKeyframe> Keyframes, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? On = null);

/// <summary>A value at a time.</summary>
/// <param name="T">The time from 0 to 1.</param>
/// <param name="V">The value as CSS has it.</param>
/// <param name="Easing">How the value goes to the next one.</param>
internal sealed record TimelineKeyframe(double T, string V, string Easing);