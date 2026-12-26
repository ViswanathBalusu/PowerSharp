// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Pictures;

public sealed partial class ImageCollection
{
    /// <summary>
    /// Makes everything that uses <paramref name="oldImage"/> use <paramref name="newImage"/> instead, as one change of the presentation (FR-IMG-049, spec 14 section 6.2.3): the
    /// picture frames, the shape, table, chart and background picture fills, the picture bullets of paragraphs, fields and list levels, and the relationships of preserved content.
    /// Crops, fill modes, image effects and every other property are kept.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <see cref="Presentation.Version"/> increases by one, or not at all when nothing uses <paramref name="oldImage"/>. Afterwards <paramref name="oldImage"/> has no usages,
    /// except those of preserved content that cannot be retargeted (see below); it stays in the collection until it is removed, and an unused image is not written. The change can
    /// be undone as one step of an agent transaction, except the relationships of preserved content.
    /// </para>
    /// <para>
    /// A relationship of preserved content is retargeted when the writer of the node that keeps it asks the collection which image the relationship leads to
    /// (<see cref="GetPreservedImage"/>): the picture frames, shapes and connectors. The preserved content of other nodes (the images that a picture bullet names in its blip,
    /// legacy drawings, and so on) is written as it was read, so a retargeted use would not be written and the image would look unused while the file still names it. Those
    /// uses are left as they are: the image keeps them, and <see cref="Remove"/> and <see cref="RemoveUnused"/> keep the image.
    /// </para>
    /// <para>
    /// When both images are SVG images that <see cref="AddSvg"/> paired with a raster fallback, the fallback of the old one is replaced by that of the new one too, when
    /// nothing else shows the old fallback.
    /// </para>
    /// </remarks>
    /// <param name="oldImage">An image of this collection.</param>
    /// <param name="newImage">The image to use instead, an image of this collection.</param>
    /// <exception cref="ArgumentNullException"><paramref name="oldImage"/> or <paramref name="newImage"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">One of the images is not in this collection. Nothing changes.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public void ReplaceEverywhere(PresentationImage oldImage, PresentationImage newImage)
    {
        ArgumentNullException.ThrowIfNull(oldImage);
        ArgumentNullException.ThrowIfNull(newImage);
        ThrowIfForeign(oldImage, nameof(oldImage));
        ThrowIfForeign(newImage, nameof(newImage));
        if (!IsMember(newImage))
        {
            throw new ArgumentException("The image " + newImage.ShortRef() + " is not in the image collection of the presentation (it was removed).", nameof(newImage));
        }

        if (ReferenceEquals(oldImage, newImage))
        {
            return;
        }

        IReadOnlyList<ImageUsage> usages = TakeSnapshot().UsagesOf(oldImage);
        if (usages.Count == 0)
        {
            return;
        }

        ImageReference old = oldImage.Reference;
        ImageReference replacement = newImage.Reference;
        PresentationVersion stamp = _presentation.VersionStamp;
        using var mutation = MutationScope.Begin(stamp);
        stamp.BeginBatch();
        try
        {
            var visited = new HashSet<(ModelNode Node, ImageUsageKind Kind)>();
            foreach (ImageUsage usage in usages)
            {
                if (!visited.Add((usage.Node, usage.Kind)))
                {
                    // Another handle of the same blip; the first visit replaced all of them.
                    continue;
                }

                switch (usage.Kind)
                {
                    case ImageUsageKind.Picture when usage.Node is IPreviewImageOwner preview:
                        preview.PreviewImage = ImageHandles.Replace(preview.PreviewImage!, old, replacement);
                        break;
                    case ImageUsageKind.Picture:
                        var frame = (PictureFrame)usage.Node;
                        frame.Fill = ImageHandles.Replace(frame.Fill, old, replacement);
                        break;
                    case ImageUsageKind.ShapeFill when usage.Node is TableCell cell:
                        cell.Format.Fill = cell.Format.Fill is { } cellFill ? ImageHandles.Replace(cellFill, old, replacement) : null;
                        break;
                    case ImageUsageKind.ShapeFill when usage.Node is Table table:
                        table.Background = table.Background is { } fill ? ImageHandles.Replace(fill, old, replacement) : null;
                        table.Effects = ImageHandles.Replace(table.Effects, old, replacement);
                        break;
                    case ImageUsageKind.ShapeFill when usage.Node is ChartFrame chart:
                        ChartImages.ReplaceAll(chart, old, replacement);
                        break;
                    case ImageUsageKind.ShapeFill:
                        ReplaceInFormat((Shape)usage.Node, old, replacement);
                        break;
                    case ImageUsageKind.Background:
                        SlideBackground background = ((SlideBase)usage.Node).Background;
                        background.Properties = ImageHandles.Replace(background.Properties!, old, replacement);
                        break;
                    case ImageUsageKind.PictureBullet:
                        _ = BulletImages.ReplaceAll(usage.Node, old, replacement);
                        break;
                    case ImageUsageKind.TextFill:
                        RunImages.ReplaceAll(usage.Node, old, replacement);
                        break;
                    case ImageUsageKind.Preserved when !ImageUsageTracker.CanRetarget(usage.Node):
                        // The writer of this content does not ask the collection which image a relationship leads to, so a retargeted use would be recorded and not written: the
                        // content would still name the old image while the model said it was unused, and a removal could then lose it. The use stays, and so does the image.
                        break;
                    case ImageUsageKind.Preserved:
                        RetargetPreserved(usage.Node, old, replacement);

                        // The list of preserved uses is not a field of a node, so an open transaction learns that it cannot undo this part.
                        stamp.Record(ChangeKind.Property, usage.Node, usage.Node);
                        break;
                    default:
                        throw new InvalidOperationException("The image usage kind " + usage.Kind + " has no replacement rule.");
                }
            }
        }
        finally
        {
            stamp.EndBatch(_presentation, changed: false);
        }

        // An SVG image and its raster fallback are one picture: the fallback that AddSvg gave the new image takes the place of that of the old one (FR-IMG-095).
        // It does so only where the old fallback served the new SVG image alone: the placeholder is one image for many SVG images.
        if (GetFallback(oldImage) is { } former && GetFallback(newImage) is { } latter && !ReferenceEquals(former.Fallback, latter.Fallback)
            && former.Fallback.Usages.All(use => newImage.Usages.Any(other => ReferenceEquals(other.Node, use.Node))))
        {
            ReplaceEverywhere(former.Fallback, latter.Fallback);
        }
    }

    /// <summary>Removes an image that nothing uses (FR-IMG-048).</summary>
    /// <param name="image">The image.</param>
    /// <returns><see langword="true"/> when the image was removed; <see langword="false"/> and nothing changes when it is used or is not in this collection.</returns>
    /// <remarks>Handles to the image become stale: <see cref="ImageReference.TryResolve"/> then returns <see langword="false"/>. The bytes stay in the blob store until the presentation is disposed, but a save does not write them.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public bool Remove(PresentationImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (!ReferenceEquals(image.Owner, this) || GetUsages(image).Count > 0)
        {
            return false;
        }

        lock (_gate)
        {
            if (!_registeredSet.Remove(image))
            {
                return false;
            }

            _registered.Remove(image);
            _stateStamp++;
            return true;
        }
    }

    /// <summary>Removes every image that nothing uses (FR-IMG-048); a save leaves unused images out anyway.</summary>
    /// <returns>The number of images removed.</returns>
    /// <exception cref="ObjectDisposedException">The presentation has been disposed.</exception>
    public int RemoveUnused()
    {
        Snapshot snapshot = TakeSnapshot();
        lock (_gate)
        {
            int removed = _registered.RemoveAll(image => !snapshot.IsUsed(image));
            if (removed > 0)
            {
                _registeredSet.Clear();
                _registeredSet.UnionWith(_registered);
                _stateStamp++;
            }

            return removed;
        }
    }

    /// <summary>Replaces an image in the fill and the effects of the formatting of a shape.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="old">A handle of the image to replace.</param>
    /// <param name="replacement">The handle to use instead.</param>
    internal static void ReplaceInFormat(Shape shape, ImageReference old, ImageReference replacement)
    {
        if (ImageUsageTracker.GetFormatFill(shape) is { } fill)
        {
            SetFormatFill(shape, ImageHandles.Replace(fill, old, replacement));
        }

        if (ImageUsageTracker.GetFormatEffects(shape) is { } effects)
        {
            SetFormatEffects(shape, ImageHandles.Replace(effects, old, replacement));
        }
    }

    private void RetargetPreserved(ModelNode owner, ImageReference old, ImageReference replacement)
    {
        _usage.RetargetPreserved(owner, old, replacement);
    }

    private static void SetFormatEffects(Shape shape, EffectProperties? effects)
    {
        switch (shape)
        {
            case PictureFrame picture:
                picture.Format.Effects = effects;
                break;
            case AutoShape autoShape:
                autoShape.Format.Effects = effects;
                break;
            case Connector connector:
                connector.Format.Effects = effects;
                break;
            case GroupShape group:
                group.Format.Effects = effects;
                break;
            case ZoomFrame zoom:
                zoom.FrameFormat.Effects = effects;
                break;
        }
    }

    internal static void SetFormatFill(Shape shape, Fill fill)
    {
        switch (shape)
        {
            case PictureFrame picture:
                picture.Format.Fill = fill;
                break;
            case AutoShape autoShape:
                autoShape.Format.Fill = fill;
                break;
            case Connector connector:
                connector.Format.Fill = fill;
                break;
            case GroupShape group:
                group.Format.Fill = fill;
                break;
            case ZoomFrame zoom:
                zoom.FrameFormat.Fill = fill;
                break;
        }
    }
}
