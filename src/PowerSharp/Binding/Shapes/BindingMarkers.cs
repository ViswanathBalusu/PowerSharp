// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Binding.Expressions;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Binding;

/// <summary>What a marker does.</summary>
internal enum BindingMarkerKind
{
    /// <summary><c>bind:path</c>: the shape gets the value.</summary>
    Value,

    /// <summary><c>bind:if=path</c>: the shape or the slide stays when the condition holds.</summary>
    If,

    /// <summary><c>bind:each=path</c>: the slide is repeated.</summary>
    Each,
}

/// <summary>One marker in the name or the alternative text of a shape.</summary>
/// <param name="Kind">What it does.</param>
/// <param name="Path">The path.</param>
/// <param name="IsNegated">Whether the condition is <c>!path</c>.</param>
/// <param name="Fit">The fit of a picture, or <see langword="null"/>.</param>
/// <param name="IsInAltText">Whether it is in the alternative text, and not in the name.</param>
/// <param name="Start">Where it starts.</param>
/// <param name="End">The offset after it.</param>
internal sealed record BindingMarker(BindingMarkerKind Kind, BindingPath Path, bool IsNegated, BindingPictureFit? Fit, bool IsInAltText, int Start, int End);

/// <summary>
/// The markers of a shape (FR-ENH-041, SR-ENH-003): <c>bind:path</c>, <c>bind:if=path</c>, <c>bind:if=!path</c> and <c>bind:each=path</c>, with <c>;fit=contain</c>,
/// <c>;fit=cover</c> or <c>;fit=stretch</c> after the path of a picture. A marker starts at the start of the text or after white space, and ends before the next white space that is not
/// inside of a quoted key. Other words can stand before and after it.
/// </summary>
/// <param name="shape">The shape.</param>
/// <param name="markers">Its markers.</param>
internal sealed class BindingMarkers(Shape shape, IReadOnlyList<BindingMarker> markers)
{
    private const string Prefix = "bind:";
    private const string FitOption = ";fit=";

    /// <summary>Gets the marker that gives the shape a value, or <see langword="null"/>.</summary>
    public BindingMarker? Value => markers.FirstOrDefault(static marker => marker.Kind == BindingMarkerKind.Value);

    /// <summary>Gets the marker that repeats the slide, or <see langword="null"/>.</summary>
    public BindingMarker? Each => markers.FirstOrDefault(static marker => marker.Kind == BindingMarkerKind.Each);

    /// <summary>Gets the conditions. All of them must hold.</summary>
    public IEnumerable<BindingMarker> Conditions => markers.Where(static marker => marker.Kind == BindingMarkerKind.If);

    /// <summary>Reads the markers of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="session">Gets the errors.</param>
    /// <returns>The markers, or <see langword="null"/> when the shape has none that can be used.</returns>
    public static BindingMarkers? Read(Shape shape, BindingSession session)
    {
        var found = new List<BindingMarker>();
        if (!Read(shape, shape.Name, isInAltText: false, found, session) || !Read(shape, shape.AltText, isInAltText: true, found, session) || found.Count == 0)
        {
            return null;
        }

        // The same marker in the name and in the alternative text is one; two different ones are a contradiction.
        foreach (BindingMarkerKind kind in (ReadOnlySpan<BindingMarkerKind>)[BindingMarkerKind.Value, BindingMarkerKind.Each])
        {
            string[] paths = [.. found.Where(marker => marker.Kind == kind).Select(static marker => marker.Path + "/" + marker.Fit).Distinct(StringComparer.Ordinal)];
            if (paths.Length > 1)
            {
                session.Fail("The shape has several markers '" + Describe(kind) + "' that differ.", ["one marker '" + Describe(kind) + "'"], paths.Length.ToString(CultureInfo.InvariantCulture), node: shape);
                return null;
            }
        }

        return new BindingMarkers(shape, found);
    }

    /// <summary>Tells whether the conditions hold.</summary>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <returns><see langword="true"/> when all of them hold.</returns>
    public bool Holds(BindingScope scope, BindingSession session)
    {
        return Conditions.All(marker => session.IsTrue(marker.Path, scope) != marker.IsNegated);
    }

    /// <summary>
    /// Tells whether the shape is there only for its marker, so that a condition on it means the slide and that it goes away with the marker: a shape without text, value and placeholder that
    /// is hidden or has neither fill nor outline.
    /// </summary>
    public bool IsMarkerOnly()
    {
        if (shape is not AutoShape { Placeholder: null, UseBackgroundFill: false } box || Value is not null)
        {
            return false;
        }

        bool isEmpty = box.TextBody is not { } body || body.Paragraphs.All(static paragraph => paragraph.Items.All(static item => item.AgentLength == 0));
        return isEmpty && (box.IsHidden || (box.Style is null && box.FormatOrNull is not { Fill: not (null or NoFill) } && box.FormatOrNull is not { Line.Fill: not (null or NoFill) }));
    }

    /// <summary>Takes markers out of the name and the alternative text (FR-ENH-050).</summary>
    /// <param name="keepValue">Whether the marker of the value stays, because it has none.</param>
    /// <param name="session">The binding.</param>
    public void Remove(bool keepValue, BindingSession session)
    {
        BindingMarker[] gone = [.. markers.Where(marker => !keepValue || marker.Kind != BindingMarkerKind.Value)];
        if (gone.Length == 0)
        {
            return;
        }

        session.Touch(shape);
        if (gone.Any(static marker => !marker.IsInAltText))
        {
            string name = Without(shape.Name, gone.Where(static marker => !marker.IsInAltText));

            // A shape always has a name to be found by.
            shape.Name = name.Length > 0 ? name : string.Create(CultureInfo.InvariantCulture, $"{shape.Kind} {shape.Id}");
        }

        if (gone.Any(static marker => marker.IsInAltText))
        {
            string text = Without(shape.AltText!, gone.Where(static marker => marker.IsInAltText));
            shape.AltText = text.Length > 0 ? text : null;
        }
    }

    private static string Without(string text, IEnumerable<BindingMarker> gone)
    {
        var builder = new StringBuilder();
        int start = 0;
        foreach (BindingMarker marker in gone)
        {
            // Of the white space on both sides of a marker, that before it stays.
            _ = builder.Append(text, start, marker.Start - start);
            start = marker.End;
            while (start < text.Length && char.IsWhiteSpace(text[start]))
            {
                start++;
            }
        }

        return builder.Append(text, start, text.Length - start).ToString().Trim();
    }

    private static string Describe(BindingMarkerKind kind)
    {
        return kind switch
        {
            BindingMarkerKind.If => "bind:if=path",
            BindingMarkerKind.Each => "bind:each=path",
            _ => "bind:path",
        };
    }

    private static bool Read(Shape shape, string? text, bool isInAltText, List<BindingMarker> found, BindingSession session)
    {
        int start = -1;
        while (text is not null && (start = text.IndexOf(Prefix, start + 1, StringComparison.Ordinal)) >= 0)
        {
            int first = start + Prefix.Length;

            // "bind:" in the middle of a word or before a space is ordinary text.
            if ((start > 0 && !char.IsWhiteSpace(text[start - 1])) || first == text.Length || char.IsWhiteSpace(text[first]))
            {
                continue;
            }

            int end = FindEnd(text, first);
            if (Parse(text[first..end], isInAltText, start, end) is not { } marker)
            {
                session.Fail(
                    "The marker '" + MessageText.Sanitize(text[start..end]) + "' in the " + (isInAltText ? "alternative text" : "name") + " of a shape is not valid.",
                    ["bind:path", "bind:if=path", "bind:if=!path", "bind:each=path", "bind:path;fit=contain"],
                    MessageText.Sanitize(text[start..end]),
                    node: shape);
                return false;
            }

            found.Add(marker);
            start = end - 1;
        }

        return true;
    }

    private static int FindEnd(string text, int start)
    {
        char quote = '\0';
        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            if (quote == '\0')
            {
                if (char.IsWhiteSpace(c))
                {
                    return i;
                }

                quote = c is '"' or '\'' ? c : '\0';
            }
            else if (c == '\\')
            {
                i++;
            }
            else if (c == quote)
            {
                quote = '\0';
            }
        }

        return text.Length;
    }

    private static BindingMarker? Parse(string body, bool isInAltText, int start, int end)
    {
        const string If = "if=";
        const string Each = "each=";
        BindingMarkerKind kind = body.StartsWith(If, StringComparison.Ordinal) ? BindingMarkerKind.If
            : body.StartsWith(Each, StringComparison.Ordinal) ? BindingMarkerKind.Each : BindingMarkerKind.Value;
        string path = body[(kind == BindingMarkerKind.If ? If.Length : kind == BindingMarkerKind.Each ? Each.Length : 0)..];
        bool isNegated = kind == BindingMarkerKind.If && path.StartsWith('!');
        if (isNegated)
        {
            path = path[1..];
        }

        BindingPictureFit? fit = null;
        int option = kind == BindingMarkerKind.Value ? path.LastIndexOf(FitOption, StringComparison.Ordinal) : -1;
        if (option >= 0)
        {
            fit = path[(option + FitOption.Length)..] switch
            {
                "contain" => BindingPictureFit.Contain,
                "cover" => BindingPictureFit.Cover,
                "stretch" => BindingPictureFit.Stretch,
                _ => null,
            };
            if (fit is null)
            {
                return null;
            }

            path = path[..option];
        }

        try
        {
            // The path is what a tag allows, no more: text that ends the tag early gives more than one node.
            return BindingParser.ParseFragment("{{#if " + path + "}}") is [BindingBlockOpenNode node] ? new BindingMarker(kind, node.Path, isNegated, fit, isInAltText, start, end) : null;
        }
        catch (BindingSyntaxException)
        {
            return null;
        }
    }
}
