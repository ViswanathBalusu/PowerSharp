// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

/// <summary>What <see cref="Presentation.SetSlideSize"/> does with the content of slides, layouts and masters (spec 07 section 6.4).</summary>
public enum SlideSizeScaling
{
    /// <summary>Shapes keep their places and sizes.</summary>
    DoNotScale = 0,

    /// <summary>Content is scaled so that it fits the new size.</summary>
    EnsureFit = 1,

    /// <summary>Content is scaled so that it fills the new size.</summary>
    Maximize = 2,
}

/// <content>Changing the slide size.</content>
public sealed partial class Presentation
{
    /// <summary>Changes the size of the slides and its preset, and with it, if asked, the places and sizes of the shapes (FR-DOM-081, FR-DOM-083).</summary>
    /// <param name="size">The new size; width and height are each from 914,400 to 51,206,400 EMU.</param>
    /// <param name="scaling">What happens to the content of the slides, layouts and masters. Notes and handouts are never scaled.</param>
    /// <remarks>
    /// <para>
    /// With <see cref="SlideSizeScaling.EnsureFit"/> the factor s is the smaller of the ratios of the new to the old width and height, with
    /// <see cref="SlideSizeScaling.Maximize"/> the larger one. A declared offset (x, y) of a top-level shape becomes (x·s + (W′ − W·s)/2, y·s + (H′ − H·s)/2) and a
    /// declared extent is multiplied by s, each rounded to the nearest EMU, ties away from zero (spec 07 section 6.4). The children of a group follow the group,
    /// whose child space stays; the children of a group without a transform are treated as top-level shapes. A component that a shape does not declare, as in an
    /// inheriting placeholder, stays inherited. Glued connectors are scaled like other shapes and are not routed again. Line widths do not change.
    /// </para>
    /// <para>
    /// Declared font sizes of runs, list styles and master text styles are multiplied by s, rounded to 1/100 pt and kept from 1 pt to 4000 pt; so are the column widths and
    /// row heights of tables, rounded to the nearest EMU. Inherited sizes follow what they inherit from.
    /// </para>
    /// <para>The call is one change that undo takes back as a whole.</para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is out of range, or a preset or <paramref name="scaling"/> is not a member of its enumeration.</exception>
    public void SetSlideSize(SlideSize size, SlideSizeScaling scaling = SlideSizeScaling.DoNotScale)
    {
        if (!SlideSize.IsSlideExtent(size.Width) || !SlideSize.IsSlideExtent(size.Height))
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The width and height of a slide are each from 914400 to 51206400 EMU.");
        }

        ModelProperty.ThrowIfUndefined(size.Preset, nameof(size));
        ModelProperty.ThrowIfUndefined(scaling, nameof(scaling));
        SlideSize old = SlideSize;
        if (scaling == SlideSizeScaling.DoNotScale || old.Width.Emu <= 0 || old.Height.Emu <= 0 || (old.Width == size.Width && old.Height == size.Height))
        {
            SlideSize = size;
            return;
        }

        ApplySlideScale(size, SlideScale.Between(old, size, scaling), lines: false);
    }

    // One change that scales the content of every slide, layout and master; lines also scales line widths and effect lengths, as stretching does.
    private void ApplySlideScale(SlideSize size, SlideScale scale, bool lines)
    {
        ConnectorUpdate update = ConnectorUpdate;
        using var mutation = MutationScope.Begin(_versionStamp);
        _versionStamp.BeginBatch();
        try
        {
            // The connectors are scaled with their shapes, so they keep their routes.
            ConnectorUpdate = ConnectorUpdate.None;
            foreach (SlideBase page in ScaledPages())
            {
                foreach (Shape shape in page.Shapes.Shapes.ToArray())
                {
                    scale.Apply(shape);
                }

                scale.ApplyToText(page);
                if (lines)
                {
                    scale.ApplyToLines(page);
                }
            }

            SlideSize = size;
        }
        finally
        {
            ConnectorUpdate = update;
            _versionStamp.EndBatch(this, changed: false);
        }
    }

    // Every slide, layout and master; notes pages and handouts are not scaled (spec 07 section 6.4).
    private IEnumerable<SlideBase> ScaledPages()
    {
        foreach (SlideMaster master in Masters)
        {
            yield return master;
            foreach (SlideLayout layout in master.Layouts)
            {
                yield return layout;
            }
        }

        foreach (Slide slide in Slides)
        {
            yield return slide;
        }
    }

    // The scale of step 3 of spec 07 section 6.4 as a fraction, so that the results are exact and the same on every platform.
    private readonly partial record struct SlideScale(long NumeratorX, long DenominatorX, long NumeratorY, long DenominatorY, long ShiftX, long ShiftY)
    {
        private const long EmuPerHundredthPoint = 127;

        // Text and other sizes without a direction take the smaller factor; for a uniform scale both are the same.
        private bool IsXSmaller => (Int128)NumeratorX * DenominatorY < (Int128)NumeratorY * DenominatorX;

        private long Numerator => IsXSmaller ? NumeratorX : NumeratorY;

        private long Denominator => IsXSmaller ? DenominatorX : DenominatorY;

        public static SlideScale Between(SlideSize from, SlideSize to, SlideSizeScaling scaling)
        {
            // sx < sy, compared without division.
            bool widthIsSmaller = (Int128)to.Width.Emu * from.Height.Emu < (Int128)to.Height.Emu * from.Width.Emu;
            bool useWidth = widthIsSmaller == (scaling == SlideSizeScaling.EnsureFit);
            long numerator = useWidth ? to.Width.Emu : to.Height.Emu;
            long denominator = useWidth ? from.Width.Emu : from.Height.Emu;

            // Twice the shift of each axis, times the denominator: (W′ − W·s) · d.
            long shiftX = (to.Width.Emu * denominator) - (from.Width.Emu * numerator);
            long shiftY = (to.Height.Emu * denominator) - (from.Height.Emu * numerator);
            return new SlideScale(numerator, denominator, numerator, denominator, shiftX, shiftY);
        }

        public void Apply(Shape shape)
        {
            if (shape.Transform is not { } transform)
            {
                // A group without a transform does not move its children.
                if (shape is GroupShape group)
                {
                    foreach (Shape child in group.Shapes.ToArray())
                    {
                        Apply(child);
                    }
                }

                return;
            }

            Point2D? offset = transform.Offset is { } at ? new Point2D(Position(at.X, NumeratorX, DenominatorX, ShiftX), Position(at.Y, NumeratorY, DenominatorY, ShiftY)) : null;
            Size2D? extent = transform.Extent is { } of ? new Size2D(Wide(of.Width), High(of.Height)) : null;
            var scaled = new DeclaredTransform(offset, extent, transform.Rotation, transform.FlipHorizontal, transform.FlipVertical);
            if (shape is GroupShape)
            {
                // The public setter keeps the child space, and declares it where the group had none, so that the children follow.
                shape.Transform = scaled;
            }
            else
            {
                shape.DeclaredTransform = scaled;
            }
        }

        // The declared font sizes and the tables of a page, at any depth: a group does not scale its text.
        public void ApplyToText(SlideBase page)
        {
            foreach (Table table in page.Shapes.Descendants().OfType<Table>())
            {
                foreach (TableColumn column in table.Columns)
                {
                    column.Width = Wide(column.Width);
                }

                foreach (TableRow row in table.Rows)
                {
                    row.Height = High(row.Height);
                }
            }

            foreach (TextBody body in TextScopeWalker.Bodies(page.Shapes.Shapes))
            {
                ApplyTo(body.ListStyle);
                foreach (Paragraph paragraph in body.Paragraphs)
                {
                    ApplyTo(paragraph.Properties.DefaultRunPropertiesOrNull);
                    foreach (InlineItem item in paragraph.Items)
                    {
                        ApplyTo(RunSplitter.PropertiesOf(item));
                    }

                    ApplyTo(paragraph.EndProperties);
                }
            }

            if (page is SlideMaster { TextStyles: { } styles })
            {
                ApplyTo(styles.Title);
                ApplyTo(styles.Body);
                ApplyTo(styles.Other);
            }
        }

        private void ApplyTo(ListStyle style)
        {
            ApplyTo(style.DefaultLevel?.DefaultRunPropertiesOrNull);
            for (int level = 0; level < ListStyle.LevelCount; level++)
            {
                ApplyTo(style.GetLevel(level)?.DefaultRunPropertiesOrNull);
            }
        }

        private void ApplyTo(RunProperties? properties)
        {
            if (properties?.Size is { } size)
            {
                long hundredths = Divide((Int128)size.Emu * Numerator, (Int128)Denominator * EmuPerHundredthPoint);
                properties.Size = new Length(long.Clamp(hundredths, 100, 400_000) * EmuPerHundredthPoint);
            }
        }

        private static Length Position(Length value, long numerator, long denominator, long shift)
        {
            Int128 doubled = ((Int128)value.Emu * numerator * 2) + shift;
            return new Length(long.Clamp(Divide(doubled, (Int128)denominator * 2), Length.MinCoordinate.Emu, Length.MaxCoordinate.Emu));
        }

        private static Length Scaled(Length value, long numerator, long denominator)
        {
            return new Length(long.Clamp(Divide((Int128)value.Emu * numerator, denominator), 0, Length.MaxCoordinate.Emu));
        }

        private Length Wide(Length value)
        {
            return Scaled(value, NumeratorX, DenominatorX);
        }

        private Length High(Length value)
        {
            return Scaled(value, NumeratorY, DenominatorY);
        }

        // Rounds to the nearest integer, ties away from zero; the divisor is positive.
        private static long Divide(Int128 value, Int128 divisor)
        {
            Int128 rounded = (Int128.Abs(value) + (divisor / 2)) / divisor;
            return (long)(value < 0 ? -rounded : rounded);
        }
    }
}
