// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.Media;
using PowerSharp.Tests.Pictures;
using static PowerSharp.Tests.Agent.Operations.Pictures.PictureOps;

namespace PowerSharp.Tests.Agent.Operations.Pictures;

/// <summary>T14.23.03: the sources of the picture operations (FR-IMG-668).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-668")]
public sealed class ImageSourceTests
{
    [TestMethod]
    public void EachSourceKind_GivesThePicture_AndReusesTheBytes()
    {
        using Presentation presentation = Deck();
        var files = new MediaOps.Files(new Dictionary<string, byte[]> { ["cat.png"] = PictureDeck.Png(400, 200) });
        var options = new ApplyOptions { Resources = files };
        string held = presentation.Images.Single().Ref;
        ImageSourceSpecJson[] sources =
        [
            new() { Image = held },
            Source(400, 200),
            new() { Path = "cat.png" },
        ];

        foreach (ImageSourceSpecJson source in sources)
        {
            _ = Kit.Apply(presentation, options, new AddPictureOperation { Target = SlideRef(presentation), Source = source }).Applied();
        }

        _ = Kit.Apply(presentation, new AddPictureOperation
        {
            Target = SlideRef(presentation),
            Source = new ImageSourceSpecJson { Svg = "<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"10\" height=\"10\"/>" },
            SvgFallback = Uri(10, 10),
        }).Applied();

        PictureFrame[] pictures = [.. presentation.Slides[0].Shapes.Shapes.OfType<PictureFrame>()];
        Assert.HasCount(5, pictures);
        Assert.AreEqual(1, pictures.Take(4).Select(static picture => picture.Image).Distinct().Count());
        Assert.IsNotNull(pictures[4].Fill.Blip.SvgImage);
    }

    [TestMethod]
    [DataRow("data:text/plain;base64,AAAA", "PSA1411")]
    [DataRow("data:image/png,abc", "PSA1411")]
    [DataRow("data:image/png;base64,@@@@", "PSA1411")]
    [DataRow("data:image/png;base64,AQIDBA==", "PSA1401")]
    public void ABadDataUri_IsReported(string uri, string code)
    {
        using Presentation presentation = Deck();

        OpError error = Error(presentation, new AddPictureOperation { Target = SlideRef(presentation), Source = new ImageSourceSpecJson { DataUri = uri } });

        Assert.AreEqual(code, error.Code);
        Assert.IsFalse(string.IsNullOrEmpty(error.Hint));
    }

    [TestMethod]
    public void EverySourceError_HasItsCode()
    {
        using Presentation presentation = Deck();
        string slide = SlideRef(presentation);
        string Code(ImageSourceSpecJson source, ApplyOptions? options = null)
        {
            return Error(presentation, new AddPictureOperation { Target = slide, Source = source }, options).Code;
        }

        var none = new ApplyOptions { Resources = new MediaOps.Files([]) };

        Assert.AreEqual("PSA1407", Code(new ImageSourceSpecJson()));
        Assert.AreEqual("PSA1407", Code(Source(1, 1) with { Path = "a.png" }));
        Assert.AreEqual("PSA1408", Code(new ImageSourceSpecJson { Image = "image:00000000" }));
        Assert.AreEqual("PSA1402", Code(new ImageSourceSpecJson { Path = "a.png" }));
        Assert.AreEqual("PSA1402", Code(new ImageSourceSpecJson { Path = "a.png" }, none));
        Assert.AreEqual("PSA1403", Code(Source(100_000, 2)));
        Assert.AreEqual("PSA1403", Code(new ImageSourceSpecJson { Svg = new string(' ', (8 * 1024 * 1024) + 1) }));
        Assert.AreEqual("PSA1401", Code(new ImageSourceSpecJson { Svg = "<html/>" }));
    }
}
