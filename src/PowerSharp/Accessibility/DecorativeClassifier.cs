// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;

namespace PowerSharp.Accessibility;

/// <summary>
/// Sorts the shapes of a slide that have no alternative text (spec 40 FR-ENH-224): those that are obviously decoration, and those of which somebody has to say what they show.
/// </summary>
/// <remarks>
/// Decoration are lines and connectors, shapes that cover less than 2% of the slide, and shapes behind all content that cover the whole slide. A shape that shows a picture, does something when it is
/// clicked or has a title for its alternative text is never decoration: it says something, and only a look at it tells what. A group of plain shapes is judged as one drawing, because its shapes say
/// nothing alone. Text and tables are read as they are.
/// </remarks>
internal static class DecorativeClassifier
{
    // The share of the slide below which a plain shape is decoration.
    private const double SmallShare = 0.02;

    /// <summary>Goes through a slide.</summary>
    /// <param name="slide">The slide.</param>
    /// <returns>The shapes that are decoration, and those that need alternative text, each from the back to the front.</returns>
    internal static (IReadOnlyList<Shape> Decorative, IReadOnlyList<Shape> NeedsAltText) Classify(Slide slide)
    {
        var decorative = new List<Shape>();
        var needs = new List<Shape>();
        if (slide.Presentation is not { } presentation)
        {
            return (decorative, needs);
        }

        var page = Rect2D.FromEdges(default, default, presentation.SlideSize.Width, presentation.SlideSize.Height);
        var triggers = new HashSet<Shape>(slide.Timing?.InteractiveSequences.Select(static sequence => sequence.TriggerShape).OfType<Shape>() ?? [], ReferenceEqualityComparer.Instance);

        // Until something is met that is content, a shape is behind all of it.
        bool isBehindContent = true;
        Visit(slide.Shapes.Shapes);
        return (decorative, needs);

        void Visit(ShapeCollection shapes)
        {
            foreach (Shape shape in shapes)
            {
                if (shape.IsHidden)
                {
                    continue;
                }

                if (shape.IsDecorative || !string.IsNullOrWhiteSpace(shape.AltText))
                {
                    isBehindContent &= shape.IsDecorative;
                    continue;
                }

                if (shape is GroupShape group && !IsDrawing(group))
                {
                    Visit(group.Shapes);
                    continue;
                }

                if (IsReadAsText(shape))
                {
                    isBehindContent = false;
                }
                else if (IsInvisible(shape))
                {
                    // Nobody misses anything.
                }
                else if (IsDecoration(shape))
                {
                    decorative.Add(shape);
                }
                else
                {
                    needs.Add(shape);
                    isBehindContent = false;
                }
            }
        }

        bool IsDecoration(Shape shape)
        {
            if (!IsPlain(shape) || IsActive(shape) || !string.IsNullOrWhiteSpace(shape.AltTextTitle))
            {
                return false;
            }

            Rect2D bounds = shape.GetSlideBounds();
            return IsLine(shape)
                || (double)bounds.Width.Emu * bounds.Height.Emu < SmallShare * page.Width.Emu * page.Height.Emu
                || (isBehindContent && bounds.Left <= page.Left && bounds.Top <= page.Top && bounds.Right >= page.Right && bounds.Bottom >= page.Bottom);
        }

        // A group counts as active when one of its shapes is.
        bool IsActive(Shape shape)
        {
            return HasActions(shape) || triggers.Contains(shape) || (shape is GroupShape group && group.Shapes.Any(IsActive));
        }
    }

    /// <summary>Gets the name of the kind of a shape, as a <c>DeckView</c> has it.</summary>
    internal static string KindOf(Shape shape)
    {
        return ContentContributor.KindToken(shape.Kind);
    }

    // An empty placeholder, or a shape without text, fill and line.
    private static bool IsInvisible(Shape shape)
    {
        return shape is AutoShape auto
            && (shape.Placeholder is not null || (auto.GetEffectiveFormat() is { Fill.Value: NoFill } format && !format.Line.IsVisible && !HasActions(shape)));
    }

    private static bool HasActions(Shape shape)
    {
        return shape.ClickAction is not null || shape.HoverAction is not null;
    }

    private static bool IsReadAsText(Shape shape)
    {
        return shape is Table || (shape is ITextBodyOwner owner && ReadingOrder.HasText(owner.TextBody));
    }

    // Whether a group has only plain shapes, none of them described, and so is one drawing.
    private static bool IsDrawing(GroupShape group)
    {
        return group.Shapes.All(static child =>
            child.IsHidden
            || (child.IsDecorative ? child is not GroupShape
                : string.IsNullOrWhiteSpace(child.AltText) && (child is GroupShape inner ? IsDrawing(inner) : IsPlain(child) && !IsReadAsText(child))));
    }

    // A shape that is drawn by its outline and fill alone.
    private static bool IsPlain(Shape shape)
    {
        return shape switch
        {
            GroupShape group => group.Shapes.All(static child => child.IsHidden || IsPlain(child)),
            Connector => true,
            AutoShape auto => auto.GetEffectiveFormat().Fill.Value is not (PictureFill or GroupFill),
            _ => false,
        };
    }

    private static bool IsLine(Shape shape)
    {
        return shape is Connector
            || (shape is AutoShape auto && auto.GetEffectiveGeometry().Value is PresetGeometry { Preset: PresetShape.Line or PresetShape.LineInverse })
            || (shape is GroupShape group && group.Shapes.All(static child => child.IsHidden || IsLine(child)));
    }
}
