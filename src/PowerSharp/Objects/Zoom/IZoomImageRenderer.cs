// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Objects;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Objects
{
    /// <summary>What a preview image of a zoom shows (spec 15 section 4.11).</summary>
    /// <param name="Target">The slide to show: the target of a slide zoom, or the first slide of the section of a section or summary zoom.</param>
    /// <param name="Size">The size of the frame that shows the image; the image has its aspect.</param>
    /// <param name="ShowBackground">Whether the background of the slide is part of the image.</param>
    public sealed record ZoomImageRequest(Slide Target, Size2D Size, bool ShowBackground);

    /// <summary>
    /// Draws the preview images of zooms (FR-MED-166). The rendering package has one; register it with <see cref="PowerSharp.Presentation.ZoomImageRenderer"/>.
    /// </summary>
    /// <remarks>The images are those of <c>zmPr/p166:blipFill</c> ([MS-PPTX]).</remarks>
    public interface IZoomImageRenderer
    {
        /// <summary>Draws the image of a target.</summary>
        /// <param name="request">What to show.</param>
        /// <returns>An image file in a format that <c>Presentation.Images</c> takes.</returns>
        /// <remarks>The image is that of <c>zmPr/p166:blipFill</c> ([MS-PPTX]).</remarks>
        ReadOnlyMemory<byte> RenderImage(ZoomImageRequest request);
    }

    /// <content>The refresh of the preview image of a slide or section zoom.</content>
    public abstract partial class ZoomFrame
    {
        /// <summary>Draws the image of the zoom again from the current content of its target (FR-MED-166).</summary>
        /// <exception cref="InvalidOperationException">
        /// No renderer is registered with <see cref="PowerSharp.Presentation.ZoomImageRenderer"/>, or the zoom has no target slide.
        /// </exception>
        /// <remarks>Maps to <c>zmPr/p166:blipFill</c> of the zoom object ([MS-PPTX]).</remarks>
        public void RefreshImage()
        {
            Image = ZoomImages.Draw(Presentation, this switch
            {
                SlideZoomFrame { IsStale: false } zoom => zoom.Target,
                SectionZoomFrame { IsStale: false, Target.Slides: [var first, ..] } => first,
                _ => null,
            }, ZoomImages.SizeOf(this), ShowBackground);
        }
    }

    /// <content>The refresh of the preview image of a summary zoom item.</content>
    public sealed partial class SummaryZoomItem
    {
        /// <summary>Draws the image of the item again from the current content of the first slide of its section (FR-MED-166).</summary>
        /// <exception cref="InvalidOperationException">
        /// No renderer is registered with <see cref="PowerSharp.Presentation.ZoomImageRenderer"/>, or the section has no slide.
        /// </exception>
        /// <remarks>Maps to <c>zmPr/p166:blipFill</c> of the zoom object ([MS-PPTX]).</remarks>
        public void RefreshImage()
        {
            Image = ZoomImages.Draw(Presentation, !IsStale && Target.Slides is [var first, ..] ? first : null, Bounds.Size, ShowBackground);
        }
    }

    internal static class ZoomImages
    {
        internal static Size2D SizeOf(ZoomFrame zoom)
        {
            return zoom.Transform is { Extent: { } extent } ? extent : default;
        }

        internal static PowerSharp.Formatting.PictureFill Draw(PowerSharp.Presentation? presentation, Slide? target, Size2D size, bool showBackground)
        {
            if (presentation?.ZoomImageRenderer is not { } renderer)
            {
                throw new InvalidOperationException("No zoom image renderer is registered; set Presentation.ZoomImageRenderer.");
            }

            if (target is null || size.Width.Emu <= 0 || size.Height.Emu <= 0)
            {
                throw new InvalidOperationException("The zoom has no target slide or no size.");
            }

            PowerSharp.Pictures.PresentationImage image = presentation.Images.Add(renderer.RenderImage(new ZoomImageRequest(target, size, showBackground)));
            return new PowerSharp.Formatting.PictureFill(new PowerSharp.Formatting.Blip(image.Reference), null, new PowerSharp.Formatting.StretchMode(null));
        }
    }
}

namespace PowerSharp
{
    /// <content>The renderer of zoom images (spec 15 section 4.11).</content>
    public sealed partial class Presentation
    {
        /// <summary>Gets or sets what draws the preview images of zooms, or <see langword="null"/> to keep the stored ones. It is not saved.</summary>
        public IZoomImageRenderer? ZoomImageRenderer { get; set; }
    }
}
