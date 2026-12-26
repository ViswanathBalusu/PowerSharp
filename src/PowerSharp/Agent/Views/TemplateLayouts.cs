// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>Describes the layouts of a presentation for a <see cref="TemplateView"/> (FR-AIX-020).</summary>
internal static class TemplateLayouts
{
    /// <summary>Describes all layouts, in master and layout order.</summary>
    internal static List<TemplateLayout> Describe(Presentation presentation, IPlaceholderCapacityEstimator capacity, CancellationToken cancellationToken)
    {
        var layouts = new List<TemplateLayout>();
        foreach (SlideMaster master in presentation.Masters)
        {
            foreach (SlideLayout layout in master.Layouts)
            {
                var placeholders = new List<TemplatePlaceholder>();
                foreach (Shape shape in layout.Shapes.Descendants())
                {
                    if (shape.Placeholder is { } placeholder)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        placeholders.Add(Describe(shape, placeholder, capacity, cancellationToken));
                    }
                }

                layouts.Add(new TemplateLayout
                {
                    Ref = ElementRef.Of(layout),
                    Name = layout.Name ?? string.Empty,
                    Type = layout.LayoutType,
                    Placeholders = placeholders,
                    Hint = UsageHintRules.GetHint(layout.LayoutType, placeholders.Select(static placeholder => placeholder.Role)),
                });
            }
        }

        return layouts;
    }

    private static TemplatePlaceholder Describe(Shape shape, Placeholder placeholder, IPlaceholderCapacityEstimator capacity, CancellationToken cancellationToken)
    {
        Rect2D frame = shape.GetSlideBounds(BoundsKind.Frame);
        Rect2D? bounds = frame.IsEmpty ? null : frame;
        Length? size = TakesText(placeholder.Type) && shape is ITextBodyOwner { TextBody: { } body }
            ? body.ListStyle.Materialize(0, shape).DefaultRun.Size
            : null;
        PlaceholderCapacity? fits = size is not null && bounds is not null ? capacity.Estimate(shape, cancellationToken) : null;
        return new TemplatePlaceholder
        {
            Role = placeholder.Type,
            Index = placeholder.EffectiveIndex,
            Bounds = bounds,
            Prompt = placeholder.HasCustomPrompt && (shape as ITextBodyOwner)?.TextBody?.GetPlainText() is { Length: > 0 } prompt ? prompt : null,
            FontSizePoints = size?.ToPoints(),
            CapacityCharacters = fits?.Characters,
            CapacityLines = fits?.Lines,
        };
    }

    // The text of the others is only the prompt to insert something else.
    private static bool TakesText(PlaceholderType role)
    {
        return role is not (PlaceholderType.Picture or PlaceholderType.ClipArt or PlaceholderType.Chart or PlaceholderType.Table
            or PlaceholderType.Diagram or PlaceholderType.Media or PlaceholderType.SlideImage);
    }
}
