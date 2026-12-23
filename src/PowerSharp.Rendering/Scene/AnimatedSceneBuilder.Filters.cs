// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Animation;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Animation;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Scene;

/// <content>Opacity and filters (RR-ANI-004, RR-ANI-006, RR-ANI-013).</content>
internal sealed partial class AnimatedSceneBuilder
{
    /// <summary>
    /// Opens one layer for the opacity of a target and its filter. As measured in PowerPoint, a filter runs along the edges of the slide, over the box around everything that the target draws where it is declared, and then goes with its motion, scale
    /// and rotation.
    /// </summary>
    private void OpenLayers<T>(AnimatedState state, T target, Func<T, RectangleF> getBox)
    {
        DisplayListBuilder builder = _page.Builder;
        double opacity = Math.Clamp(state.Opacity, 0, 1);
        if (state.Filter is not { Progress: < 1 } filter)
        {
            PushOpacity(opacity);
            return;
        }

        if (SoftFilters.IsSoft(filter.Kind))
        {
            RectangleF box = getBox(target);
            int count = box is { Width: > 0, Height: > 0 } ? SoftFilters.CountMasks(filter) : 0;
            for (int i = 0; i < count; i++)
            {
                DisplayListBuilder mask = builder.BeginSubList();
                mask.PushTransform(Matrix3x2.CreateTranslation(box.X, box.Y));
                SoftFilters.Paint(filter, new SizeF(box.Width, box.Height), mask, i);
                mask.PopTransform();
                builder.PushLayer(new LayerParams(i == 0 ? (float)opacity : 1, isolated: true, mask: SoftMask.CreateAlpha(mask.EndSubList())));
            }

            return;
        }

        if (filter.Kind is FilterKind.Dissolve or FilterKind.Pixelate or FilterKind.RandomBar or FilterKind.Slide or FilterKind.Stretch)
        {
            RectangleF box = getBox(target);
            RevealMask mask = SoftFilters.GetRandomMask(filter, new SizeF(box.Width, box.Height));
            var toSlide = Matrix3x2.CreateTranslation(box.X, box.Y);
            Path region = mask.Region ?? TransitionFrame.Rectangle(0, 0, box.Width, box.Height);
            builder.PushClip(builder.AddPath(PathTransform.Transform(region, toSlide)), FillRule.EvenOdd);

            // The target is drawn as a whole before it is cut, so that the edges of the region are blended once.
            builder.PushLayer(new LayerParams((float)opacity, isolated: true));
            if (!mask.Placement.IsIdentity)
            {
                builder.PushTransform(Matrix3x2.CreateTranslation(-box.X, -box.Y) * mask.Placement * toSlide);
            }

            return;
        }

        // Fade, an image as a mask, which the file does not have, and what is not known.
        PushOpacity(opacity * filter.Progress);

        void PushOpacity(double value)
        {
            if (value < 1)
            {
                builder.PushLayer(new LayerParams((float)value, isolated: true));
            }
        }
    }

    // What the shape draws, with its text where that leaves the shape.
    private static RectangleF GetBox(ElementContext element)
    {
        RectangleF box = VisualBounds.GetDrawn(element);
        return element.Shape is AutoShape && element.TextBody is { } body && PlaceholderFilter.HasContent(body) && TextBodyEmitter.GetBounds(element) is { } text && text.IsFinite ? VisualBounds.Unite(box, text) : box;
    }
}
