// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>Linked pictures of fills are resolved through the resolver of the caller and nothing else (T10.21.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-058")]
[Requirement("FR-FMT-302")]
public sealed class LinkedImageResolverTests
{
    private static readonly Uri s_link = new("https://example.invalid/picture.png");

    [TestMethod]
    public void LoadingEditingAndSaving_NeverAskTheResolver()
    {
        var resolver = new RecordingResolver();
        byte[] deck = DeckWithALinkedFill();

        using var presentation = Presentation.Load(deck, new LoadOptions { Format = DocumentFormat.Pptx, Resources = resolver });
        _ = Fill(presentation);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);

        Assert.IsEmpty(resolver.Targets);
        Assert.AreEqual(s_link, Fill(presentation).Blip.Link);
    }

    [TestMethod]
    public void EmbeddingAsksTheResolverForTheLink_AndAnUnresolvedLinkIsReported()
    {
        var resolver = new RecordingResolver();
        using var presentation = Presentation.Load(DeckWithALinkedFill(), new LoadOptions { Format = DocumentFormat.Pptx });

        LinkedImageResult result = presentation.Images.EmbedLinkedImages(resolver).Single();

        CollectionAssert.AreEqual(new[] { s_link.OriginalString }, resolver.Targets.ToArray());
        Assert.IsFalse(result.IsEmbedded);
        Assert.AreEqual("PS1405", result.Diagnostic!.Code.ToString());
        Assert.IsNull(Fill(presentation).Blip.Image);
    }

    [TestMethod]
    public void TheDenyingResolver_EmbedsNothingAndReports()
    {
        using var presentation = Presentation.Load(DeckWithALinkedFill(), new LoadOptions { Format = DocumentFormat.Pptx });

        LinkedImageResult result = presentation.Images.EmbedLinkedImages(ResourceResolvers.DenyAll).Single();

        Assert.IsFalse(result.IsEmbedded);
        Assert.AreEqual("PS1405", result.Diagnostic!.Code.ToString());
    }

    private static PictureFill Fill(Presentation presentation)
    {
        return (PictureFill)presentation.Slides[0].Shapes.Shapes.OfType<AutoShape>().Last().Format.Fill!;
    }

    private static byte[] DeckWithALinkedFill()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        AutoShape box = slide.Shapes.Shapes.AddTextBox(default, "x");
        box.Format.Fill = new PictureFill(new Blip(null, s_link));
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private sealed class RecordingResolver : IResourceResolver
    {
        public List<string> Targets { get; } = [];

        public ValueTask<ResourceResolution> ResolveAsync(ResourceRequest request, CancellationToken cancellationToken)
        {
            Targets.Add(request.Target);
            return ValueTask.FromResult<ResourceResolution>(new ResourceResolution.NotFound());
        }
    }
}
