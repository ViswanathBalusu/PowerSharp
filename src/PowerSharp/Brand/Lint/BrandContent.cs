// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>What the brand rules look at: the visible shapes of a slide and the runs of their text, table cells included.</summary>
internal static class BrandContent
{
    // In paint order, group members included, hidden shapes and their members left out.
    internal static IEnumerable<Shape> Shapes(Slide slide)
    {
        var pending = new Stack<Shape>();
        Push(pending, slide.Shapes.Shapes);
        while (pending.Count > 0)
        {
            Shape shape = pending.Pop();
            if (shape.IsHidden)
            {
                continue;
            }

            if (shape is GroupShape group)
            {
                Push(pending, group.Shapes);
            }

            yield return shape;
        }
    }

    // Whether the shape's locks forbid moving it.
    internal static bool IsPositionLocked(Shape shape)
    {
        return (shape.Locks & ShapeLockFlags.Move) != 0;
    }

    // The runs and fields that have text, with the ref that a finding about them names: their own, else that of the shape.
    internal static IEnumerable<(string Text, EffectiveRunProperties Properties, ElementRef Ref, InlineItem Item)> Text(Shape shape, ElementRef shapeRef)
    {
        foreach (TextBody body in Bodies(shape))
        {
            foreach (Paragraph paragraph in body.Paragraphs)
            {
                foreach (InlineItem item in paragraph.Items)
                {
                    (string Text, EffectiveRunProperties Properties)? part = item switch
                    {
                        Run run when run.Text.Length > 0 => (run.Text, run.GetEffective()),
                        TextField field when field.CachedText.Length > 0 => (field.CachedText, field.GetEffective()),
                        _ => null,
                    };
                    if (part is { } known)
                    {
                        yield return (known.Text, known.Properties, ElementRef.TryOf(item, out ElementRef? reference) ? reference : shapeRef, item);
                    }
                }
            }
        }
    }

    private static IEnumerable<TextBody> Bodies(Shape shape)
    {
        if (shape is ITextBodyOwner { TextBody: { } body })
        {
            yield return body;
        }
        else if (shape is Table table)
        {
            foreach (TableRow row in table.Rows)
            {
                foreach (TableCell cell in row.Cells)
                {
                    if (cell.TextBody is { } cellBody)
                    {
                        yield return cellBody;
                    }
                }
            }
        }
    }

    private static void Push(Stack<Shape> pending, ShapeCollection shapes)
    {
        var list = new List<Shape>(shapes);
        for (int i = list.Count - 1; i >= 0; i--)
        {
            pending.Push(list[i]);
        }
    }
}
