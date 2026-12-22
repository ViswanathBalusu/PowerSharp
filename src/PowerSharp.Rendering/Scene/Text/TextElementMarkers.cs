// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Equations;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Scene;

/// <summary>Marks the paragraphs, runs, equations, words and letters of a text body with their refs (FR-SCN-501).</summary>
internal sealed class TextElementMarkers
{
    private readonly TextBody _body;
    private readonly string _ref;

    private TextElementMarkers(TextBody body, string reference, ElementMarkerLevel level)
    {
        _body = body;
        _ref = reference;
        Units = level >= ElementMarkerLevel.Run ? new TextUnits(body, level) : null;
    }

    /// <summary>Gets the runs, words or letters that are marked, or <see langword="null"/> when only paragraphs are.</summary>
    internal TextUnits? Units { get; }

    /// <summary>Gets the markers of a body, or <see langword="null"/> when the options ask for none or the body has no ref.</summary>
    internal static TextElementMarkers? Of(TextBody body, RenderOptions options)
    {
        return options.ElementMarkers >= ElementMarkerLevel.Paragraph && ElementRef.TryOf(body, out ElementRef? reference)
            ? new TextElementMarkers(body, reference.ToString(), options.ElementMarkers)
            : null;
    }

    /// <summary>Gets the ref of a paragraph.</summary>
    internal string GetParagraph(int paragraph)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{_ref}/para:{paragraph}");
    }

    /// <summary>Gets the ref of a run or an equation of a paragraph.</summary>
    internal string GetItem(int paragraph, int item)
    {
        return _body.Paragraphs[paragraph].Items is { } items && item < items.Count && items[item] is MathItem equation && ElementRef.TryOf(equation, out ElementRef? reference)
            ? reference.ToString()
            : string.Create(CultureInfo.InvariantCulture, $"{_ref}/para:{paragraph}/run:{item}");
    }

    /// <summary>Gets the ref of a word or a letter: the paragraph with a range.</summary>
    internal string GetRange(int paragraph, Range range)
    {
        return string.Create(CultureInfo.InvariantCulture, $"{_ref}/para:{paragraph}@{range.Start.Value}..{range.End.Value}");
    }
}
