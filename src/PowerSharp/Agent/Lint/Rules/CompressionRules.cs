// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint.Pictures;
using PowerSharp.AgentInterface.Operations.Compression;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Pictures.Compression;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Lint.Rules;

/// <summary>The rules about what a compression would save (spec 34 section 12.3, FR-LOW-201). PSL3402, which reads the embedded fonts, is in the rendering package.</summary>
internal static class CompressionRules
{
    internal static ILintRule[] All => LazyInitializer.EnsureInitialized(ref field, static () => [new ImageLargerThanItsUsesRule(), new LargeDeckRule()]);

    /// <summary>
    /// PSL3401: an image with more than twice the pixels that its largest use needs. PSL1403 looks at each picture on its slide; this rule looks at the image with all its uses, so what it
    /// reports is what <c>compressImages</c> can scale. An image with a use whose size is not known, such as a tiled fill, is not reported.
    /// </summary>
    private sealed class ImageLargerThanItsUsesRule : ILintRule
    {
        private const string Target = "targetPpi";
        private const string Factor = "pixelFactor";
        private const string Least = "minBytes";

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL3401",
            LintRuleTarget.Deck,
            [
                new LintThreshold(Target, 220, 36, 1200, "The resolution that the largest use of an image needs, in pixels per inch."),
                new LintThreshold(Factor, 2, 1, 100, "How many times the needed width and height an image may have."),
                new LintThreshold(Least, 256 * 1024, 0, 1e12, "The size in bytes from which an image counts."),
            ]);

        public void Check(LintContext context)
        {
            int target = (int)context.GetThreshold(Target);
            double factor = context.GetThreshold(Factor);
            double least = context.GetThreshold(Least);

            // The sizes are read first: the list of the uses is kept by the presentation, and a deck without a large image stays as it is.
            if (context.Presentation.ImagesOrNull is not { } images || !images.ListUsedSizes().Any(size => size >= least))
            {
                return;
            }

            var order = new List<PresentationImage>();
            var needs = new Dictionary<PresentationImage, Need>(ReferenceEqualityComparer.Instance);
            foreach ((PresentationImage image, ImageUsage usage) in images.ListUses())
            {
                context.CancellationToken.ThrowIfCancellationRequested();
                if (!(image.ByteLength >= least) || !CompressionPlanner.IsScalable(image.Info))
                {
                    continue;
                }

                if (!needs.TryGetValue(image, out Need? need))
                {
                    needs.Add(image, need = new Need());
                    order.Add(image);
                }

                need.Add(usage, target);
            }

            foreach (PresentationImage image in order)
            {
                Need need = needs[image];
                if (need.Pixels is not { Width: > 0, Height: > 0 } pixels
                    || need.Largest is not { } largest
                    || !(image.Info.PixelWidth > factor * pixels.Width && image.Info.PixelHeight > factor * pixels.Height))
                {
                    continue;
                }

                context.Report(
                    ElementRef.Of(largest),
                    "The image has {bytes} bytes and {width} by {height} pixels; its largest use needs {neededWidth} by {neededHeight}.",
                    [
                        new LintValue("bytes", image.ByteLength),
                        new LintValue("width", image.Info.PixelWidth),
                        new LintValue("height", image.Info.PixelHeight),
                        new LintValue("neededWidth", pixels.Width),
                        new LintValue("neededHeight", pixels.Height),
                    ],
                    [new CompressImagesOperation { TargetPpi = PictureUses.Ppi(target) }]);
            }
        }

        private sealed class Need
        {
            internal (long Width, long Height)? Pixels { get; private set; } = (0, 0);

            internal PictureFrame? Largest { get; private set; }

            internal void Add(ImageUsage usage, int ppi)
            {
                PictureFrame? frame = usage is { Kind: ImageUsageKind.Picture, Role: ImageUsageRole.Image, Node: PictureFrame node } ? node : null;
                (long Width, long Height)? own = frame is null ? null : RequiredSize.OfFrame(frame, frame.Fill.SourceRect ?? RelativeRect.None, ppi);
                if (own is { } size && (Largest is null || (Pixels is { } most && (Int128)size.Width * size.Height > (Int128)most.Width * most.Height)))
                {
                    Largest = frame;
                }

                Pixels = RequiredSize.Max(Pixels, own);
            }
        }
    }

    /// <summary>PSL3403: a deck whose file is large. The size is estimated, nothing is saved. PSL3503 is the higher threshold of the performance rules, which suggests no operation.</summary>
    private sealed class LargeDeckRule : ILintRule
    {
        private const string Most = "maxFileMegabytes";
        private const double Megabyte = 1_000_000;

        public LintRuleDescriptor Descriptor { get; } = new(
            "PSL3403", LintRuleTarget.Deck, [new LintThreshold(Most, 100, 0, 1e6, "The largest file that is not reported, in megabytes of 1,000,000 bytes.")]);

        public void Check(LintContext context)
        {
            double size = DeckSizeEstimate.Of(context.Presentation).FileBytes / Megabyte;
            if (size > context.GetThreshold(Most))
            {
                context.Report(ElementRef.Deck, "The file has about {fileMegabytes} MB.", [new LintValue("fileMegabytes", Math.Round(size, 1))], [new CompressPresentationOperation()]);
            }
        }
    }
}
