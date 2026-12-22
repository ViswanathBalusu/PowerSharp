// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>How much text a placeholder holds at its default size.</summary>
/// <param name="Characters">The number of characters.</param>
/// <param name="Lines">The number of lines.</param>
public readonly record struct PlaceholderCapacity(int Characters, int Lines);

/// <summary>Estimates how much text a placeholder holds (FR-AIX-120).</summary>
/// <remarks>
/// <see cref="CapacityEstimator.Heuristic"/> needs no fonts. The package PowerSharp.Rendering has one that lays text out. An estimator can be used by
/// several threads at a time.
/// </remarks>
public interface IPlaceholderCapacityEstimator
{
    /// <summary>Estimates the capacity of a placeholder of a layout. The text that is in it does not count.</summary>
    /// <param name="placeholder">The placeholder, which can hold text and has a size.</param>
    /// <param name="cancellationToken">A token that cancels the estimate.</param>
    /// <returns>The capacity, or <see langword="null"/> when it cannot be estimated.</returns>
    PlaceholderCapacity? Estimate(Shape placeholder, CancellationToken cancellationToken);
}

/// <summary>The capacity estimate that needs no fonts.</summary>
public static class CapacityEstimator
{
    private const double CharacterWidth = 0.5;
    private const double LineHeight = 1.2;

    /// <summary>
    /// Gets the estimator that takes a character as half as wide as the font size and a line as 1.2 times as high. It uses the bounds, insets and columns of the
    /// placeholder and the font size and left margin of its first level. Real fonts give up to about a quarter more or less.
    /// </summary>
    public static IPlaceholderCapacityEstimator Heuristic { get; } = new HeuristicEstimator();

    private sealed class HeuristicEstimator : IPlaceholderCapacityEstimator
    {
        public PlaceholderCapacity? Estimate(Shape placeholder, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(placeholder);
            cancellationToken.ThrowIfCancellationRequested();
            if (placeholder is not ITextBodyOwner { TextBody: { } body })
            {
                return null;
            }

            Rect2D bounds = placeholder.GetSlideBounds(BoundsKind.Frame);
            EffectiveTextBodyProperties box = body.GetEffective();
            EffectiveParagraphProperties level = body.ListStyle.Materialize(0, placeholder);
            double size = level.DefaultRun.Size.ToPoints();
            double width = (bounds.Width - box.InsetLeft - box.InsetRight).ToPoints();
            double height = (bounds.Height - box.InsetTop - box.InsetBottom).ToPoints();
            if (box.VerticalType is not (VerticalTextKind.Horizontal or VerticalTextKind.Unknown))
            {
                (width, height) = (height, width);
            }

            int columns = Math.Max(box.ColumnCount, 1);
            width = ((width - ((columns - 1) * box.ColumnSpacing.ToPoints())) / columns) - level.MarginLeft.ToPoints() - level.MarginRight.ToPoints();
            if (!(size > 0 && width > 0 && height > 0))
            {
                return default(PlaceholderCapacity);
            }

            // The small addition keeps a whole number that the division made a little smaller.
            double lines = Math.Floor((height / (LineHeight * size)) + 1e-6) * columns;
            double characters = Math.Floor((width / (CharacterWidth * size)) + 1e-6);
            return characters < 1 ? default(PlaceholderCapacity) : new PlaceholderCapacity(ToCount(lines * characters), ToCount(lines));
        }

        private static int ToCount(double value)
        {
            return (int)Math.Min(value, int.MaxValue);
        }
    }
}
