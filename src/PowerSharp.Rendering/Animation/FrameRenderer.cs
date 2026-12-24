// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Raster.Output.PostProcessing;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Animation;

/// <summary>Draws the slides of a show at the moments of its frames (T30.22.02, FR-WEB-322). It keeps nothing of a frame.</summary>
internal sealed class FrameRenderer : IDisposable
{
    private readonly RasterDispatch _dispatch;
    private readonly PixelSize? _size;

    /// <summary>Creates the render session of a show.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="options">The options, which are valid.</param>
    public FrameRenderer(Presentation presentation, FrameGenerationOptions options)
    {
        _size = options.FrameSize;
        var raster = new RasterOptions { Width = _size?.Width, Height = _size?.Height, Backend = RasterBackendKind.Managed };
        _dispatch = new RasterDispatch(presentation, raster, options.Rendering with { PageLayout = SlidePageLayout.Default, AnimationState = null });
    }

    /// <summary>Gets the render session.</summary>
    public RenderSession Session => _dispatch.Session;

    /// <summary>Builds the drawing commands of a slide with a state of its animations. A video shows its poster (FR-WEB-331).</summary>
    public DisplayList Build(Slide slide, SlideAnimationState state, CancellationToken ct)
    {
        return Session.BuildFrame(slide, state, ct).DisplayList;
    }

    /// <summary>Draws a frame with the managed rasterizer.</summary>
    /// <param name="list">The drawing commands.</param>
    /// <param name="options">The options, or <see langword="null"/> for the size of the frames.</param>
    /// <param name="ct">Cancels the drawing.</param>
    /// <returns>The picture, whose pixels go back to the pool when it is disposed.</returns>
    public RenderedImage Render(DisplayList list, RasterOptions? options, CancellationToken ct)
    {
        RenderedImage image = _dispatch.Render(list, options, ct);

        // One side always has the size of the frame, unless a limit made the picture smaller.
        if (options is not null || _size is not { } size || (image.Width == size.Width) == (image.Height == size.Height))
        {
            return image;
        }

        using (image)
        {
            return Center(image, size);
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _dispatch.Dispose();
    }

    private RenderedImage Center(RenderedImage image, PixelSize size)
    {
        const int BytesPerPixel = 4;
        var frame = RasterImage.Create(size.Width, size.Height, image.Pixels.PixelFormat, image.Pixels.DpiX, image.Pixels.DpiY, budget: null);
        int left = (size.Width - image.Width) / 2 * BytesPerPixel;
        int top = (size.Height - image.Height) / 2;
        for (int y = 0; y < size.Height; y++)
        {
            Span<byte> row = frame.GetRowSpan(y);
            for (int x = 0; x < row.Length; x += BytesPerPixel)
            {
                row[x] = row[x + 1] = row[x + 2] = 0;
                row[x + 3] = byte.MaxValue;
            }

            if (y >= top && y < top + image.Height)
            {
                image.Pixels.GetRowSpan(y - top)[..(image.Width * BytesPerPixel)].CopyTo(row[left..]);
            }
        }

        return new RenderedImage(new ConvertedPixels(frame, default, null), image.Format, image.Dpi, _dispatch.Raster, image.PresentationVersion, image.Backend, _dispatch.BackendOptions.Diagnostics);
    }
}
