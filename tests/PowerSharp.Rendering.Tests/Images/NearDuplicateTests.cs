// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Lint;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>T14.29.01 and T14.29.02: hashes, near duplicates, PSL1408 with its fix, and the automatic focal point, through the image processing service.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-053")]
public sealed class NearDuplicateTests
{
    // Soft fields of light and colour that move with the seed.
    internal static RasterImage Photo(int width, int height, int seed, double redness = 1)
    {
        var image = RasterImage.Create(width, height, PixelFormat.Rgb24);
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            double v = (y + 0.5) / height;
            for (int x = 0; x < width; x++)
            {
                double u = (x + 0.5) / width;
                double light = 128 + (70 * Math.Sin((u * 9) + (seed * 1.7))) + (45 * Math.Cos((v * 7) - (u * (3 + seed)) + seed));
                row[x * 3] = (byte)Math.Clamp(light * redness, 0, 255);
                row[(x * 3) + 1] = (byte)Math.Clamp(light, 0, 255);
                row[(x * 3) + 2] = (byte)Math.Clamp(light * (0.6 + (0.3 * v)), 0, 255);
            }
        }

        return image;
    }

    private static byte[] Png(RasterImage image)
    {
        return CompressionDeck.Encode(image, new PngEncoderOptions());
    }

    [TestMethod]
    public void FindNearDuplicates_GroupsRecompressedAndResizedCopies()
    {
        using var deck = new CompressionDeck();
        using RasterImage first = Photo(480, 320, 1);
        using RasterImage second = Photo(480, 320, 5);
        using RasterImage half = Resampler.Resample(first, 240, 160);
        PresentationImage original = deck.Add(Png(first));
        PresentationImage other = deck.Add(Png(second));
        PresentationImage compressed = deck.Add(CompressionDeck.Encode(first, new JpegEncoderOptions(35)));
        PresentationImage resized = deck.Add(Png(half));

        // A PNG header without pixels, and a vector image.
        _ = deck.Add(CompressionDeck.Png(40, 40)[..45]);
        _ = deck.Add(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='48' height='32'><rect width='20' height='32'/></svg>"));

        IReadOnlyList<IReadOnlyList<PresentationImage>> groups = deck.Presentation.Images.FindNearDuplicates();

        Assert.HasCount(1, groups);
        CollectionAssert.AreEqual(new[] { original, compressed, resized }, groups[0].ToArray());
        CollectionAssert.AreEqual(new[] { original, other, compressed, resized }, deck.Presentation.Images.FindNearDuplicates(64).Single().ToArray());
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => deck.Presentation.Images.FindNearDuplicates(65));
    }

    [TestMethod]
    [Requirement("FR-IMG-596")]
    public void Service_GivesTheHashAndTheFocalPoint()
    {
        using var deck = new CompressionDeck();
        using RasterImage photo = Photo(200, 100, 2);
        PresentationImage image = deck.Add(Png(photo));
        PresentationImage svg = deck.Add(Encoding.UTF8.GetBytes("<svg xmlns='http://www.w3.org/2000/svg' width='400' height='200'><rect width='400' height='200' fill='white'/><circle cx='100' cy='80' r='25' fill='red'/></svg>"));
        IImageProcessingService service = RenderingLayoutServices.Default.Images!;

        Assert.AreEqual(ImageProcessor.ComputeDifferenceHash(photo), service.ComputeDifferenceHash(image, CancellationToken.None));
        Assert.AreEqual(image.GetPerceptualHash(), service.ComputeDifferenceHash(image, CancellationToken.None));
        FocalPoint focus = service.EstimateSaliency(svg, CancellationToken.None)!.Value;
        Assert.AreEqual(0.25, focus.X, 0.05);
        Assert.AreEqual(0.4, focus.Y, 0.05);
    }

    [TestMethod]
    [Requirement("FR-IMG-120")]
    public void CropToFill_Auto_KeepsTheSubjectInView()
    {
        using var deck = new CompressionDeck();
        using RasterImage subject = Subject();
        PresentationImage image = deck.Add(Png(subject));
        PictureFrame frame = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);

        frame.CropToFill(FocalPoint.Choose(image, FocalPointMode.Auto, RenderingLayoutServices.Default.Images));

        // The square takes half of the width of the image, around the subject at 0.8.
        RelativeRect automatic = frame.Fill.SourceRect!.Value;
        Assert.IsTrue(automatic.Left.ToFraction() > 0.4 && automatic.Right.ToFraction() < 0.1, automatic.ToString());
        frame.CropToFill();
        RelativeRect centred = frame.Fill.SourceRect!.Value;
        Assert.IsGreaterThan(centred.Left, automatic.Left);
        Assert.AreEqual(FocalPoint.Center, FocalPoint.Choose(image, FocalPointMode.Auto, null));
        Assert.AreEqual(FocalPoint.Center, FocalPoint.Choose(image, FocalPointMode.Center, RenderingLayoutServices.Default.Images));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => FocalPoint.Choose(image, (FocalPointMode)7, null));
    }

    private static RasterImage Subject()
    {
        var image = RasterImage.Create(400, 200, PixelFormat.Rgb24);
        for (int y = 0; y < 200; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            row.Fill(235);
            if (y is > 70 and < 130)
            {
                for (int x = 295; x < 345; x++)
                {
                    row.Slice(x * 3, 3).Fill((byte)(x / 8 % 2 * 200));
                }
            }
        }

        return image;
    }

    [TestMethod]
    [Requirement("FR-IMG-680")]
    public void Psl1408_ReplacesTheLaterCopyWithTheEarlierOne()
    {
        using var deck = new CompressionDeck();
        using RasterImage photo = Photo(480, 320, 1);
        using RasterImage other = Photo(480, 320, 5);
        using RasterImage half = Resampler.Resample(photo, 240, 160);
        PresentationImage earlier = deck.Add(Png(photo));
        PictureFrame first = deck.Picture(earlier, 3 * CompressionDeck.Inch, 2 * CompressionDeck.Inch);
        _ = deck.Picture(deck.Add(Png(other)), 3 * CompressionDeck.Inch, 2 * CompressionDeck.Inch);
        Assert.IsEmpty(Findings(deck));
        PresentationImage later = deck.Add(CompressionDeck.Encode(half, new JpegEncoderOptions(70)));
        PictureFrame copy = deck.Picture(later, CompressionDeck.Inch * 3 / 2, CompressionDeck.Inch);
        _ = deck.Picture(later, CompressionDeck.Inch * 3 / 2, CompressionDeck.Inch);

        LintFinding finding = Findings(deck).Single();

        Assert.AreEqual(ElementRef.Of(copy).ToString(), finding.Ref.ToString());
        StringAssert.Contains(finding.Message, earlier.Ref, StringComparison.Ordinal);
        ApplyResult result = deck.Presentation.Apply([.. finding.SuggestedOps], ApplyOptions.Default);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        Assert.IsEmpty(Findings(deck));
        Assert.AreSame(earlier, deck.ImageOf(copy));
        Assert.AreSame(earlier, deck.ImageOf(first));
        Assert.IsEmpty(later.Usages);
    }

    [TestMethod]
    [Requirement("FR-IMG-680")]
    public void Psl1408_ImagesThatOnlyShareTheHash_AreNotCopies()
    {
        using var deck = new CompressionDeck();
        foreach (byte red in new byte[] { 0, 90, 255 })
        {
            using var plain = RasterImage.Create(60, 40, PixelFormat.Rgb24);
            for (int y = 0; y < plain.Height; y++)
            {
                plain.GetRowSpan(y).Fill(red);
            }

            _ = deck.Picture(deck.Add(Png(plain)), CompressionDeck.Inch, CompressionDeck.Inch);
        }

        // The same lights in another colour, and in another shape.
        using RasterImage photo = Photo(300, 200, 3);
        using RasterImage tinted = Photo(300, 200, 3, 0.4);
        using RasterImage squeezed = Resampler.Resample(photo, 200, 200);
        foreach (RasterImage image in new[] { photo, tinted, squeezed })
        {
            _ = deck.Picture(deck.Add(Png(image)), CompressionDeck.Inch, CompressionDeck.Inch);
        }

        Assert.IsNotEmpty(deck.Presentation.Images.FindNearDuplicates());
        Assert.IsEmpty(Findings(deck));
    }

    private static List<LintFinding> Findings(CompressionDeck deck)
    {
        LintRuleRegistry registry = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule()).Build();
        return [.. new DeckLinter(registry).Lint(deck.Presentation).Findings.Where(static finding => finding.RuleId == "PSL1408")];
    }
}
