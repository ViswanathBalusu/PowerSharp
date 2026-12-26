// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Media;

/// <summary>A cue of a WebVTT file.</summary>
/// <param name="Identifier">The identifier line, or an empty string.</param>
/// <param name="Start">The time at which the cue starts.</param>
/// <param name="End">The time at which the cue ends.</param>
/// <param name="Settings">The settings after the timings as written, or an empty string.</param>
/// <param name="Text">The cue text with its markup, lines separated by <c>\n</c>.</param>
public sealed record WebVttCue(string Identifier, TimeSpan Start, TimeSpan End, string Settings, string Text)
{
    /// <summary>Gets the text without cue markup, with character references decoded (spec 15 section 6.4).</summary>
    /// <returns>The text.</returns>
    /// <remarks>Follows W3C WebVTT, the cue text.</remarks>
    public string GetPlainText()
    {
        return WebVttParser.ToPlainText(Text);
    }
}

/// <summary>A rule that a WebVTT file breaks.</summary>
/// <param name="Line">The line, from 1; 0 for a limit of the whole file.</param>
/// <param name="Message">What is wrong. It never quotes the file.</param>
public sealed record WebVttError(int Line, string Message);

/// <summary>A parsed WebVTT file (W3C WebVTT, spec 15 section 6.4). Cues with errors in their timings are left out, as the W3C parser does.</summary>
public sealed class WebVttDocument
{
    internal WebVttDocument(IReadOnlyList<WebVttCue> cues, IReadOnlyList<string> styleSheets, IReadOnlyList<string> regions, IReadOnlyList<WebVttError> errors)
    {
        Cues = cues;
        StyleSheets = styleSheets;
        Regions = regions;
        Errors = errors;
    }

    /// <summary>Gets the cues in file order.</summary>
    /// <remarks>Follows W3C WebVTT, the cue blocks.</remarks>
    public IReadOnlyList<WebVttCue> Cues { get; }

    /// <summary>Gets the text of the <c>STYLE</c> blocks; it is never interpreted.</summary>
    /// <remarks>Follows W3C WebVTT, the <c>STYLE</c> blocks.</remarks>
    public IReadOnlyList<string> StyleSheets { get; }

    /// <summary>Gets the settings lines of the <c>REGION</c> blocks.</summary>
    /// <remarks>Follows W3C WebVTT, the <c>REGION</c> blocks.</remarks>
    public IReadOnlyList<string> Regions { get; }

    /// <summary>Gets the errors in line order; the first 100 are kept.</summary>
    /// <remarks>Follows W3C WebVTT, the syntax of a file.</remarks>
    public IReadOnlyList<WebVttError> Errors { get; }

    /// <summary>Gets a value indicating whether the file has no error.</summary>
    /// <remarks>Follows W3C WebVTT, the syntax of a file.</remarks>
    public bool IsValid => Errors.Count == 0;

    /// <summary>Parses a file. Damaged files never throw; see <see cref="Errors"/>.</summary>
    /// <param name="data">The bytes, UTF-8 with or without a byte order mark.</param>
    /// <returns>The document.</returns>
    /// <remarks>Follows W3C WebVTT, the rules for parsing a file.</remarks>
    public static WebVttDocument Parse(ReadOnlySpan<byte> data)
    {
        return WebVttParser.Parse(data);
    }

    /// <summary>Gets the text of all cues without markup, one cue after the other, separated by <c>\n</c>.</summary>
    /// <returns>The text.</returns>
    /// <remarks>Follows W3C WebVTT, the cue text.</remarks>
    public string GetPlainText()
    {
        return string.Join('\n', Cues.Select(static cue => cue.GetPlainText()));
    }
}
