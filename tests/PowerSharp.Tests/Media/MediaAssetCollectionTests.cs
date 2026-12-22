// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Media;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Media;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MED-001")]
[Requirement("FR-MED-002")]
[Requirement("FR-MED-005")]
[Requirement("FR-MED-007")]
[Requirement("FR-MED-008")]
[Requirement("IR-MED-004")]
public sealed class MediaAssetCollectionTests
{
    private static byte[] Bytes(int seed, int length = 100)
    {
        return [.. Enumerable.Range(0, length).Select(i => (byte)(i + seed))];
    }

    [TestMethod]
    public void Add_SameBytesFromMemoryAndStream_IsOneAsset()
    {
        using var presentation = Presentation.Create();

        MediaAsset first = presentation.Media.Add(Bytes(1), "video/mp4");
        MediaAsset second = presentation.Media.Add(new MemoryStream(Bytes(1)), fileExtension: ".mp4");
        MediaAsset other = presentation.Media.Add(Bytes(2), "audio/mpeg");

        Assert.AreSame(first, second);
        Assert.HasCount(2, presentation.Media);
        Assert.AreEqual(MediaKind.Video, first.Kind);
        Assert.AreEqual("mp4", first.FileExtension);
        Assert.AreEqual(100L, first.Length);
        Assert.AreEqual(MediaKind.Audio, other.Kind);
        Assert.AreEqual("mp3", other.FileExtension);
    }

    [TestMethod]
    public void Add_WithoutContentTypeOrKnownExtension_Throws()
    {
        using var presentation = Presentation.Create();

        _ = Assert.ThrowsExactly<ArgumentException>(() => presentation.Media.Add(Bytes(1), fileExtension: "xyz"));
        Assert.IsEmpty(presentation.Media);
    }

    [TestMethod]
    public void OpenRead_ReadsOnlyWhatIsAskedFor()
    {
        using var presentation = Presentation.Create();
        MediaAsset asset = presentation.Media.Add(Bytes(3, 1000), "audio/wav");
        long before = presentation.Blobs.Metrics.TotalBytesRead;

        using (Stream stream = asset.OpenRead())
        {
            Span<byte> head = stackalloc byte[4];
            stream.ReadExactly(head);
            CollectionAssert.AreEqual(new byte[] { 3, 4, 5, 6 }, head.ToArray());
        }

        Assert.AreEqual(4L, presentation.Blobs.Metrics.TotalBytesRead - before);
    }

    [TestMethod]
    public void HyperlinkSound_IsTheAssetWithItsBytes_AndKeepsItFromRemoval()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(default, default));
        MediaAsset used = presentation.Media.Add(Bytes(4), "audio/wav");
        _ = presentation.Media.Add(Bytes(5), "audio/wav");
        var sound = HyperlinkSound.FromWav("a.wav", Bytes(4));
        shape.ClickAction = Hyperlink.NextSlide with { Sound = sound };

        Assert.AreSame(used, presentation.Media.Find(sound));
        Assert.AreEqual(1, presentation.Media.RemoveUnused());
        Assert.AreSame(used, presentation.Media.Single());
    }

    [TestMethod]
    public void HyperlinkSoundNotAddedByTheCaller_IsListed()
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(default, default));
        Assert.IsEmpty(presentation.Media);

        shape.ClickAction = Hyperlink.NextSlide with { Sound = HyperlinkSound.FromWav("a.wav", Bytes(6)) };

        Assert.AreEqual("audio/wav", presentation.Media.Single().ContentType);
    }

    [TestMethod]
    public void LoadedMediaParts_AreListedOncePerContent_WithoutBeingStored()
    {
        using var saved = new MemoryStream();
        using (var presentation = Presentation.Create())
        {
            presentation.Save(saved, DocumentFormat.Pptx);
        }

        using MemoryStream package = AddMedia(saved, ("media1.mp4", Bytes(7)), ("media2.mp4", Bytes(8, 90)), ("media3.mp4", Bytes(7)));
        using var loaded = Presentation.Load(package);
        int blobs = loaded.Blobs.Count;

        Assert.HasCount(2, loaded.Media);
        MediaAsset single = loaded.Media.Single(asset => asset.Length == 90);
        Assert.AreEqual("video/mp4", single.ContentType);
        Assert.AreEqual("mp4", single.FileExtension);
        using var content = new MemoryStream();
        using (Stream stream = single.OpenRead())
        {
            stream.CopyTo(content);
        }

        CollectionAssert.AreEqual(Bytes(8, 90), content.ToArray());

        // Only the two parts of equal length were read to compare them; they are one blob.
        Assert.AreEqual(blobs + 1, loaded.Blobs.Count);
        Assert.AreEqual(0, loaded.Media.RemoveUnused());
    }

    private static MemoryStream AddMedia(MemoryStream saved, params (string Name, byte[] Data)[] parts)
    {
        var package = new MemoryStream();
        package.Write(saved.ToArray());
        using (var zip = new ZipArchive(package, ZipArchiveMode.Update, leaveOpen: true))
        {
            var relationships = new StringBuilder();
            for (int i = 0; i < parts.Length; i++)
            {
                using (Stream target = zip.CreateEntry("ppt/media/" + parts[i].Name).Open())
                {
                    target.Write(parts[i].Data);
                }

                relationships.Append("<Relationship Id=\"rIdMedia").Append(i)
                    .Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/video\" Target=\"media/")
                    .Append(parts[i].Name).Append("\"/>");
            }

            Rewrite(zip, "ppt/_rels/presentation.xml.rels", "</Relationships>", relationships + "</Relationships>");
            Rewrite(zip, "[Content_Types].xml", "</Types>", "<Default Extension=\"mp4\" ContentType=\"video/mp4\"/></Types>");
        }

        package.Position = 0;
        return package;
    }

    private static void Rewrite(ZipArchive zip, string name, string find, string replacement)
    {
        ZipArchiveEntry entry = zip.GetEntry(name)!;
        string text;
        using (var reader = new StreamReader(entry.Open()))
        {
            text = reader.ReadToEnd();
        }

        entry.Delete();
        using var writer = new StreamWriter(zip.CreateEntry(name).Open());
        writer.Write(text.Replace(find, replacement, StringComparison.Ordinal));
    }
}
