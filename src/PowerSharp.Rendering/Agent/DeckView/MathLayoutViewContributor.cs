// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Equations;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Fonts;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering;

/// <summary>
/// The Layout fields of the equations of a paragraph (spec 19 section 12.1, FR-MTH-400): <c>mathLayout</c>, one entry for each equation in
/// the order of the <c>math</c> array: {<c>ref</c>, <c>widthPt</c>, <c>ascentPt</c>, <c>descentPt</c>, <c>overflows</c>}. An equation on a
/// line that the box hides has only its <c>ref</c> and <c>overflows</c>.
/// </summary>
/// <param name="fonts">The fonts, or <see langword="null"/> for those of the system.</param>
internal sealed class MathLayoutViewContributor(IFontProvider? fonts) : DeckViewContributor<Paragraph>
{
    // Layout computes in single precision; a box that fills its area is inside it.
    private const float Tolerance = 0.5f;

    private static readonly DeckViewField s_layout = new("mathLayout", DetailLevel.Layout);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_layout];

    protected override void ContributeCore(Paragraph node, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Layout
            || !node.Items.Any(static item => item is MathItem)
            || node.Owner is not TextBody body
            || PlacedText.TryCreate(body, SharedFonts.For(body.Presentation, fonts), CancellationToken.None) is not { } placed)
        {
            return;
        }

        int index = 0;
        while (!ReferenceEquals(body.Paragraphs[index], node))
        {
            index++;
        }

        // The layout places one box for every equation and preserved item, in the order of the paragraph; hidden lines have none.
        PositionedInlineObject[] objects = [.. placed.Layout.InlineObjects.Where(box => box.ParagraphIndex == index)];
        var entries = new List<DeckViewValue>();
        int next = 0;
        int math = 0;
        foreach (InlineItem item in node.Items)
        {
            if (item is not (MathItem or PreservedInline))
            {
                continue;
            }

            PositionedInlineObject? box = next < objects.Length ? objects[next] : null;
            next++;
            if (item is not MathItem)
            {
                continue;
            }

            var members = new List<KeyValuePair<string, DeckViewValue>>(5)
            {
                new("ref", DeckViewValue.FromRef(builder.Ref.Append(RefStep.WithIndex(RefStepKind.Math, math++)))),
            };
            if (box is not null)
            {
                members.Add(new("widthPt", Points(box.Bounds.Width)));
                members.Add(new("ascentPt", Points(box.BaselinePt - box.Bounds.Top)));
                members.Add(new("descentPt", Points(box.Bounds.Bottom - box.BaselinePt)));
            }

            members.Add(new("overflows", DeckViewValue.FromBoolean(box is null || Overflows(box.Bounds, placed))));
            entries.Add(TextLayoutViewContributor.Object([.. members]));
        }

        _ = builder.Set(s_layout, DeckViewValue.FromArray(entries));
    }

    // The box in the frame of the text rectangle against the rectangle inside the insets.
    private static bool Overflows(RectangleF bounds, PlacedText placed)
    {
        Matrix3x2 frame = placed.Layout.FrameTransform;
        var a = Vector2.Transform(new Vector2(bounds.Left, bounds.Top), frame);
        var b = Vector2.Transform(new Vector2(bounds.Right, bounds.Bottom), frame);
        TextBoxSettings box = placed.Input.Box;
        SizeF area = placed.Input.TextRectangle;
        return Math.Min(a.X, b.X) < box.InsetLeftPt - Tolerance
            || Math.Max(a.X, b.X) > area.Width - box.InsetRightPt + Tolerance
            || Math.Min(a.Y, b.Y) < box.InsetTopPt - Tolerance
            || Math.Max(a.Y, b.Y) > area.Height - box.InsetBottomPt + Tolerance;
    }

    private static DeckViewValue Points(float value)
    {
        return DeckViewValue.FromNumber(Math.Round(value, 1, MidpointRounding.ToEven));
    }
}
