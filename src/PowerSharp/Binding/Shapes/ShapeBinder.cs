// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Binding.Expressions;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Binding;

/// <summary>Binds the shapes of a page: their conditions, their values and the tags of their texts (FR-ENH-040, FR-ENH-041).</summary>
internal static class ShapeBinder
{
    /// <summary>Binds every shape of a page, and the notes of a slide with the same scope.</summary>
    /// <param name="page">The page.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <param name="depth">1 for a repeated slide, else 0.</param>
    public static void BindPage(SlideBase page, BindingScope scope, BindingSession session, int depth)
    {
        foreach (Shape shape in page.Shapes.Descendants().ToArray())
        {
            // A shape can be gone with the group around it.
            if (!ReferenceEquals(shape.Tree, page.Shapes))
            {
                continue;
            }

            session.ThrowIfCancelled();
            session.Current = shape;
            Bind(shape, page is Slide, scope, session, depth);
        }

        session.Current = null;
        if (page is Slide { Notes: { } notes })
        {
            BindPage(notes, scope, session, depth);
        }
    }

    private static void Bind(Shape shape, bool isOnSlide, BindingScope scope, BindingSession session, int depth)
    {
        var markers = BindingMarkers.Read(shape, session);
        if (markers is not null)
        {
            if (!ShapeConditionals.Apply(shape, markers, scope, session))
            {
                return;
            }

            if (isOnSlide && markers.IsMarkerOnly())
            {
                // It did its work for the slide.
                session.Remove(shape);
                return;
            }
        }

        if (markers?.Value is { } value)
        {
            BindingOutcome? outcome = BindValue(shape, markers, value, scope, session);
            if (outcome is null)
            {
                // The shape was replaced or removed.
                return;
            }

            markers.Remove(keepValue: outcome == BindingOutcome.Kept, session);
            return;
        }

        markers?.Remove(keepValue: false, session);
        switch (shape)
        {
            case AutoShape { TextBody: { } body }:
                BindText(shape, body, scope, session, depth);
                break;
            case Table table:
                TableRowRepeater.Bind(table, scope, session, depth);
                break;
            default:
                break;
        }
    }

    /// <summary>Binds the tags of a text.</summary>
    /// <param name="shape">The shape that holds the text.</param>
    /// <param name="body">The text.</param>
    /// <param name="scope">The scope.</param>
    /// <param name="session">The binding.</param>
    /// <param name="depth">The number of blocks around the text.</param>
    public static void BindText(Shape shape, TextBody body, BindingScope scope, BindingSession session, int depth)
    {
        if (HasTags(body))
        {
            session.Touch(shape);
            _ = ParagraphBlockExpander.Bind(body, scope, session, depth);
        }
    }

    /// <summary>Tells whether a text can have tags. Cheap, and it can be wrong only for a text that has none.</summary>
    /// <param name="body">The text.</param>
    /// <returns><see langword="false"/> when it certainly has none.</returns>
    public static bool HasTags(TextBody body)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            bool endsWithBrace = false;
            foreach (InlineItem item in paragraph.Items)
            {
                if (item is not Run { Text: { Length: > 0 } text })
                {
                    endsWithBrace &= item is Run;
                    continue;
                }

                if ((endsWithBrace && text[0] == '{') || text.Contains(ParagraphTokenScanner.TagStart, System.StringComparison.Ordinal))
                {
                    return true;
                }

                endsWithBrace = text[^1] == '{';
            }
        }

        return false;
    }

    private static BindingOutcome? BindValue(Shape shape, BindingMarkers markers, BindingMarker marker, BindingScope scope, BindingSession session)
    {
        switch (shape)
        {
            case PictureFrame picture:
                return PictureBinder.Bind(picture, markers, marker, scope, session);
            case AutoShape { Placeholder.Type: PlaceholderType.Picture } placeholder:
                return PictureBinder.Bind(placeholder, markers, marker, scope, session);
            case ChartFrame chart:
                return ChartBinder.Bind(chart, marker, scope, session);
            case AutoShape box when marker.Fit is null:
                return BindText(box, marker, scope, session);
            case AutoShape:
                session.Fail("The marker says how a picture fits, but the shape is not a picture.", ["bind:path without ;fit="], "a shape with text");
                return BindingOutcome.Empty;
            default:
                session.Fail(
                    "The marker 'bind:" + marker.Path + "' is on an element that has no value of its own.",
                    ["a shape with text", "a picture", "a chart"],
                    shape.Kind.ToString(),
                    "Move the marker to a text box, a picture or a chart. The cells of a table take {{path}} tags.");
                return BindingOutcome.Empty;
        }
    }

    private static BindingOutcome BindText(AutoShape shape, BindingMarker marker, BindingScope scope, BindingSession session)
    {
        BindingOutcome outcome = session.Evaluate(new BindingValueNode(0, 1, marker.Path, []), scope, out string text);
        if (outcome == BindingOutcome.Kept)
        {
            return outcome;
        }

        session.Touch(shape);
        SetText(shape.EnsureTextBody(), text);
        return BindingOutcome.Bound;
    }

    // One paragraph with the formatting of the first one, and of its first run. A line feed is a line break, as in a tag.
    private static void SetText(TextBody body, string text)
    {
        RunProperties? format = body.Paragraphs.SelectMany(static paragraph => paragraph.Runs).FirstOrDefault()?.Properties;
        while (body.Paragraphs.Count > 1)
        {
            body.RemoveParagraphAt(body.Paragraphs.Count - 1);
        }

        Paragraph first = body.Paragraphs[0];
        format ??= first.EndProperties;
        IReadOnlyList<InlineItem> items = first.Items;
        Run? kept = first.Runs.FirstOrDefault();
        for (int i = items.Count - 1; i >= 0; i--)
        {
            if (!ReferenceEquals(items[i], kept))
            {
                first.RemoveItemAt(i);
            }
        }

        string[] lines = text.Split('\n');
        if (kept is not null && lines[0].Length > 0)
        {
            kept.Text = lines[0];
        }
        else
        {
            if (kept is not null)
            {
                first.RemoveItemAt(0);
            }

            if (lines[0].Length > 0)
            {
                _ = first.AppendRun(lines[0], format);
            }
        }

        for (int i = 1; i < lines.Length; i++)
        {
            _ = first.AppendLineBreak(format);
            if (lines[i].Length > 0)
            {
                _ = first.AppendRun(lines[i], format);
            }
        }
    }
}
