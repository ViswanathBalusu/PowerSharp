// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Vision;

/// <summary>The part of a page that an image shows, and its size.</summary>
/// <param name="Region">The part in points.</param>
/// <param name="Width">The width of the image in pixels.</param>
/// <param name="Height">The height of the image in pixels.</param>
internal sealed record VisionView(RectangleF Region, int Width, int Height)
{
    // Larger, a crop of a small element would show nothing but smooth edges.
    private const double LargestCropScale = 64;

    internal float ScaleX => (float)((double)Width / Region.Width);

    internal float ScaleY => (float)((double)Height / Region.Height);

    /// <summary>Gets the whole image.</summary>
    internal PixelBounds Image => new(0, 0, Width, Height);

    /// <summary>Gets the view that the options ask for.</summary>
    /// <param name="page">The page.</param>
    /// <param name="options">The options.</param>
    /// <param name="part">The box of the element of the crop when the metrics of the page do not have it.</param>
    internal static VisionView Create(ScenePage page, VisionRenderOptions options, RectangleF? part = null)
    {
        var budget = new VisionBudget(options.MaxLongEdge, options.MaxPixels);
        SizeF size = page.DisplayList.PageSize;
        var whole = new RectangleF(0, 0, size.Width, size.Height);
        RectangleF region = options.Crop is { } crop ? GetCrop(crop, part ?? FindBounds(page.Metrics, crop), whole, budget, options.CropPaddingPx) : whole;
        (int width, int height) = budget.Fit(region.Size);
        return new VisionView(region, width, height);
    }

    /// <summary>Gets the whole pixels that a rectangle of the page touches; at least one each way.</summary>
    internal PixelBounds ToPixels(RectangleF bounds)
    {
        int left = Pixel(Math.Floor(((double)bounds.X - Region.X) * ScaleX));
        int top = Pixel(Math.Floor(((double)bounds.Y - Region.Y) * ScaleY));
        int right = Pixel(Math.Ceiling(((double)bounds.Right - Region.X) * ScaleX));
        int bottom = Pixel(Math.Ceiling(((double)bounds.Bottom - Region.Y) * ScaleY));
        return new PixelBounds(left, top, Math.Max(right - left, 1), Math.Max(bottom - top, 1));
    }

    private static RectangleF FindBounds(SceneMetrics metrics, ElementRef crop)
    {
        ElementMetrics? element = null;
        for (ElementRef? current = crop.Range is null ? crop : crop.WithRange(null); current is not null && element is null; current = current.Parent)
        {
            element = metrics.Find(current);
        }

        if (element is null)
        {
            throw new ArgumentException("The slide draws no element with the ref '" + crop + "'.", nameof(crop));
        }

        return element.VisualBounds;
    }

    private static RectangleF GetCrop(ElementRef crop, RectangleF bounds, RectangleF page, VisionBudget budget, int padding)
    {
        float left = Math.Clamp(bounds.X, page.X, page.Right);
        float top = Math.Clamp(bounds.Y, page.Y, page.Bottom);
        float right = Math.Clamp(bounds.Right, page.X, page.Right);
        float bottom = Math.Clamp(bounds.Bottom, page.Y, page.Bottom);
        if (bounds.X > page.Right || bounds.Right < page.X || bounds.Y > page.Bottom || bounds.Bottom < page.Y)
        {
            throw new ArgumentException("The element '" + crop + "' is outside of the slide, so there is nothing to show.", nameof(crop));
        }

        // A padding that leaves no room for the element is made smaller.
        int around = Math.Min(padding, (int)Math.Min(budget.MaxLongEdge / 4, Math.Sqrt(budget.MaxPixels) / 4));
        double scale = GetScale(right - left, bottom - top, budget, around);
        float margin = (float)(Math.Max(around, 0.5) / scale);
        left = Math.Max(left - margin, page.X);
        top = Math.Max(top - margin, page.Y);
        right = Math.Min(right + margin, page.Right);
        bottom = Math.Min(bottom + margin, page.Bottom);
        return RectangleF.FromEdges(left, top, right, bottom);
    }

    // The largest scale s with max(w, h)·s + 2p ≤ edge and (w·s + 2p)(h·s + 2p) ≤ pixels.
    private static double GetScale(double w, double h, VisionBudget budget, int padding)
    {
        double p = 2.0 * padding;
        double longest = Math.Max(w, h);
        double byEdge = longest > 0 ? (budget.MaxLongEdge - p) / longest : LargestCropScale;
        double a = w * h;
        double b = p * (w + h);
        double c = (p * p) - budget.MaxPixels;
        double byPixels = a > 0
            ? (-b + Math.Sqrt((b * b) - (4 * a * c))) / (2 * a)
            : b > 0 ? -c / b : LargestCropScale;
        return Math.Clamp(Math.Min(byEdge, byPixels), 1e-3, LargestCropScale);
    }

    private static int Pixel(double value)
    {
        return (int)Math.Clamp(value, -1e8, 1e8);
    }
}
