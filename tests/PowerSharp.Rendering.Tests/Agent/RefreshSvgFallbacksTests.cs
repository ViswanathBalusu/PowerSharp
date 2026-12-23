// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Formats;
using PowerSharp.Pictures;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Agent;

/// <summary>T14.24.02: <c>refreshSvgFallbacks</c> renders the raster images of SVG pictures again (spec 14 section 12.3, FR-IMG-666, FR-IMG-092).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-666")]
public sealed class RefreshSvgFallbacksTests
{
    private static readonly ApplyOptions s_services = new() { Layout = RenderingLayoutServices.Default };

    [TestMethod]
    [DataRow(0.5, 48, 24)]
    [DataRow(2.0, 192, 96)]
    [DataRow(4.0, 384, 192)]
    public void TheFallbackHasTheSizeOfTheScale(double scale, int width, int height)
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = SvgPicture(deck);

        ApplyResult result = deck.Presentation.Apply([new RefreshSvgFallbacksOperation { Scale = scale }], s_services);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        PresentationImage fallback = deck.ImageOf(frame);
        Assert.AreEqual((width, height), (fallback.Info.PixelWidth, fallback.Info.PixelHeight));
        Assert.IsNotNull(frame.Fill.Blip.SvgImage);
    }

    [TestMethod]
    public void Errors()
    {
        using var deck = new CompressionDeck();
        _ = SvgPicture(deck);
        PictureFrame raster = deck.Picture(deck.Add(CompressionDeck.Png(10, 10)), CompressionDeck.Inch, CompressionDeck.Inch);

        string Code(RefreshSvgFallbacksOperation operation, ApplyOptions options)
        {
            return deck.Presentation.Apply([operation], options).Errors[0].Code;
        }

        Assert.AreEqual("PSA3806", Code(new RefreshSvgFallbacksOperation { Scale = 0.4 }, s_services));
        Assert.AreEqual("PSA3806", Code(new RefreshSvgFallbacksOperation { Scale = 4.5 }, s_services));
        Assert.AreEqual("PSA1410", Code(new RefreshSvgFallbacksOperation { Scope = [ElementRef.Of(raster).ToString()] }, s_services));
        Assert.AreEqual("PSA1413", Code(new RefreshSvgFallbacksOperation(), ApplyOptions.Default));
    }

    // A picture of an SVG image of 96 by 48 pixels whose fallback is the placeholder.
    private static PictureFrame SvgPicture(CompressionDeck deck)
    {
        var svg = SvgImage.FromText("<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"96\" height=\"48\"><rect width=\"96\" height=\"48\" fill=\"#C00000\"/></svg>");
        SvgImagePair pair = deck.Presentation.Images.AddSvg(svg, new AddSvgOptions(Policy: SvgFallbackPolicy.Placeholder));
        PictureFrame frame = deck.Picture(pair.Fallback, CompressionDeck.Inch, CompressionDeck.Inch / 2);
        frame.Fill = frame.Fill with { Blip = deck.Presentation.Images.CreateBlip(pair.Svg) };
        return frame;
    }
}
