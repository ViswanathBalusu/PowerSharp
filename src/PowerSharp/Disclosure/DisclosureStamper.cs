// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Disclosure;

/// <summary>Puts a visible text on the slides that show AI-generated content, and takes it away again (spec 40 FR-ENH-163, T40.24.04).</summary>
public static class DisclosureStamper
{
    /// <summary>The name of the text box.</summary>
    public const string ShapeName = "AI disclosure";

    /// <summary>The tag of the text box, by which it is found also when somebody renamed it.</summary>
    internal const string TagName = "POWERSHARP.AIDISCLOSURE";

    // The height of a line with the space above and below, in font sizes.
    private const double LineHeights = 1.5;

    /// <summary>
    /// Puts the disclosure on every slide that <see cref="AiContentMarking.FindSlides"/> lists, as one change. A slide that has it already gets the new text and place on the same
    /// text box, so stamping twice is the same as stamping once. Disclosures on slides without AI-generated content stay.
    /// </summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The text and the place, or <see langword="null"/> for the default ones.</param>
    /// <returns>The text boxes, one for each slide with AI-generated content.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An option has an invalid value.</exception>
    public static IReadOnlyList<AutoShape> Stamp(Presentation presentation, DisclosureOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        options ??= DisclosureOptions.Default;
        options.Validate();
        var stamped = new List<AutoShape>();
        IReadOnlyList<Slide> slides = AiContentMarking.FindSlides(presentation);
        if (slides.Count > 0)
        {
            ImportTransaction.Run(presentation, transaction =>
            {
                foreach (Slide slide in slides)
                {
                    stamped.Add(Stamp(slide, options));
                }
            });
        }

        return stamped;
    }

    /// <summary>Removes the disclosures that <see cref="Stamp(Presentation, DisclosureOptions?)"/> made, from every slide and as one change.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <returns>The number of removed text boxes.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    public static int Remove(Presentation presentation)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        Shape[] found = [.. presentation.Slides.SelectMany(static slide => slide.Shapes.Descendants()).Where(IsStamp)];
        if (found.Length > 0)
        {
            ImportTransaction.Run(presentation, transaction =>
            {
                foreach (Shape shape in found)
                {
                    _ = shape.ParentCollection?.Remove(shape);
                }
            });
        }

        return found.Length;
    }

    /// <summary>Tells whether a shape is a disclosure of this class.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The answer.</returns>
    internal static bool IsStamp(Shape shape)
    {
        return shape is AutoShape && (shape.Name == ShapeName || shape.ExistingCustomData is { Tags: { Count: > 0 } tags } && tags.Contains(TagName));
    }

    /// <summary>Gives the frame of the text on a slide of a size. It is inside the slide also when the margin and the text are too large for it.</summary>
    /// <param name="size">The size of the slides.</param>
    /// <param name="options">The options.</param>
    /// <returns>The frame.</returns>
    internal static Rect2D FrameOf(SlideSize size, DisclosureOptions options)
    {
        long margin = Math.Min(options.Margin.Emu, Math.Min(size.Width.Emu, size.Height.Emu) / 4);
        long width = size.Width.Emu - (2 * margin);
        long height = Math.Min((long)Math.Round(options.FontSize.Emu * LineHeights), size.Height.Emu - (2 * margin));
        long top = options.Position switch
        {
            RectAlignment.TopLeft or RectAlignment.Top or RectAlignment.TopRight => margin,
            RectAlignment.Left or RectAlignment.Center or RectAlignment.Right => (size.Height.Emu - height) / 2,
            _ => size.Height.Emu - margin - height,
        };
        return new Rect2D(new Length(margin), new Length(top), new Length(width), new Length(height));
    }

    /// <summary>Gives the alignment of the text in its frame, which is as wide as the slide so that no text of any length has to be measured.</summary>
    /// <param name="position">The position.</param>
    /// <returns>The alignment.</returns>
    internal static TextAlignment AlignmentOf(RectAlignment position)
    {
        return position switch
        {
            RectAlignment.TopLeft or RectAlignment.Left or RectAlignment.BottomLeft => TextAlignment.Left,
            RectAlignment.Top or RectAlignment.Center or RectAlignment.Bottom => TextAlignment.Center,
            _ => TextAlignment.Right,
        };
    }

    private static AutoShape Stamp(Slide slide, DisclosureOptions options)
    {
        Rect2D frame = FrameOf(slide.Presentation!.SlideSize, options);
        AutoShape? shape = slide.Shapes.Descendants().Where(IsStamp).OfType<AutoShape>().FirstOrDefault(shape => ReferenceEquals(shape.ParentCollection, slide.Shapes.Shapes));
        if (shape is null)
        {
            shape = slide.Shapes.Shapes.AddTextBox(frame, options.Text);
            shape.Name = ShapeName;
        }
        else
        {
            shape.Transform = new DeclaredTransform(new Point2D(frame.X, frame.Y), new Size2D(frame.Width, frame.Height), Angle.Zero, false, false);
            shape.EnsureTextBody().SetText(options.Text);
        }

        if (!shape.CustomData.Tags.Contains(TagName))
        {
            shape.CustomData.Tags.Add(TagName, "1");
        }

        shape.IsDecorative = true;
        shape.IsHidden = false;
        TextBody body = shape.EnsureTextBody();
        body.Properties.InsetLeft = Length.Zero;
        body.Properties.InsetTop = Length.Zero;
        body.Properties.InsetRight = Length.Zero;
        body.Properties.InsetBottom = Length.Zero;
        body.Properties.Anchor = TextAnchor.Center;
        body.Properties.Autofit = new Autofit.None();
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            paragraph.Properties.Alignment = AlignmentOf(options.Position);
            foreach (Run run in paragraph.Runs)
            {
                run.Properties.Size = options.FontSize;
                run.Properties.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Text1).WithAlpha(options.Opacity));
            }
        }

        return shape;
    }
}
