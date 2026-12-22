// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-093")]
[Requirement("FR-MED-099")]
public sealed class OleDisplayTests
{
    private static readonly PictureFill s_content = new(new Blip(), dpi: 96);
    private static readonly PictureFill s_icon = new(new Blip(), dpi: 72);

    private static OleObjectFrame Frame(out Presentation presentation, IOleIconRenderer? renderer = null)
    {
        presentation = Presentation.Create();
        presentation.OleIconRenderer = renderer;
        var frame = new OleObjectFrame(new EmbeddedOle(new OleEmbeddedData(default(BlobId), OleDataKind.OoxmlPackage))) { ProgId = "Excel.Sheet.12", Preview = s_content };
        presentation.Slides.Add(presentation.Layouts[0]).Shapes.Shapes.AttachLast(frame);
        return frame;
    }

    [TestMethod]
    public void WithoutARenderer_ThePreviewStays_AndIsStale()
    {
        OleObjectFrame frame = Frame(out _);

        frame.DisplayAsIcon = true;

        Assert.IsTrue(frame.DisplayAsIcon);
        Assert.AreEqual(s_content, frame.Preview);
        Assert.IsTrue(frame.IsPreviewStale);
        frame.DisplayAsIcon = false;
        Assert.AreEqual(s_content, frame.Preview);
        Assert.IsFalse(frame.IsPreviewStale, "The preview shows the content again.");
    }

    [TestMethod]
    public void ASuppliedPreview_IsUsed_AndNotStale()
    {
        OleObjectFrame frame = Frame(out _, new Renderer(ObjectDecks.Png));

        frame.SetDisplayAsIcon(true, s_icon);

        Assert.AreEqual(s_icon, frame.Preview);
        Assert.IsFalse(frame.IsPreviewStale);
        frame.DisplayAsIcon = false;
        Assert.AreEqual(s_icon, frame.Preview);
        Assert.IsTrue(frame.IsPreviewStale);
        frame.Preview = s_content;
        Assert.IsFalse(frame.IsPreviewStale);
    }

    [TestMethod]
    public void ARegisteredRenderer_DrawsTheIconWithTheLabel()
    {
        var renderer = new Renderer(ObjectDecks.Png);
        OleObjectFrame frame = Frame(out Presentation presentation, renderer);
        frame.ObjectName = "Budget";

        frame.DisplayAsIcon = true;
        frame.DisplayAsIcon = true;

        OleIconRequest request = Assert.ContainsSingle(renderer.Requests);
        Assert.AreEqual("Budget", request.Label);
        Assert.AreEqual("Excel.Sheet.12", request.ProgId);
        Assert.IsFalse(frame.IsPreviewStale);
        Assert.AreEqual(presentation.Images[0].Reference, frame.Preview!.Blip.Image);
    }

    [TestMethod]
    public void ARendererThatDrawsNothing_LeavesThePreviewStale()
    {
        OleObjectFrame frame = Frame(out _, new Renderer([]));

        frame.DisplayAsIcon = true;

        Assert.AreEqual(s_content, frame.Preview);
        Assert.IsTrue(frame.IsPreviewStale);
    }

    [TestMethod]
    public void TheTitleOfThePreview_StaysWhenTheFormChanges()
    {
        OleObjectFrame frame = Frame(out _);
        frame.PreviewTitle = "Table";

        frame.SetDisplayAsIcon(true, s_icon);

        Assert.AreEqual("Table", frame.PreviewTitle);
    }

    private sealed class Renderer(byte[] image) : IOleIconRenderer
    {
        public List<OleIconRequest> Requests { get; } = [];

        public ReadOnlyMemory<byte> RenderIcon(OleIconRequest request)
        {
            Requests.Add(request);
            return image;
        }
    }
}
