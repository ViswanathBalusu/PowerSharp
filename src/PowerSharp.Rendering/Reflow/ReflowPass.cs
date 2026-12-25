// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Reflow;

/// <summary>
/// The whole reflow of a deck to another slide size (T40.18.03, FR-ENH-121): <see cref="ShapeReflower"/> moves the shapes, then the text of the slides is laid out in its new place, and the shapes that
/// stand badly are reported.
/// </summary>
/// <remarks>
/// Text with autofit gets new values for its new place, and a shape that follows its text gets a new size. Text without autofit that fitted and does not fit any more gets normal autofit; text that did
/// not fit before stays as it is, because its author has seen that. The prompts of masters and layouts are left alone. A shape is reported when more than a tenth of its area lies outside the slide or over
/// a placeholder. The area is that of the upright rectangle around the shape, a group counts as a whole, and a connector, which has no area, is never over a placeholder.
/// </remarks>
internal static class ReflowPass
{
    private const double Tolerated = 0.1;

    /// <summary>Changes the slide size and brings everything to its new place, as one change that undo takes back as a whole.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="size">The new size.</param>
    /// <param name="fonts">The fonts that measure the text.</param>
    /// <param name="cancellationToken">Cancels before the first change. Later the text is still laid out, so that no deck stays half changed.</param>
    /// <returns>What was done and which shapes stand badly.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not from 914,400 to 51,206,400 EMU, or the preset is not a member of its enumeration.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled before the first change.</exception>
    public static ReflowReport Reflow(Presentation presentation, SlideSize size, IFontProvider fonts, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(fonts);
        TextBody[] fitting = [.. Bodies(presentation).Where(body => body.GetEffective().Autofit is not (Autofit.Normal or Autofit.Shape) && Fits(body, fonts, cancellationToken))];
        var before = Unplaced(presentation).Select(static item => (item.Shape, item.Placeholder)).ToHashSet();
        cancellationToken.ThrowIfCancellationRequested();

        int refitted = 0;
        PresentationVersion stamp = presentation.VersionStamp;
        using (MutationScope.Begin(stamp))
        {
            stamp.BeginBatch();
            try
            {
                ShapeReflower.Reflow(presentation, size);

                // The version stands still while a batch is open, and what was computed for it is kept: a version of its own makes the new places and values seen.
                stamp.EnterBatchVersion();
                foreach (TextBody body in fitting.Where(body => !Fits(body, fonts, CancellationToken.None)))
                {
                    body.Properties.Autofit = new Autofit.Normal();
                }

                stamp.EnterBatchVersion();

                foreach (TextBody body in Bodies(presentation))
                {
                    if (AutofitWriter.Compute(body, fonts, CancellationToken.None) is { IsNeeded: true } change)
                    {
                        change.Write();
                        refitted++;
                    }
                }
            }
            finally
            {
                stamp.EndBatch(presentation, changed: false);
            }
        }

        return new ReflowReport(
            refitted,
            [.. Unplaced(presentation).Select(item => new UnplacedShape(ElementRef.Of(item.Shape), item.Placeholder is null ? null : ElementRef.Of(item.Placeholder), item.Share, before.Contains((item.Shape, item.Placeholder))))]);
    }

    private static IEnumerable<TextBody> Bodies(Presentation presentation)
    {
        return presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).OfType<AutoShape>().Select(static shape => shape.TextBody).OfType<TextBody>();
    }

    private static bool Fits(TextBody body, IFontProvider fonts, CancellationToken cancellationToken)
    {
        return TextFrame.Of(body, cancellationToken) is not { } frame || frame.LayOut(fonts, LayoutAutofit.None, cancellationToken).Overflow.Fits;
    }

    private static IEnumerable<(Shape Shape, Shape? Placeholder, double Share)> Unplaced(Presentation presentation)
    {
        var page = new Box(0, 0, presentation.SlideSize.Width.Emu, presentation.SlideSize.Height.Emu);
        foreach (Slide slide in presentation.Slides)
        {
            (Shape Shape, Box Box)[] shapes = [.. slide.Shapes.Shapes.Select(static shape => (shape, Box.Of(shape)))];
            for (int i = 0; i < shapes.Length; i++)
            {
                (Shape shape, Box box) = shapes[i];
                double outside = 1 - box.ShareIn(page);
                if (outside > Tolerated)
                {
                    yield return (shape, null, outside);
                }

                if (shape is Connector || box.IsFlat)
                {
                    continue;
                }

                // Two placeholders over each other are one matter: the upper one is reported.
                (Shape? placeholder, double share) = shapes
                    .Where((other, index) => index != i && other.Shape is { Placeholder: not null } and not GroupShape && (shape.Placeholder is null || index < i))
                    .Select(other => ((Shape?)other.Shape, box.ShareIn(other.Box)))
                    .OrderByDescending(static other => other.Item2)
                    .FirstOrDefault();
                if (share > Tolerated)
                {
                    yield return (shape, placeholder, share);
                }
            }
        }
    }

    // An upright rectangle in EMU.
    private readonly record struct Box(double Left, double Top, double Right, double Bottom)
    {
        public bool IsFlat => Right <= Left || Bottom <= Top;

        public static Box Of(Shape shape)
        {
            PowerSharp.Shapes.ShapeFrame frame = shape.GetEffectiveFrame().Value;
            (double sin, double cos) = DeterministicMath.SinCos(frame.Rotation.Degrees * Math.PI / 180);
            (double width, double height) = (frame.Extent.Width.Emu, frame.Extent.Height.Emu);
            double x = frame.Offset.X.Emu + (width / 2);
            double y = frame.Offset.Y.Emu + (height / 2);
            double halfWidth = ((Math.Abs(cos) * width) + (Math.Abs(sin) * height)) / 2;
            double halfHeight = ((Math.Abs(sin) * width) + (Math.Abs(cos) * height)) / 2;

            // Whole EMU, so that the noise of the trigonometry does not count.
            return new Box(Math.Round(x - halfWidth), Math.Round(y - halfHeight), Math.Round(x + halfWidth), Math.Round(y + halfHeight));
        }

        // The part of this box that lies in the other one. A line counts by its length.
        public double ShareIn(Box other)
        {
            return Share(Left, Right, other.Left, other.Right) * Share(Top, Bottom, other.Top, other.Bottom);
        }

        private static double Share(double start, double end, double from, double to)
        {
            return start < end ? Math.Max(0, Math.Min(end, to) - Math.Max(start, from)) / (end - start) : start >= from && start <= to ? 1 : 0;
        }
    }
}
