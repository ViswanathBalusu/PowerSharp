// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Inspection;
using PowerSharp.Inspection.Detectors;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Sanitization.Removers;

/// <summary>
/// Removes hidden and review content (T40.14.02): what the inspector reports for the same category, through the same changes that the public API makes, so that sections,
/// custom shows, links, animations and connectors follow.
/// </summary>
internal static class ContentRemovers
{
    /// <summary>Runs the selected removals; the hidden slides go first, so that what is on them is not listed again.</summary>
    /// <param name="context">The run.</param>
    internal static void Run(SanitizeContext context)
    {
        if (context.Selects(SanitizeCategory.HiddenSlides))
        {
            RemoveHiddenSlides(context);
        }

        if (context.Selects(SanitizeCategory.Comments))
        {
            RemoveComments(context);
        }

        if (context.Selects(SanitizeCategory.SpeakerNotes))
        {
            RemoveNotes(context);
        }

        if (context.Selects(SanitizeCategory.HiddenShapes))
        {
            RemoveHiddenShapes(context);
        }

        if (context.Selects(SanitizeCategory.OffSlideContent))
        {
            RemoveShapes(context, SanitizeCategory.OffSlideContent, InspectionCategory.OffSlideContent);
        }

        if (context.Selects(SanitizeCategory.CoveredShapes))
        {
            RemoveShapes(context, SanitizeCategory.CoveredShapes, InspectionCategory.CoveredShapes);
        }

        if (context.Selects(SanitizeCategory.TinyOrTransparentText))
        {
            RemoveUnreadableText(context);
        }
    }

    private static void RemoveHiddenSlides(SanitizeContext context)
    {
        Slide[] hidden = [.. context.Presentation.Slides.Where(static slide => slide.Hidden)];
        ElementRef[] refs = [.. hidden.Select(SanitizeContext.RefOf)];
        foreach (Slide slide in hidden)
        {
            context.Presentation.Slides.Remove(slide);
        }

        if (refs.Length > 0)
        {
            context.Removed(SanitizeCategory.HiddenSlides, refs);
        }
    }

    private static void RemoveComments(SanitizeContext context)
    {
        foreach (Slide slide in context.Presentation.Slides)
        {
            if (slide.CommentsOrNull is { Count: > 0 } comments)
            {
                foreach (Comment comment in comments.ToArray())
                {
                    comment.Remove();
                }

                context.Removed(SanitizeCategory.Comments, [SanitizeContext.RefOf(slide)]);
            }
        }

        if (context.Presentation.CommentAuthors.Count > 0)
        {
            context.Presentation.CommentAuthors.Clear();
            context.Removed(SanitizeCategory.Comments);
        }
    }

    // The whole notes page goes, also one without text: its shapes can hold more than the text.
    private static void RemoveNotes(SanitizeContext context)
    {
        foreach (Slide slide in context.Presentation.Slides)
        {
            if (slide.Notes is not null)
            {
                slide.RemoveNotes();
                context.Removed(SanitizeCategory.SpeakerNotes, [SanitizeContext.RefOf(slide)]);
            }
        }
    }

    private static void RemoveHiddenShapes(SanitizeContext context)
    {
        foreach (SlideBase page in context.Pages())
        {
            Remove(context, SanitizeCategory.HiddenShapes, [.. page.Shapes.Descendants().Where(static shape => shape.IsHidden)]);
        }
    }

    private static void RemoveShapes(SanitizeContext context, SanitizeCategory category, InspectionCategory inspected)
    {
        foreach (Slide slide in context.Presentation.Slides)
        {
            Remove(context, category, GeometryDetectors.Find(slide, inspected, InspectionOptions.Default));
        }
    }

    // The refs are read before the first shape goes, because a removal can change those that follow.
    private static void Remove(SanitizeContext context, SanitizeCategory category, IReadOnlyList<Shape> shapes)
    {
        ElementRef[] refs = [.. shapes.Select(SanitizeContext.RefOf)];
        foreach (Shape shape in shapes)
        {
            _ = SanitizeContext.Remove(shape);
        }

        if (refs.Length > 0)
        {
            context.Removed(category, refs);
        }
    }

    private static void RemoveUnreadableText(SanitizeContext context)
    {
        InspectionOptions options = InspectionOptions.Default;
        foreach (Slide slide in context.Presentation.Slides)
        {
            foreach (Shape shape in GeometryDetectors.Find(slide, InspectionCategory.TinyOrTransparentText, options))
            {
                ElementRef reference = SanitizeContext.RefOf(shape);
                foreach (Run run in GeometryDetectors.UnreadableRuns(slide, shape, options).Distinct().ToArray())
                {
                    if (run.Parent is Paragraph paragraph && IndexOf(paragraph.Items, run) is >= 0 and var index)
                    {
                        paragraph.RemoveItemAt(index);
                    }
                }

                context.Removed(SanitizeCategory.TinyOrTransparentText, [reference]);
            }
        }
    }

    private static int IndexOf(IReadOnlyList<InlineItem> items, Run run)
    {
        for (int i = 0; i < items.Count; i++)
        {
            if (ReferenceEquals(items[i], run))
            {
                return i;
            }
        }

        return -1;
    }
}
