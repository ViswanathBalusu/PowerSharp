// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Pictures;

/// <summary>
/// Embedding of linked pictures through a resolver that answers from a table (T14.10.05, spec 14 FR-IMG-071, FR-IMG-074): found, denied, not found, bytes that are no image, and
/// the link kept or cleared.
/// </summary>
[TestClass]
public sealed class LinkedImageEmbedderTests
{
    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly string[] s_requested = ["found.png", "denied.png", "missing.png", "text.png"];

    private static byte[] Png(int width)
    {
        byte[] data = new byte[33];
        s_pngSignature.CopyTo(data, 0);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(8), 13);
        "IHDR"u8.CopyTo(data.AsSpan(12));
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(16), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(20), 1);
        data[24] = 8;
        data[25] = 6;
        return data;
    }

    private static IResourceResolver Resolver(List<ResourceRequest> requests)
    {
        return ResourceResolvers.Callback((request, _) =>
        {
            requests.Add(request);
            string name = request.Target[(request.Target.LastIndexOf('/') + 1)..];
            ResourceResolution resolution = name switch
            {
                "found.png" => Provide(Png(7)),
                "text.png" => Provide("no image"u8.ToArray()),
                "denied.png" => new ResourceResolution.Denied("not on the list"),
                _ => new ResourceResolution.NotFound(),
            };
            return ValueTask.FromResult(resolution);
        });

        static ResourceResolution Provide(byte[] data)
        {
            return new ResourceResolution.Provided(new ResourceContent(_ => ValueTask.FromResult<Stream>(new MemoryStream(data, writable: false)), data.Length, null));
        }
    }

    private static PictureFrame AddLinked(SlideBase page, string target, ImageReference? cached = null)
    {
        var frame = new PictureFrame { Fill = new PictureFill(new Blip(cached, new Uri(target, UriKind.RelativeOrAbsolute))) };
        page.Shapes.Shapes.Add(frame);
        return frame;
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void AFoundLink_IsEmbedded_AndKeptOnlyWhenAsked(bool keepLink)
    {
        using Presentation presentation = NewPresentation();
        PictureFrame frame = AddLinked(AddSlide(presentation), "found.png");
        var requests = new List<ResourceRequest>();
        long version = presentation.Version;

        LinkedImageResult result = frame.EmbedLinkedImage(Resolver(requests), keepLink, new Uri("https://example.com/decks/a.pptx"))!;

        Assert.IsTrue(result.IsEmbedded);
        Assert.IsNull(result.Diagnostic);
        Assert.AreEqual(result.Image!.Reference, frame.Fill.Blip.Image);
        Assert.AreEqual(7u, (uint)result.Image.Info.PixelWidth);
        Assert.AreEqual(keepLink ? "found.png" : null, frame.Fill.Blip.Link?.OriginalString);
        Assert.AreEqual(new Uri("https://example.com/decks/found.png"), requests.Single().ResolvedUri);
        Assert.AreEqual(version + 1, presentation.Version);
    }

    [TestMethod]
    [DataRow("denied.png")]
    [DataRow("missing.png")]
    [DataRow("text.png")]
    public void ALinkThatGivesNoImage_LeavesThePicture_AndIsReportedAsPs1405(string name)
    {
        using Presentation presentation = NewPresentation();
        PresentationImage cached = presentation.Images.Add(Png(1));
        PictureFrame frame = AddLinked(AddSlide(presentation), "https://example.com/" + name, cached.Reference);
        PictureFill before = frame.Fill;

        LinkedImageResult result = frame.EmbedLinkedImage(Resolver([]))!;

        Assert.IsFalse(result.IsEmbedded);
        Assert.AreEqual("PS1405", result.Diagnostic!.Code.Value);
        Assert.AreEqual(result.OwnerRef, result.Diagnostic.ElementRef);
        Assert.AreSame(before, frame.Fill);
    }

    [TestMethod]
    public void WithoutAResolverThatAllowsIt_NothingIsEmbedded_AndAPictureWithoutALinkGivesNoResult()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PictureFrame linked = AddLinked(slide, "https://example.com/found.png");
        var plain = new PictureFrame();
        slide.Shapes.Shapes.Add(plain);

        Assert.IsNull(plain.EmbedLinkedImage(ResourceResolvers.DenyAll));
        Assert.IsFalse(linked.EmbedLinkedImage(ResourceResolvers.DenyAll)!.IsEmbedded);
        Assert.IsEmpty(presentation.Images);
    }

    [TestMethod]
    public async Task AllLinkedPictures_AreEmbedded_AndOneFailureDoesNotStopTheOthers()
    {
        using Presentation presentation = NewPresentation();
        Slide slide = AddSlide(presentation);
        PictureFrame found = AddLinked(slide, "found.png");
        PictureFrame denied = AddLinked(slide, "denied.png");
        var box = new AutoShape();
        slide.Shapes.Shapes.Add(box);
        box.Format.Fill = new PictureFill(new Blip(link: new Uri("missing.png", UriKind.Relative)));
        var table = new Table([new Length(1000)], [new Length(500)]);
        slide.Shapes.Shapes.Add(table);
        table[0, 0].Format.Fill = new PictureFill(new Blip(link: new Uri("text.png", UriKind.Relative)));
        slide.Background.Properties = new BackgroundProperties(new PictureFill(new Blip(link: new Uri("found.png", UriKind.Relative))));
        var requests = new List<ResourceRequest>();

        IReadOnlyList<LinkedImageResult> results = await presentation.Images.EmbedLinkedImagesAsync(Resolver(requests), baseUri: new Uri("https://example.com/a.pptx"));

        Assert.AreEqual("found.png,found.png,denied.png,missing.png,text.png", string.Join(',', results.Select(static result => result.Link.OriginalString)));
        Assert.AreEqual("True,True,False,False,False", string.Join(',', results.Select(static result => result.IsEmbedded)));
        CollectionAssert.IsSubsetOf(requests.Select(static request => request.Target).ToArray(), s_requested);
        Assert.HasCount(1, presentation.Images);
        Assert.IsNull(found.Fill.Blip.Link);
        Assert.AreEqual(found.Fill.Blip.Image, ((PictureFill)slide.Background.Properties!.Fill).Blip.Image);
        Assert.AreEqual("denied.png", denied.Fill.Blip.Link!.OriginalString);
        Assert.IsNotNull(((PictureFill)table[0, 0].Format.Fill!).Blip.Link);
    }
}
