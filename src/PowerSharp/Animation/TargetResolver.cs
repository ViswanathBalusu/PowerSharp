// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>Finds what an animation target names on its page (FR-ANI-092). It reads the model only: no media, and nothing outside the presentation.</summary>
internal static partial class TargetResolver
{
    /// <summary>Finds a target.</summary>
    /// <param name="target">The target.</param>
    /// <param name="page">The page whose timing has the target.</param>
    /// <returns>What was found, or what is missing.</returns>
    public static TargetResolution Resolve(AnimationTarget target, SlideBase page)
    {
        return target switch
        {
            InkTarget ink => FindShape(page, ink.ShapeId, out TargetResolution? missing) is { } shape ? Found(shape) : missing!,
            ShapeTarget named => FindShape(page, named.ShapeId, out TargetResolution? missing) is { } shape ? ResolveSub(shape, named.Sub) : missing!,

            // The slide is there, and a sound target holds its audio.
            _ => new TargetResolution(TargetResolutionStatus.Resolved),
        };
    }

    private static TargetResolution ResolveSub(Shape shape, ShapeSubTarget? sub)
    {
        return sub switch
        {
            SubShapeSubTarget inner => ResolveInner(shape, inner.SubShapeId),
            ParagraphRangeSubTarget range => ResolveParagraphs(shape, range),
            CharacterRangeSubTarget range => ResolveCharacters(shape, range),
            ChartElementSubTarget element => ResolveChartElement(shape, element),
            DiagramElementSubTarget element => ResolveDiagramElement(shape, element),

            // The background is part of every shape. The chart of an OLE object is not read, so its elements are not checked (FR-ANI-097).
            _ => Found(shape),
        };
    }

    private static Shape? FindShape(SlideBase page, uint id, out TargetResolution? missing)
    {
        Shape? shape = page.Shapes.FindById(id);
        missing = shape is null ? Missing(TargetResolutionStatus.MissingShape, null, "The page has no shape with the ID " + Text(id) + ".") : null;
        return shape;
    }

    private static TargetResolution ResolveInner(Shape shape, uint id)
    {
        if (shape is GroupShape group)
        {
            foreach (Shape inner in ShapeCollection.ListSubtrees([group]))
            {
                if (inner.HasId && inner.Id == id && !ReferenceEquals(inner, group))
                {
                    return Found(inner);
                }
            }
        }

        return Missing(TargetResolutionStatus.MissingSubShape, shape, "The shape " + Text(shape.Id) + " has no shape with the ID " + Text(id) + " inside it.");
    }

    private static TargetResolution ResolveParagraphs(Shape shape, ParagraphRangeSubTarget range)
    {
        if (shape is not ITextBodyOwner { TextBody: { } body })
        {
            return NoText(shape);
        }

        if (range.End >= body.Paragraphs.Count)
        {
            return Missing(TargetResolutionStatus.MissingText, shape, "The shape " + Text(shape.Id) + " has " + Text((uint)body.Paragraphs.Count) + " paragraphs, and the target ends at the paragraph with the index " + Text(range.End) + ".");
        }

        var paragraphs = new List<Paragraph>();
        for (int i = (int)range.Start; i <= range.End; i++)
        {
            paragraphs.Add(body.Paragraphs[i]);
        }

        return new TargetResolution(TargetResolutionStatus.Resolved) { Shape = shape, Paragraphs = paragraphs };
    }

    private static TargetResolution ResolveCharacters(Shape shape, CharacterRangeSubTarget range)
    {
        if (shape is not ITextBodyOwner { TextBody: { } body })
        {
            return NoText(shape);
        }

        int length = AgentText.GetLength(body);
        if (range == TextTargets.WholeText && length > 0)
        {
            return new TargetResolution(TargetResolutionStatus.Resolved) { Shape = shape, Text = body.GetRange(0, length) };
        }

        if (range.End >= length)
        {
            return Missing(TargetResolutionStatus.MissingText, shape, "The text of the shape " + Text(shape.Id) + " has " + Text((uint)length) + " characters, and the target ends at the character with the index " + Text(range.End) + ".");
        }

        int start = (int)range.Start;
        int end = (int)range.End + 1;
        return AgentText.IsBoundary(body, start) && AgentText.IsBoundary(body, end)
            ? new TargetResolution(TargetResolutionStatus.Resolved) { Shape = shape, Text = body.GetRange(start, end - start) }
            : Missing(TargetResolutionStatus.MissingText, shape, "The range of the target starts or ends inside a character of the shape " + Text(shape.Id) + ".");
    }

    private static TargetResolution NoText(Shape shape)
    {
        return Missing(TargetResolutionStatus.MissingText, shape, "The shape " + Text(shape.Id) + " has no text.");
    }

    private static TargetResolution Found(Shape shape)
    {
        return new TargetResolution(TargetResolutionStatus.Resolved) { Shape = shape };
    }

    private static TargetResolution Missing(TargetResolutionStatus status, Shape? shape, string problem)
    {
        return new TargetResolution(status) { Shape = shape, Problem = problem };
    }

    private static string Text(uint number)
    {
        return number.ToString(CultureInfo.InvariantCulture);
    }
}
