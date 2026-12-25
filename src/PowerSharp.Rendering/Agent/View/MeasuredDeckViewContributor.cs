// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Rendering.Lint;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.View;

/// <summary>Adds the <see cref="MeasuredFields"/>. What a scene does not have, or not with finite numbers, is left out (FR-SCN-521).</summary>
internal static class MeasuredDeckViewContributor
{
    /// <summary>Creates the contributors for slides and for shapes.</summary>
    /// <param name="scenes">The scenes, which the caller disposes of after the view was made.</param>
    internal static IDeckViewContributor[] Create(SceneLintContext scenes)
    {
        return [new SlideContributor(scenes), new ShapeContributor(scenes)];
    }

    private sealed class SlideContributor(SceneLintContext scenes) : DeckViewContributor<Slide>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } = [MeasuredFields.BackgroundGraphicsHidden, MeasuredFields.RenderComplexity];

        public override bool Measures => true;

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            if (!node.ShowMasterShapes)
            {
                _ = builder.Set(MeasuredFields.BackgroundGraphicsHidden, DeckViewValue.FromBoolean(true));
            }

            if (builder.Includes(MeasuredFields.RenderComplexity))
            {
                _ = builder.Set(MeasuredFields.RenderComplexity, MeasuredFields.Complexity(scenes.GetComplexity(node, CancellationToken.None)));
            }
        }
    }

    private sealed class ShapeContributor(SceneLintContext scenes) : DeckViewContributor<Shape>
    {
        public override IReadOnlyList<DeckViewField> Fields { get; } =
        [
            MeasuredFields.VisualBounds, MeasuredFields.OffSlideFraction, MeasuredFields.OccludedBy, MeasuredFields.TextOverflow, MeasuredFields.MinFontSize, MeasuredFields.BlackWhite,
        ];

        public override bool Measures => true;

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (node.BlackWhiteMode is { } mode)
            {
                _ = builder.Set(MeasuredFields.BlackWhite, MeasuredFields.Mode(mode));
            }

            // The shapes of masters, layouts and notes pages are not on a slide of their own.
            if (!builder.Includes(MeasuredFields.VisualBounds) || node.FindAncestor<Slide>() is not { } slide)
            {
                return;
            }

            SceneLintSlide scene = scenes.GetSlide(slide, CancellationToken.None);
            if (scene.Metrics.Find(builder.Ref) is not { VisualBounds.IsFinite: true, GeometryBounds.IsFinite: true } element)
            {
                return;
            }

            _ = builder.Set(MeasuredFields.VisualBounds, MeasuredFields.Box(element.VisualBounds, scene.PageSize));
            if (float.IsFinite(element.OffPageFraction))
            {
                _ = builder.Set(MeasuredFields.OffSlideFraction, DeckViewValue.FromNumber(MeasuredFields.Round(element.OffPageFraction, 4)));
            }

            _ = builder.Set(MeasuredFields.OccludedBy, MeasuredFields.Refs(Occlusion.Find(scene, element, MeasuredFields.OccludedShare)));
            if (element.Text is not { } text)
            {
                return;
            }

            if (float.IsFinite(text.OverflowPoints))
            {
                _ = builder.Set(MeasuredFields.TextOverflow, MeasuredFields.Overflow(text));
            }

            // Text without glyphs has no size.
            if (float.IsFinite(text.MinFontSize) && text.MinFontSize > 0)
            {
                _ = builder.Set(MeasuredFields.MinFontSize, DeckViewValue.FromNumber(MeasuredFields.Round(text.MinFontSize, 1)));
            }
        }
    }
}
