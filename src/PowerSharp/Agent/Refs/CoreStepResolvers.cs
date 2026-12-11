// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Animation;
using PowerSharp.Equations;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Agent.Refs;

/// <summary>
/// The step resolvers of the core model that <see cref="RefResolver.Default"/> registers (spec 38 section 4.2, FR-AIX-101,
/// FR-AIX-210): <c>shape</c> (spec 09 section 12.2), <c>text</c>, <c>para</c> and <c>run</c> (spec 11 section 12.2), <c>math</c>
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
        new TextStep(),
        new ParagraphStep(),
        new RunStep(),
        new MathStep(),
        new CommentStep(),
        new TimingStep(),
        new TimeNodeStep(),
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

    /// <summary><c>shape:&lt;cNvPr@id&gt;</c> under a page: the shape of the page's tree with that ID, at any group depth (FR-SHP-270).</summary>
    private sealed class ShapeStep : IRefStepResolver
    {
        public RefStepKind Kind => RefStepKind.Shape;

        public RefStepResult Resolve(object parent, RefStep refStep)
        {
            if (parent is not SlideBase page)
            {
                return RefStepResult.NotApplicable;
            }

            return page.Shapes.FindById(refStep.Id) is { } shape
                ? RefStepResult.Found(shape)
                : RefStepResult.Failed(RefErrorReason.NotFound, "The page has no shape with ID " + Number(refStep.Id) + ".");
        }
    }

    /// <summary><c>text</c> under a node that can hold a text body (a text shape, later a table cell): the <see cref="TextBody"/>.</summary>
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
    }
}
