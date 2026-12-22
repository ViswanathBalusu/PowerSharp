// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Effective;
using PowerSharp.Tables;

namespace PowerSharp
{
    /// <summary>How <see cref="Slide.ApplyLayout"/> treats the placeholders of the slide (spec 07 section 6.3).</summary>
    public sealed record ApplyLayoutOptions
    {
        /// <summary>Whether a placeholder that the new layout has too goes to the place that the layout gives it; else it keeps a place of its own (default true).</summary>
        public bool ResetPositions { get; init; } = true;

        /// <summary>Whether empty placeholders that the new layout does not have are removed (default true).</summary>
        public bool RemoveEmptyUnmatched { get; init; } = true;
    }

    /// <content>Changing the layout of a slide (spec 07 section 6.3, T07.09.04).</content>
    public sealed partial class Slide
    {
        /// <summary>Bases the slide on another layout and fits its placeholders to it, as one change (FR-DOM-028).</summary>
        /// <param name="layout">A layout of any master of the same presentation.</param>
        /// <param name="options">What happens to places and empty placeholders; null for the defaults.</param>
        /// <remarks>
        /// Placeholders find their counterpart by type and index, then by type, then by their class. One without a counterpart stays with its content and its look, or is
        /// removed when it is empty. Placeholders that the slide lacks are added empty; dates, footers and slide numbers are never added.
        /// </remarks>
        /// <exception cref="InvalidOperationException">The layout belongs to another presentation; copy it with <c>Presentation.Importer</c> first (FR-DOM-029).</exception>
        /// <exception cref="ArgumentException">No slide master of the presentation has the layout.</exception>
        public void ApplyLayout(SlideLayout layout, ApplyLayoutOptions? options = null)
        {
            ArgumentNullException.ThrowIfNull(layout);
            if (!ReferenceEquals(layout.HomePresentation, HomePresentation))
            {
                throw new InvalidOperationException(
                    "Cannot apply " + layout.DiagnosticName + " to " + DiagnosticName + ": the layout belongs to another presentation. Copy it with the Importer of this presentation first.");
            }

            if (layout.Master is not { } master || !ReferenceEquals(master.Presentation, HomePresentation))
            {
                throw new ArgumentException("No slide master of the presentation has the layout.", nameof(layout));
            }

            LayoutApplier.Apply(this, layout, options ?? new ApplyLayoutOptions(), clearOverrides: false);
        }

        /// <summary>Gives the placeholders of the slide the places and the look of its layout again and adds the missing ones, as one change (FR-DOM-030).</summary>
        /// <remarks>Text and the formatting of paragraphs and runs stay.</remarks>
        /// <exception cref="InvalidOperationException">The slide has no layout.</exception>
        public void Reset()
        {
            LayoutApplier.Apply(
                this,
                Layout ?? throw new InvalidOperationException("Cannot reset " + DiagnosticName + ": it has no layout."),
                new ApplyLayoutOptions(),
                clearOverrides: true);
        }
    }

    /// <summary>The steps of spec 07 section 6.3.</summary>
    internal static class LayoutApplier
    {
        internal static void Apply(Slide slide, SlideLayout layout, ApplyLayoutOptions options, bool clearOverrides)
        {
            List<Shape> own = PlaceholdersOf(slide);
            List<Shape> targets = PlaceholdersOf(layout);
            Dictionary<Shape, Shape> matches = Match(own, targets);
            bool sameLayout = ReferenceEquals(slide.Layout, layout);
            bool otherMaster = !ReferenceEquals(slide.Layout?.Master, layout.Master);

            using var batch = ChangeBatch.Begin(slide);

            // First everything that needs the old layout.
            foreach (Shape shape in own)
            {
                if (matches.ContainsKey(shape))
                {
                    continue;
                }

                if (!IsEmpty(shape))
                {
                    PlaceholderBaker.Bake(shape, otherMaster);
                    shape.Placeholder = shape.Placeholder!.Value with { Index = Placeholder.NoLayoutCounterpart };
                }
                else if (options.RemoveEmptyUnmatched)
                {
                    _ = shape.ParentCollection?.Remove(shape);
                }
            }

            if (!sameLayout)
            {
                slide.Layout = layout;
            }

            var bySource = new Dictionary<Shape, Shape>(ReferenceEqualityComparer.Instance);
            foreach ((Shape shape, Shape target) in matches)
            {
                bySource.Add(target, shape);
                Placeholder marker = target.Placeholder!.Value;
                shape.Placeholder = shape.Placeholder!.Value with { Type = marker.Type, Index = marker.Index, Size = marker.Size, Orientation = marker.Orientation, HasCustomPrompt = false };
                if (options.ResetPositions)
                {
                    Place(shape, target);
                }

                if (clearOverrides)
                {
                    ClearOverrides(shape);
                }
            }

            AddMissing(slide, targets, bySource);
        }

        // Pairs each placeholder of the slide with one of the layout: the same type and index, the same type, the same index, and what is left of a class in z-order.
        // PowerPoint 16.0 pairs an object placeholder with the object placeholder of "Comparison" although the text placeholder has its index, so the type goes first.
        internal static Dictionary<Shape, Shape> Match(IReadOnlyList<Shape> placeholders, IReadOnlyList<Shape> targets)
        {
            var matches = new Dictionary<Shape, Shape>(ReferenceEqualityComparer.Instance);
            var free = new List<Shape>(targets);
            Pair(static (a, b) => TypeOf(a.Type) == TypeOf(b.Type) && a.EffectiveIndex == b.EffectiveIndex);
            Pair(static (a, b) => TypeOf(a.Type) == TypeOf(b.Type));
            Pair(static (a, b) => PlaceholderMatcher.ClassOf(a.Type) == PlaceholderMatcher.ClassOf(b.Type) && a.EffectiveIndex == b.EffectiveIndex);
            Pair(static (a, b) => PlaceholderMatcher.ClassOf(a.Type) == PlaceholderMatcher.ClassOf(b.Type));
            return matches;

            void Pair(Func<Placeholder, Placeholder, bool> fits)
            {
                foreach (Shape shape in placeholders)
                {
                    if (matches.ContainsKey(shape))
                    {
                        continue;
                    }

                    int found = free.FindIndex(target => fits(shape.Placeholder!.Value, target.Placeholder!.Value));
                    if (found >= 0)
                    {
                        matches.Add(shape, free[found]);
                        free.RemoveAt(found);
                    }
                }
            }

            // The two title types are one.
            static PlaceholderType TypeOf(PlaceholderType type)
            {
                return type == PlaceholderType.CenteredTitle ? PlaceholderType.Title : type;
            }
        }

        internal static List<Shape> PlaceholdersOf(SlideBase page)
        {
            return [.. page.Shapes.Descendants().Where(static shape => shape.Placeholder is not null)];
        }

        // A placeholder that shows its prompt: a picture, table or other object in a placeholder is content.
        internal static bool IsEmpty(Shape shape)
        {
            return shape is AutoShape { TextBody: var body }
                && (body is null || body.Paragraphs.All(static paragraph => paragraph.Items.All(static item => item is Run { Text.Length: 0 })));
        }

        private static void Place(Shape shape, Shape target)
        {
            // A layout that gives no place would leave the shape without one.
            if (EffectiveFrameResolver.Default.Get(target) is not { Source: not SourceLevel.BuiltInDefault } place)
            {
                return;
            }

            ShapeFrame frame = place.Value;
            switch (shape)
            {
                case AutoShape:
                    shape.DeclaredTransform = null;
                    break;
                case PictureFrame when target.Placeholder!.Value.Type != PlaceholderType.Picture && shape.DeclaredTransform is { Extent: { } size } && size.Width.Emu > 0 && size.Height.Emu > 0:
                    // A picture in a content placeholder keeps its proportions and stands in the middle, as when it is inserted.
                    double scale = Math.Min((double)frame.Width.Emu / size.Width.Emu, (double)frame.Height.Emu / size.Height.Emu);
                    var fitted = new Size2D(new Length((long)Math.Round(size.Width.Emu * scale)), new Length((long)Math.Round(size.Height.Emu * scale)));
                    shape.DeclaredTransform = new DeclaredTransform(
                        new Point2D(new Length(frame.X.Emu + ((frame.Width.Emu - fitted.Width.Emu) / 2)), new Length(frame.Y.Emu + ((frame.Height.Emu - fitted.Height.Emu) / 2))),
                        fitted,
                        shape.DeclaredTransform.Rotation,
                        shape.DeclaredTransform.FlipHorizontal,
                        shape.DeclaredTransform.FlipVertical);
                    break;
                case Table when shape.DeclaredTransform is { Extent: { } tableSize }:
                    // The columns and rows decide the size of a table.
                    shape.DeclaredTransform = new DeclaredTransform(new Point2D(frame.X, frame.Y), tableSize, null, null, null);
                    break;
                case GroupShape:
                    break;
                default:
                    // A p:graphicFrame needs a transform of its own.
                    shape.DeclaredTransform = new DeclaredTransform(new Point2D(frame.X, frame.Y), new Size2D(frame.Width, frame.Height), null, null, null);
                    break;
            }
        }

        private static void ClearOverrides(Shape shape)
        {
            if (shape is not (AutoShape or PictureFrame))
            {
                return;
            }

            shape.DeclaredGeometry = null;
            if (Formatting.FormatQuery.FormatOf(shape) is Formatting.ShapeFormat format)
            {
                format.Fill = null;
                format.Line = null;
                format.Effects = null;
            }

            if (shape is AutoShape { TextBody.Properties: { } body })
            {
                body.ClearAll();
            }
        }

        private static void AddMissing(Slide slide, List<Shape> targets, Dictionary<Shape, Shape> bySource)
        {
            Shape? before = null;
            foreach (Shape target in targets)
            {
                Placeholder marker = target.Placeholder!.Value;
                if (bySource.TryGetValue(target, out Shape? present))
                {
                    before = present;
                    continue;
                }

                if (PlaceholderMatcher.ClassOf(marker.Type) is not (PlaceholderTypeClass.Title or PlaceholderTypeClass.Body))
                {
                    continue;
                }

                // In the order of the layout, as in PowerPoint: behind the one that the layout has before it.
                ShapeCollection shapes = slide.Shapes.Shapes;
                int index = before is null ? -1 : shapes.IndexOf(before);
                Shape added = SlideFactory.AddPlaceholder(slide, target, marker);
                if (index >= 0 && index + 1 < shapes.Count - 1)
                {
                    shapes.Move(shapes.Count - 1, index + 1);
                }

                before = added;
            }
        }
    }
}

namespace PowerSharp.RichText
{
    public sealed partial class TextBodyProperties
    {
        // Removes every declared property; what the model does not know stays.
        internal void ClearAll()
        {
            using var batch = ChangeBatch.Begin(this);
            Rotation = null;
            SpaceFirstLastParagraph = null;
            VerticalOverflow = null;
            HorizontalOverflow = null;
            VerticalType = null;
            Wrap = null;
            LoadInsets(null, null, null, null);
            ColumnCount = null;
            ColumnSpacing = null;
            RightToLeftColumns = null;
            FromWordArt = null;
            Anchor = null;
            AnchorCenter = null;
            ForceAntialias = null;
            Upright = null;
            CompatibleLineSpacing = null;
            Warp = null;
            Autofit = null;
        }
    }
}
