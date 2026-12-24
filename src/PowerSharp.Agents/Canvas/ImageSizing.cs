// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Vision;

namespace PowerSharp.Agents;

/// <summary>
/// The size of an image of a slide (RR-AGT-003): the box fitted to the aspect ratio of the slide, in whole pixels, and no larger than the limit of the server. It is said in the
/// terms of the vision budget, which does the rest.
/// </summary>
/// <param name="LongEdge">The most pixels of the longer edge.</param>
/// <param name="MaxPixels">The most pixels in all.</param>
internal readonly record struct ImageSizing(int LongEdge, long MaxPixels)
{
    // What the vision budget allows at all.
    private const int LargestEdge = 16_384;
    private const long MostPixels = 67_108_864;

    internal static ImageSizing Fit(SlideImageOptions options, SizeF slide, long maxPixels)
    {
        // The rounded long edge stays in the box, whose edges are whole, and so does the other one, which the budget rounds down.
        double scale = Math.Min(options.Width / (double)slide.Width, options.Height / (double)slide.Height);
        double edge = Math.Round(scale * Math.Max(slide.Width, slide.Height), MidpointRounding.AwayFromZero);
        return new ImageSizing((int)Math.Clamp(edge, 1, LargestEdge), Math.Min(maxPixels, MostPixels));
    }

    /// <exception cref="AgentHostException">The box is empty, or the format is none that is known (<c>PSA4110</c>).</exception>
    internal static void Check(SlideImageOptions options)
    {
        if (options.Width < 1 || options.Height < 1)
        {
            throw HostErrors.Rejected("An image has at least one pixel in each direction.", options.Width < 1 ? "/width" : "/height");
        }

        if (options.Format is not (VisionImageFormat.Png or VisionImageFormat.Jpeg))
        {
            throw HostErrors.Rejected("There is no such image format.", "/format");
        }
    }
}
