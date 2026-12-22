// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Objects;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-090")]
[Requirement("IR-MED-002")]
public sealed class OleObjectFrameTests
{
    [TestMethod]
    public void Frame_ExposesWhatItIsGiven_AndTheCopyHasTheSame()
    {
        var link = new LinkedOle(new Uri("file:///c:/a.xlsx"), true);
        var preview = new PictureFill(new Blip());
        var frame = new OleObjectFrame(link)
        {
            ProgId = "Excel.Sheet.12",
            ObjectName = "Object 1",
            DisplayAsIcon = true,
            Preview = preview,
            PreviewTitle = "title",
            FollowColorScheme = OleColorScheme.Full,
            ImageSize = new Size2D(new Length(10), new Length(20)),
        };

        var copy = (OleObjectFrame)((IDetachedCopy)frame).CopyContent();

        Assert.AreEqual(typeof(GraphicFrame), copy.GetType().BaseType);
        Assert.AreEqual(ShapeKind.OleObject, copy.Kind);
        Assert.AreEqual("http://schemas.openxmlformats.org/presentationml/2006/ole", copy.GraphicDataUri);
        Assert.AreEqual("Excel.Sheet.12", copy.ProgId);
        Assert.AreEqual("Object 1", copy.ObjectName);
        Assert.IsTrue(copy.DisplayAsIcon);
        Assert.AreSame(link, copy.Source);
        Assert.AreSame(preview, copy.Preview);
        Assert.AreEqual("title", copy.PreviewTitle);
        Assert.AreEqual(OleColorScheme.Full, copy.FollowColorScheme);
        Assert.AreEqual(new Size2D(new Length(10), new Length(20)), copy.ImageSize);
    }

    [TestMethod]
    public void Setters_VersionOnlyRealChanges()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        var frame = new OleObjectFrame(new EmbeddedOle(new OleEmbeddedData(default(BlobId), OleDataKind.CompoundFile)));
        slide.Shapes.Shapes.Add(frame);
        long version = presentation.Version;

        frame.ProgId = "Package";
        frame.ProgId = "Package";

        Assert.AreEqual(version + 1, presentation.Version);
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => frame.FollowColorScheme = (OleColorScheme)9);
    }

    [TestMethod]
    public void Preview_IsAUseOfTheImage_AndFollowsReplacement()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        PresentationImage first = presentation.Images.Add(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1 });
        PresentationImage second = presentation.Images.Add(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 2 });
        var frame = new OleObjectFrame(new LinkedOle(new Uri("file:///c:/a.bin"), false)) { Preview = new PictureFill(new Blip(first.Reference)) };
        slide.Shapes.Shapes.Add(frame);

        Assert.HasCount(1, first.Usages);
        presentation.Images.ReplaceEverywhere(first, second);

        Assert.AreEqual(second.Id, frame.Preview!.Blip.Image!.Value.Id);
        Assert.IsEmpty(first.Usages);
    }
}
