// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Linq;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Drawing;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Tables;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>What only DrawingML can say about a shape comes back from its <c>metroBlob</c> (T22.21.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class MetroBlobWriterTests
{
    [TestMethod]
    [Requirement("FR-PPT-333")]
    public void GlowAndBevel_ComeBack()
    {
        using Presentation presentation = Create(out AutoShape shape);
        var effects = new EffectList(Glow: new Glow(ColorSpec.FromHex("FFC000"), new Length(63_500)));
        var solid = new Shape3D(null, null, null, PresetMaterial.Matte, new Bevel3D(new Length(76_200), new Length(38_100), BevelPreset.Circle), null, null, null);
        shape.Format.Effects = effects;
        shape.Format.Shape3D = solid;

        var written = WrittenPpt.Write(presentation);
        var again = (AutoShape)written.Presentation.Slides[0].Shapes.Shapes[0];

        Assert.AreEqual(effects, again.Format.Effects);
        Assert.AreEqual(solid, again.Format.Shape3D);
        Assert.AreEqual((shape.Name, shape.Id, "Text"), (again.Name, again.Id, ((Run)again.TextBody!.Paragraphs[0].Items[0]).Text));
        Assert.IsFalse(written.ReadCodes.Contains("PS2211"));
        var old = (AutoShape)WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false }).Presentation.Slides[0].Shapes.Shapes[0];
        Assert.IsNull(old.Format.Shape3D);
    }

    /// <summary>The binary shape has a property for the alternative text, and none for its title or the mark of a decorative shape (T35.13.03).</summary>
    [TestMethod]
    [Requirement("FR-PPT-333")]
    [Requirement("NFR-NFR-213")]
    [DataRow(true, null)]
    [DataRow(false, "Title")]
    public void AccessibilityWithoutABinaryForm_ComesBack(bool decorative, string? title)
    {
        using Presentation presentation = Create(out AutoShape shape);
        shape.IsDecorative = decorative;
        shape.AltTextTitle = title;
        shape.AltText = "What it shows";

        Shape again = WrittenPpt.Write(presentation).Presentation.Slides[0].Shapes.Shapes[0];

        Assert.AreEqual((decorative, title, "What it shows"), (again.IsDecorative, again.AltTextTitle, again.AltText));
    }

    /// <summary>A group has no DrawingML of its own in the file, so tags keep what its binary form has no property for. They are not tags of the user.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-213")]
    [DataRow(true, null)]
    [DataRow(false, "Title")]
    [DataRow(true, "Title")]
    [DataRow(false, null)]
    public void AccessibilityOfAGroup_ComesBack(bool decorative, string? title)
    {
        using Presentation presentation = Create(out AutoShape shape);
        ShapeTree tree = presentation.Slides[0].Shapes;
        GroupShape group = tree.Group([shape, tree.Shapes.AddAutoShape(PresetShape.Ellipse, PictureDeck.Box(0, 0, 914_400, 914_400))]);
        group.IsDecorative = decorative;
        group.AltTextTitle = title;
        group.AltText = "What it shows";
        group.CustomData.Tags.Add("OWN", "1");

        Presentation read = WrittenPpt.Write(presentation).Presentation;
        var again = (GroupShape)read.Slides[0].Shapes.Shapes[0];

        Assert.AreEqual((decorative, title, "What it shows", 2), (again.IsDecorative, again.AltTextTitle, again.AltText, again.Shapes.Count));
        Assert.AreEqual("OWN", string.Join(' ', again.CustomData.Tags.Select(static tag => tag.Name)));
        var third = (GroupShape)WrittenPpt.Write(read).Presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual((decorative, title), (third.IsDecorative, third.AltTextTitle));
        var old = (GroupShape)WrittenPpt.Write(presentation, new PptSaveOptions { WriteRoundTripRecords = false }).Presentation.Slides[0].Shapes.Shapes[0];
        Assert.IsNull(old.AltTextTitle);
    }

    [TestMethod]
    [Requirement("FR-PPT-333")]
    public void PlainShape_HasNone()
    {
        using Presentation presentation = Create(out AutoShape shape);
        shape.Format.Fill = Fill.Solid(ColorSpec.FromHex("336699"));

        Assert.IsNull(FindBlob(WrittenPpt.Write(presentation)));
    }

    [TestMethod]
    [Requirement("FR-PPT-333")]
    public void TextAndPresetsWithoutABinaryForm_ComeBack()
    {
        using Presentation presentation = Create(out AutoShape shape, PresetShape.Cloud);
        RunProperties run = ((Run)shape.TextBody!.Paragraphs[0].Items[0]).Properties;
        run.Highlight = ColorSpec.FromHex("FFFF00");

        var again = (AutoShape)WrittenPpt.Write(presentation).Presentation.Slides[0].Shapes.Shapes[0];

        Assert.AreEqual(PresetShape.Cloud, ((PresetGeometry)again.GetEffectiveGeometry().Value).Preset);
        Assert.AreEqual(ColorSpec.FromHex("FFFF00"), ((Run)again.TextBody!.Paragraphs[0].Items[0]).Properties.Highlight);
    }

    [TestMethod]
    [Requirement("FR-PPT-333")]
    public void Table_KeepsItsStyle()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutType.Blank));
        Table table = slide.Shapes.Shapes.AddTable(2, 3);

        var written = WrittenPpt.Write(presentation);

        var again = (Table)written.Presentation.Slides[0].Shapes.Shapes[0];
        Assert.AreEqual(table.Style, again.Style);
        Assert.IsFalse(written.ReadCodes.Contains("PS2211"));
        using var package = new ZipArchive(new MemoryStream(FindBlob(written)!), ZipArchiveMode.Read);
        Assert.IsNotNull(package.GetEntry("drs/e2oDoc.xml"));
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    public void BlobThatWasRead_StaysUntilTheShapeChanges()
    {
        using Presentation presentation = Create(out AutoShape shape);
        shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));
        var first = WrittenPpt.Write(presentation);

        byte[] again = FindBlob(WrittenPpt.Write(first.Presentation))!;
        ((AutoShape)first.Presentation.Slides[0].Shapes.Shapes[0]).Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(12_700)));
        byte[] changed = FindBlob(WrittenPpt.Write(first.Presentation))!;

        CollectionAssert.AreEqual(FindBlob(first), again);
        CollectionAssert.AreNotEqual(again, changed);
    }

    [TestMethod]
    [Requirement("FR-PPT-333")]
    public void Package_HasThePicturesOfItsShapeOnly()
    {
        using Presentation presentation = Create(out AutoShape shape);
        shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        PictureFrame picture = shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(1, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        picture.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));
        _ = shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(2, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));

        byte[][] blobs = [.. WrittenPpt.Write(presentation).Slides.SelectMany(FindBlobs)];

        Assert.HasCount(2, blobs);
        Assert.IsEmpty(Pictures(blobs[0]));
        CollectionAssert.AreEqual(PictureDeck.Png(1, 1), Pictures(blobs[1]).Single());

        static byte[][] Pictures(byte[] blob)
        {
            using var package = new ZipArchive(new MemoryStream(blob), ZipArchiveMode.Read);
            return [.. package.Entries.Where(static entry => entry.FullName.Contains("media/", StringComparison.Ordinal)).Select(static entry =>
            {
                using Stream input = entry.Open();
                using var copy = new MemoryStream();
                input.CopyTo(copy);
                return copy.ToArray();
            })];
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    [DataRow("text")]
    [DataRow("detached")]
    [DataRow("clear")]
    [DataRow("batch")]
    [DataRow("copy")]
    public void ShapeThatWasRead_CountsAsChangedAfterEveryKindOfEdit(string edit)
    {
        using Presentation presentation = Create(out AutoShape shape);
        shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));
        Presentation read = WrittenPpt.Write(presentation).Presentation;
        ShapeCollection shapes = read.Slides[0].Shapes.Shapes;
        var loaded = (AutoShape)shapes[0];
        Assert.IsTrue(read.PptShapePackages!.IsCurrent(loaded));

        switch (edit)
        {
            case "text":
                ((Run)loaded.TextBody!.Paragraphs[0].Items[0]).Properties.Highlight = ColorSpec.FromHex("FFFF00");
                break;
            case "detached":
                // Nobody hears of a change to a shape that is out of the presentation.
                _ = shapes.Remove(loaded);
                loaded.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(12_700)));
                shapes.Add(loaded);
                break;
            case "clear":
                shapes.Clear();
                break;
            case "batch":
                using (ChangeBatch.Begin(loaded))
                {
                    loaded.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(12_700)));
                }

                break;
            default:
                loaded = (AutoShape)read.Slides.AddClone(read.Slides[0]).Shapes.Shapes[0];
                break;
        }

        Assert.IsFalse(read.PptShapePackages.IsCurrent(loaded));
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    public void BlobThatWasRead_StaysWhenAnotherShapeChanges()
    {
        using Presentation presentation = Create(out AutoShape shape);
        shape.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));
        Presentation read = WrittenPpt.Write(presentation).Presentation;
        ShapeCollection shapes = read.Slides[0].Shapes.Shapes;

        shapes.AddAutoShape(PresetShape.Cloud, PictureDeck.Box(0, 0, 914_400, 914_400)).Name = "Other";

        Assert.IsTrue(read.PptShapePackages!.IsCurrent(shapes[0]));
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    public void BlobThatWasRead_IsNewWhenAPictureChanges()
    {
        using Presentation presentation = Create(out AutoShape shape);
        PictureFrame picture = presentation.Slides[0].Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(1, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        picture.Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));
        Presentation first = WrittenPpt.Write(presentation).Presentation;
        PictureFrame read = first.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single();

        read.Fill = read.Fill with { Blip = read.Fill.Blip with { Image = first.Images.Add(PictureDeck.Png(2, 1)).Reference } };
        Presentation second = WrittenPpt.Write(first).Presentation;
        PictureFrame again = second.Slides[0].Shapes.Shapes.OfType<PictureFrame>().Single();

        CollectionAssert.AreEqual(PictureDeck.Png(2, 1), second.Images.FindForUse(again.Image!.Value)!.ReadAllBytes().ToArray());
        Assert.AreEqual(picture.Format.Effects, again.Format.Effects);
    }

    [TestMethod]
    [Requirement("FR-PPT-290")]
    [TestCategory(TestCategories.Integration)]
    public void BlobsOfPowerPoint_StayAsTheyWere()
    {
        using Presentation presentation = PptCorpus.Load("ppt-round-trip");
        byte[][] before = [.. WrittenPpt.ReadCorpus("ppt-round-trip").Where(static record => record.Type == RecordType.Slide).SelectMany(FindBlobs)];

        byte[][] after = [.. WrittenPpt.Write(presentation).Slides.SelectMany(FindBlobs)];

        // New is the DrawingML of a placeholder whose text the reader takes from the binary shape, and of an effect whose binary shape was a larger picture.
        int kept = before.Count(blob => after.Any(item => item.AsSpan().SequenceEqual(blob)));
        Assert.IsGreaterThan(0, kept);
        Assert.IsGreaterThan(0, kept);
        Assert.HasCount(before.Length, after, $"{kept} kept");
    }

    private static Presentation Create(out AutoShape shape, PresetShape preset = PresetShape.Rectangle)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutType.Blank));
        shape = slide.Shapes.Shapes.AddAutoShape(preset, PictureDeck.Box(1_270_000, 1_270_000, 2_540_000, 1_270_000));
        _ = shape.EnsureTextBody().Paragraphs[0].AppendRun("Text");
        return presentation;
    }

    private static byte[]? FindBlob(WrittenPpt written)
    {
        return written.Slides.SelectMany(FindBlobs).FirstOrDefault();
    }

    // PowerPoint has packages without a shape too, on the cells of a table for example.
    private static bool HasShape(byte[] blob)
    {
        using var package = new ZipArchive(new MemoryStream(blob), ZipArchiveMode.Read);
        return package.GetEntry("drs/shapexml.xml") is not null || package.GetEntry("drs/e2oDoc.xml") is not null;
    }

    private static IEnumerable<byte[]> FindBlobs(WrittenRecord page)
    {
        foreach (WrittenRecord table in page.All.Where(static record => record.Type is RecordType.OfficeArtFOPT or RecordType.OfficeArtTertiaryFOPT))
        {
            int at = table.Instance * 6;
            for (int i = 0; i < table.Instance; i++)
            {
                ushort id = BitConverter.ToUInt16(table.Body, i * 6);
                int length = (id & 0x8000) != 0 ? BitConverter.ToInt32(table.Body, (i * 6) + 2) : 0;
                if ((id & 0x3FFF) == PropertyIds.MetroBlob && HasShape(table.Body.AsSpan(at, length).ToArray()))
                {
                    yield return table.Body.AsSpan(at, length).ToArray();
                }

                at += length;
            }
        }
    }
}
