// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Formats;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Agent.Operations.Pictures;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>
/// T14.24.03: PSL1401 to PSL1405 and PSL1407, each with a deck that shows the finding and one that does not, and each suggested operation applied to
/// see the finding go. The image service is a stand-in that gives blank PNG images of the size asked for.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-680")]
[Requirement("FR-IMG-681")]
public sealed class PictureLintTests
{
    private static readonly ApplyOptions s_services = new() { Layout = LayoutServices.None with { Images = new BlankImages(), ImageTranscoder = new ToPng() } };

    [TestMethod]
    public void Psl1401_APictureWithoutAnImage()
    {
        using Presentation presentation = PictureOps.Deck();
        Assert.IsEmpty(Findings(presentation, "PSL1401"));

        var empty = new PictureFrame();
        presentation.Slides[0].Shapes.Shapes.Add(empty);

        LintFinding finding = Findings(presentation, "PSL1401").Single();
        Assert.AreEqual(PictureOps.Ref(empty), finding.Ref.ToString());
        Assert.IsEmpty(finding.SuggestedOps);
    }

    [TestMethod]
    public void Psl1402_ALinkedPicture_IsEmbedded()
    {
        using Presentation presentation = PictureOps.Deck();
        Assert.IsEmpty(Findings(presentation, "PSL1402"));
        PictureOps.Photo(presentation).SetLink(new Uri("cat.png", UriKind.Relative));

        LintFinding finding = Findings(presentation, "PSL1402").Single();
        var files = new MediaOps.Files(new Dictionary<string, byte[]> { ["cat.png"] = PictureDeck.Png(5, 5) });
        Apply(presentation, finding, s_services with { Resources = files });

        Assert.IsEmpty(Findings(presentation, "PSL1402"));
    }

    [TestMethod]
    public void Psl1403_FarTooManyPixels_AreCompressed()
    {
        using Presentation presentation = PictureOps.Deck();
        PictureFrame photo = PictureOps.Photo(presentation);

        // 400 pixels over a width of 0.5 inch are 800 pixels per inch, but the file is small: the default does not count it.
        photo.Transform = photo.Transform! with { Extent = new Size2D(new Length(Length.EmuPerInch / 2), new Length(Length.EmuPerInch / 4)) };
        Assert.IsEmpty(Findings(presentation, "PSL1403"));

        LintOptions strict = LintOptions.Default.WithRule("PSL1403", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["minBytes"] = 0 } });
        LintFinding finding = Findings(presentation, "PSL1403", strict).Single();
        Apply(presentation, finding, s_services);

        // 220 pixels per inch over 0.5 inch are 110 pixels.
        Assert.AreEqual(110, presentation.Images.FindForUse(photo.Image!.Value)!.Info.PixelWidth);
        Assert.IsEmpty(Findings(presentation, "PSL1403", strict));
    }

    [TestMethod]
    public void Psl1404_AnSvgWithoutFallback_IsRefreshed()
    {
        using Presentation presentation = PictureOps.Deck();
        var svg = SvgImage.FromText("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"/>");
        SvgImagePair pair = presentation.Images.AddSvg(svg, new AddSvgOptions(Policy: SvgFallbackPolicy.Placeholder));
        PictureFrame photo = PictureOps.Photo(presentation);
        photo.Fill = photo.Fill with { Blip = presentation.Images.CreateBlip(pair.Svg) };

        LintFinding finding = Findings(presentation, "PSL1404").Single();
        Apply(presentation, finding, s_services);

        Assert.IsEmpty(Findings(presentation, "PSL1404"));

        // The picture is 400 pixels of 96 DPI wide and the SVG image 96: the suggestion asks for the largest scale, 4.
        Assert.AreEqual(384, presentation.Images.FindForUse(photo.Image!.Value)!.Info.PixelWidth);
    }

    [TestMethod]
    public void Psl1405_HiddenPixelsOfALargeImage_AreDeleted()
    {
        using Presentation presentation = PictureOps.Deck();
        PictureFrame photo = PictureOps.Photo(presentation);
        LintOptions strict = LintOptions.Default.WithRule("PSL1405", new LintRuleSettings { Thresholds = new Dictionary<string, double> { ["minBytes"] = 0 } });

        // 60% of the width stays visible.
        photo.Fill = photo.Fill with { SourceRect = new RelativeRect(new Ratio(40_000), Ratio.Zero, Ratio.Zero, Ratio.Zero) };
        Assert.IsEmpty(Findings(presentation, "PSL1405", strict));
        photo.Fill = photo.Fill with { SourceRect = new RelativeRect(new Ratio(30_000), Ratio.Zero, new Ratio(30_000), Ratio.Zero) };
        Assert.IsEmpty(Findings(presentation, "PSL1405"), "The image is under 1 MiB.");

        LintFinding finding = Findings(presentation, "PSL1405", strict).Single();
        Apply(presentation, finding, s_services);

        Assert.IsEmpty(Findings(presentation, "PSL1405", strict));
        Assert.AreEqual(160, presentation.Images.FindForUse(photo.Image!.Value)!.Info.PixelWidth);
    }

    [TestMethod]
    public void Psl1407_AFormatOfLimitedSupport_IsTranscoded()
    {
        using Presentation presentation = PictureOps.Deck();
        Assert.IsEmpty(Findings(presentation, "PSL1407"));
        PictureFrame photo = PictureOps.Photo(presentation);
        PresentationImage webp = presentation.Images.Add(WebP(400, 200), new AddImageOptions(TranscodeForCompatibility: false));
        photo.Fill = photo.Fill with { Blip = photo.Fill.Blip with { Image = webp.Reference } };

        LintFinding finding = Findings(presentation, "PSL1407").Single();
        Apply(presentation, finding, s_services);

        Assert.IsEmpty(Findings(presentation, "PSL1407"));
        Assert.AreEqual(ImageFormat.Png, presentation.Images.FindForUse(photo.Image!.Value)!.Format);
    }

    private static List<LintFinding> Findings(Presentation presentation, string rule, LintOptions? options = null)
    {
        return [.. new DeckLinter().Lint(presentation, options ?? LintOptions.Default).Findings.Where(finding => finding.RuleId == rule)];
    }

    private static void Apply(Presentation presentation, LintFinding finding, ApplyOptions options)
    {
        ApplyResult result = presentation.Apply([.. finding.SuggestedOps], options);
        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
    }

    // The header of a lossless WebP image, which is all that is read of it here.
    private static byte[] WebP(int width, int height)
    {
        byte[] data = new byte[26];
        "RIFF"u8.CopyTo(data);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), 18);
        "WEBPVP8L"u8.CopyTo(data.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(16), 5);
        data[20] = 0x2F;
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(21), (uint)(width - 1) | ((uint)(height - 1) << 14));
        return data;
    }

    private sealed class BlankImages : IImageProcessingService
    {
        public ReadOnlyMemory<byte> RenderSvgFallback(PresentationImage svg, int pixelWidth, int pixelHeight, CancellationToken cancellationToken)
        {
            return PictureDeck.Png(pixelWidth, pixelHeight);
        }

        public ImageInfo ValidateDecodable(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            throw new NotSupportedException("The tests validate nothing.");
        }

        public ReadOnlyMemory<byte> CropAndRecode(PresentationImage image, ImagePixelRect visible, RecodeOptions options, CancellationToken cancellationToken)
        {
            return PictureDeck.Png(visible.Width, visible.Height);
        }

        public ReadOnlyMemory<byte> Downsample(PresentationImage image, int pixelWidth, int pixelHeight, RecodeOptions options, CancellationToken cancellationToken)
        {
            return PictureDeck.Png(pixelWidth, pixelHeight);
        }
    }

    private sealed class ToPng : IImageTranscoder
    {
        public ReadOnlyMemory<byte>? Transcode(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            return PictureDeck.Png(400, 200);
        }

        public ReadOnlyMemory<byte>? Reorient(ReadOnlyMemory<byte> data, CancellationToken cancellationToken)
        {
            return null;
        }
    }
}
