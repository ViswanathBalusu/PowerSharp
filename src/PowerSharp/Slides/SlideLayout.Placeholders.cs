// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Linq;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp;

// Adding placeholders to a layout and moving a layout to another master (spec 07 section 3.4, T07.10.05).
public sealed partial class SlideLayout
{
    private const uint FirstAddedIndex = 10;

    /// <summary>
    /// Adds a placeholder on top of the shapes of the layout (FR-DOM-052, spec 07 section 6.12). Its <c>idx</c> is one greater than the greatest on the layout and at
    /// least 10. Slides that already use the layout do not get an item for it. The call is one change.
    /// </summary>
    /// <param name="kind">What the placeholder holds.</param>
    /// <param name="bounds">Its frame on the slide.</param>
    /// <param name="customPrompt">The text that an empty item of the placeholder shows, or <see langword="null"/> for the usual one.</param>
    /// <returns>The placeholder shape.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="kind"/> is not a member, or a value of <paramref name="bounds"/> is out of range.</exception>
    /// <exception cref="ArgumentException"><paramref name="customPrompt"/> holds a character that XML 1.0 does not allow or an unpaired surrogate.</exception>
    public Shape AddPlaceholder(PlaceholderKind kind, Rect2D bounds, string? customPrompt = null)
    {
        (PlaceholderType type, PlaceholderOrientation orientation) = PlaceholderKindMap.Of(kind);
        uint greatest = Shapes.Descendants().Select(static shape => shape.Placeholder?.Index ?? 0).Where(static index => index != Placeholder.NoLayoutCounterpart).DefaultIfEmpty().Max();
        var marker = new Placeholder(type, Math.Max(greatest + 1, FirstAddedIndex), orientation, HasCustomPrompt: customPrompt is not null);

        // The shape is complete before it joins the layout but for the name, which holds the ID that joining gives it.
        var shape = new AutoShape { Placeholder = marker };
        shape.Locks = ShapeLockFlags.Grouping & shape.SupportedLocks;
        shape.Transform = new DeclaredTransform(new Point2D(bounds.X, bounds.Y), new Size2D(bounds.Width, bounds.Height), null, null, null);
        TextBody body = TextBodyOwner.Ensure(shape);
        if (orientation == PlaceholderOrientation.Vertical)
        {
            body.Properties.VerticalType = VerticalTextKind.EastAsianVertical;
        }

        if (customPrompt is not null)
        {
            body.SetText(customPrompt);
        }

        using var batch = ChangeBatch.Begin(this);
        Shapes.Shapes.Add(shape);
        shape.Name = SlideFactory.NameOf(marker) + " " + (shape.Id - 1).ToString(CultureInfo.InvariantCulture);
        return shape;
    }

    /// <summary>
    /// Makes the layout the last one of another master of the presentation (FR-DOM-051). Its placeholders then inherit from the placeholders of that master with the same
    /// type (spec 07 section 6.1), and the slides that use it follow it. Nothing happens when the layout is on the master already. The call is one change.
    /// </summary>
    /// <param name="target">A master of the presentation.</param>
    /// <exception cref="ArgumentNullException"><paramref name="target"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="target"/> is not one of the masters of the presentation.</exception>
    /// <exception cref="InvalidOperationException">The layout is on no master, or is the only layout of its master.</exception>
    public void MoveToMaster(SlideMaster target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (!HomePresentation.Masters.Contains(target))
        {
            throw new ArgumentException("The master is not one of the masters of the presentation.", nameof(target));
        }

        SlideMaster source = Master ?? throw new InvalidOperationException("Cannot move " + DiagnosticName + ": it is on no master.");
        if (ReferenceEquals(source, target))
        {
            return;
        }

        if (source.Layouts.Count == 1)
        {
            throw new InvalidOperationException("Cannot move " + DiagnosticName + ": a master keeps at least one layout.");
        }

        using var batch = ChangeBatch.Begin(this);
        _ = source.Layouts.DetachItem(this);
        target.Layouts.AttachLast(this);
        if (ThemeOverride?.Fonts is null)
        {
            SmartArtThemeFonts.OnReplaced(this, source.ThemeOrNull?.Fonts, target.ThemeOrNull?.Fonts);
        }
    }
}
