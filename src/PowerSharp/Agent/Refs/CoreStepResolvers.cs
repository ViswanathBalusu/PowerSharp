// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The step resolvers of the core model that <see cref="RefResolver.Default"/> registers (spec 38 section 4.2, FR-AIX-101,
/// FR-AIX-210): <c>shape</c> (spec 09 section 12.2), <c>cell</c> (spec 13 section 12.2), <c>text</c>, <c>para</c> and <c>run</c> (spec 11 section 12.2), <c>math</c>
/// (spec 19 section 12.2), <c>comment</c> (spec 07 section 12.2), and <c>timing</c> and <c>node</c> under <c>timing</c> (spec 20
/// section 12.2).
/// </summary>
/// <remarks>
/// This list is the explicit composition root of the ref steps (AP6, FR-ANI-910): an area chapter whose model is in the core assembly
/// adds its resolver here; other assemblies pass theirs to the <see cref="RefResolver"/> constructor. No module initializer or
/// reflection is involved.
/// </remarks>
internal static class CoreStepResolvers
{
    /// <summary>Gets the core step resolvers in registration order.</summary>
    internal static IRefStepResolver[] All { get; } =
    [
        new ShapeStep(),
        new CellStep(),
        new TextStep(),
        new ParagraphStep(),
        new RunStep(),
        new MathStep(),
        new CommentStep(),
        new TimingStep(),
        new TimeNodeStep(),
        new SmartArtStepResolvers.NodeStep(),
        new SmartArtStepResolvers.NodeTextStep(),
        .. AnimationRefSteps.All,
        .. ChartStepResolvers.All,
        .. ObjectRefSteps.All,
    ];

    private static string Number(long value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    // "has 3 paragraphs; indices are 0 to 2." or "has no paragraphs."
    private static string Count(int count, string singular, string plural)
    {
        return count switch
        {
            0 => "no " + plural + ".",
            1 => "1 " + singular + "; the only index is 0.",
            _ => Number(count) + " " + plural + "; indices are 0 to " + Number(count - 1) + ".",
        };
    }

    /// <summary>
    /// <c>shape:&lt;cNvPr@id&gt;</c> under a page: the shape of the page's tree with that ID, at any group depth (FR-SHP-270). Under a chart it is a shape that is drawn on the
    /// chart (spec 16 section 5.12), whose IDs are those of the drawing of the chart.
    /// </summary>
    private sealed class ShapeStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Shape;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not (SlideBase or Chart))
            {
                return RefStepResult.NotApplicable;
            }

            return TreeOf(parent)?.FindById(refStep.Id) is { } shape
                ? RefStepResult.Found(shape)
                : RefStepResult.Failed(RefErrorReason.NotFound, "The " + (parent is Chart ? "chart" : "page") + " has no shape with ID " + Number(refStep.Id) + ".");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            // The shape belongs to the tree of the page (the caller walks up from the shape) and its ID finds it: the tree that
            // issued the ID is the page's, or, for an ID that was read from a file, a lookup confirms it.
            if (node is Shape shape && shape.HasId && TreeOf(parent) is { } tree
                && (ReferenceEquals(shape.IdTree, tree) || ReferenceEquals(tree.FindById(shape.Id), shape)))
            {
                refStep = RefStep.Shape(shape.Id);
                return true;
            }

            refStep = default;
            return false;
        }

        private static ShapeTree? TreeOf(object parent)
        {
            return parent switch
            {
                SlideBase page => page.Shapes,
                Chart chart => chart.UserShapes?.Tree,
                _ => null,
            };
        }
    }

    /// <summary>
    /// <c>cell:r&lt;row&gt;c&lt;column&gt;</c> under a table (spec 13 section 12.2): the cell at that zero-based grid position. A continuation cell of a complete merged area resolves
    /// to the origin of the area, so the canonical ref of a cell is that of its origin and a continuation cell has no ref of its own.
    /// </summary>
    private sealed class CellStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Cell;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not Table table)
            {
                return RefStepResult.NotApplicable;
            }

            int rows = table.Rows.Count;
            int columns = table.Columns.Count;
            if (refStep.Index >= rows)
            {
                return RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "The table has " + Count(rows, "row", "rows"));
            }

            return refStep.Column >= columns
                ? RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "The table has " + Count(columns, "column", "columns"))
                : RefStepResult.Found(table[refStep.Index, refStep.Column].MergeOrigin);
        }

        // A cell that a merged area covers is addressed as its origin, which resolves to the origin: the cell itself has no ref.
        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is Table table && node is TableCell cell && cell.RowIndex >= 0 && ReferenceEquals(cell.Parent?.Parent, table) && ReferenceEquals(cell.MergeOrigin, cell))
            {
                refStep = RefStep.Cell(cell.RowIndex, cell.ColumnIndex);
                return true;
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>text</c> under a node that can hold a text body (a text shape or a table cell): the <see cref="TextBody"/>.</summary>
    private sealed class TextStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Text;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not ITextBodyOwner owner)
            {
                return RefStepResult.NotApplicable;
            }

            return owner.TextBody is { } body
                ? RefStepResult.Found(body)
                : RefStepResult.Failed(RefErrorReason.NotFound, "The " + parent.GetType().Name + " has no text body.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is ITextBodyOwner owner && node is TextBody body && ReferenceEquals(owner.TextBody, body))
            {
                refStep = RefStep.Text;
                return true;
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>para:&lt;i&gt;</c> under <c>text</c>: the zero-based paragraph of the body.</summary>
    private sealed class ParagraphStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Paragraph;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not TextBody body)
            {
                return RefStepResult.NotApplicable;
            }

            IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
            return refStep.Index < paragraphs.Count
                ? RefStepResult.Found(paragraphs[refStep.Index])
                : RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "The text body has " + Count(paragraphs.Count, "paragraph", "paragraphs"));
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is TextBody body && node is Paragraph paragraph)
            {
                IReadOnlyList<Paragraph> paragraphs = body.Paragraphs;
                for (int i = 0; i < paragraphs.Count; i++)
                {
                    if (ReferenceEquals(paragraphs[i], paragraph))
                    {
                        refStep = RefStep.Paragraph(i);
                        return true;
                    }
                }
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>run:&lt;j&gt;</c> under <c>para:</c>: the zero-based item of <see cref="Paragraph.Items"/> (runs, breaks, fields, math and preserved items all count).</summary>
    private sealed class RunStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Run;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not Paragraph paragraph)
            {
                return RefStepResult.NotApplicable;
            }

            IReadOnlyList<InlineItem> items = paragraph.Items;
            return refStep.Index < items.Count
                ? RefStepResult.Found(items[refStep.Index])
                : RefStepResult.Failed(
                    RefErrorReason.IndexOutOfRange,
                    "The paragraph has " + Count(items.Count, "inline item (run, break, field or math)", "inline items (runs, breaks, fields and math)"));
        }

        // A math item is addressed as math:<k>, which does not move when runs are inserted; every other item as run:<j>.
        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is Paragraph paragraph && node is InlineItem and not MathItem)
            {
                IReadOnlyList<InlineItem> items = paragraph.Items;
                for (int i = 0; i < items.Count; i++)
                {
                    if (ReferenceEquals(items[i], node))
                    {
                        refStep = RefStep.Run(i);
                        return true;
                    }
                }
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>math:&lt;k&gt;</c> under <c>para:</c>: the zero-based <see cref="MathItem"/> among the paragraph's math items.</summary>
    private sealed class MathStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Math;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not Paragraph paragraph)
            {
                return RefStepResult.NotApplicable;
            }

            int seen = 0;
            foreach (InlineItem item in paragraph.Items)
            {
                if (item is MathItem math)
                {
                    if (seen == refStep.Index)
                    {
                        return RefStepResult.Found(math);
                    }

                    seen++;
                }
            }

            return RefStepResult.Failed(RefErrorReason.IndexOutOfRange, "The paragraph has " + Count(seen, "math item", "math items"));
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is Paragraph paragraph && node is MathItem)
            {
                int seen = 0;
                foreach (InlineItem item in paragraph.Items)
                {
                    if (ReferenceEquals(item, node))
                    {
                        refStep = RefStep.WithIndex(RefStepKind.Math, seen);
                        return true;
                    }

                    if (item is MathItem)
                    {
                        seen++;
                    }
                }
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>comment:&lt;RefNumber&gt;</c> under a slide: the comment or reply of the slide with that <see cref="Comment.RefNumber"/>.</summary>
    private sealed class CommentStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Comment;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not Slide slide)
            {
                return RefStepResult.NotApplicable;
            }

            if (slide.CommentsOrNull is { } comments)
            {
                foreach (Comment comment in comments.EnumerateDepthFirst())
                {
                    if (comment.RefNumber > 0 && (uint)comment.RefNumber == refStep.Id)
                    {
                        return RefStepResult.Found(comment);
                    }
                }
            }

            return RefStepResult.Failed(RefErrorReason.NotFound, "The slide has no comment with number " + Number(refStep.Id) + ".");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is Slide slide && node is Comment comment && comment.RefNumber > 0 && ReferenceEquals(comment.Slide, slide))
            {
                refStep = RefStep.WithId(RefStepKind.Comment, (uint)comment.RefNumber);
                return true;
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>timing</c> under a slide, layout or master: its <see cref="SlideTiming"/>.</summary>
    private sealed class TimingStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Timing;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            (bool applies, SlideTiming? timing) = parent switch
            {
                Slide slide => (true, slide.Timing),
                SlideLayout layout => (true, layout.Timing),
                SlideMaster master => (true, master.Timing),
                _ => (false, null),
            };
            if (!applies)
            {
                return RefStepResult.NotApplicable;
            }

            return timing is not null
                ? RefStepResult.Found(timing)
                : RefStepResult.Failed(RefErrorReason.NotFound, "The " + parent.GetType().Name + " has no animation timing.");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            SlideTiming? timing = parent switch
            {
                Slide slide => slide.Timing,
                SlideLayout layout => layout.Timing,
                SlideMaster master => master.Timing,
                _ => null,
            };
            if (timing is not null && ReferenceEquals(timing, node))
            {
                refStep = RefStep.Create(RefStepKind.Timing);
                return true;
            }

            refStep = default;
            return false;
        }
    }

    /// <summary><c>node:&lt;p:cTn@id&gt;</c> under <c>timing</c>: the <see cref="TimeNode"/> with that ID.</summary>
    private sealed class TimeNodeStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Node;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not SlideTiming timing)
            {
                return RefStepResult.NotApplicable;
            }

            // Under timing the key is the decimal p:cTn@id; a SmartArt-style key such as {5A2E...} names no time node.
            string key = refStep.Key!;
            return uint.TryParse(key, NumberStyles.None, CultureInfo.InvariantCulture, out uint id)
                && Number(id) == key
                && timing.FindNode(id) is { } node
                ? RefStepResult.Found(node)
                : RefStepResult.Failed(RefErrorReason.NotFound, "The timing has no time node with ID " + key + ".");
        }

        public bool TryGetStep(object parent, object node, out RefStep refStep)
        {
            if (parent is SlideTiming timing && node is TimeNode timeNode && timeNode.Timing.HasId
                && ReferenceEquals(timing.FindNode(timeNode.Timing.Id), timeNode))
            {
                refStep = RefStep.WithKey(RefStepKind.Node, Number(timeNode.Timing.Id));
                return true;
            }

            refStep = default;
            return false;
        }
    }
}
