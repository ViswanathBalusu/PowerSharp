// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Charts;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Tests.Pictures;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>The private tag with the OOXML of what the binary format cannot hold (T22.23.01, FR-PPT-370).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-370")]
public sealed class DowngradedOoxmlTagWriterTests
{
    private const int HashLength = 32;
    private static readonly XNamespace s_presentation = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private static readonly XNamespace s_drawing = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private static readonly EffectList s_glow = new(Glow: new Glow(ColorSpec.FromHex("FFC000"), new Length(63_500)));

    [TestMethod]
    public void OnlySlidesThatLoseSomething_HaveTheTag_AndOnlyWithTheOption()
    {
        using var presentation = Presentation.Create();
        AddShape(AddSlide(presentation), "Plain");
        AddShape(AddSlide(presentation), "Glowing").Format.Effects = s_glow;

        WrittenRecord[] slides = Save(presentation);

        Assert.IsNull(FindTag(slides[0]));
        Assert.IsNotNull(FindTag(slides[1]));
        Assert.IsTrue(Save(presentation, isOn: false).All(static slide => FindTag(slide) is null));
    }

    [TestMethod]
    public void Package_HasTheElementsWithALoss_InTheirOrder()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        AddShape(slide, "Second").Format.Effects = s_glow;
        AddShape(slide, "Plain");
        AddShape(slide, "Third").Format.Effects = new EffectList(SoftEdge: new SoftEdge(new Length(63_500)));

        using ZipArchive package = OpenPackage(Save(presentation)[0]);

        XElement[] elements = [.. Elements(package)];
        WrittenRecord.AreEqual(elements.Select(NameOf), "Second", "Third");
        Assert.IsTrue(elements.All(static element => element.Name == s_presentation + "sp"));
        Assert.AreEqual("63500", elements[0].Descendants(s_drawing + "glow").Single().Attribute("rad")!.Value);
        Assert.AreEqual("63500", elements[1].Descendants(s_drawing + "softEdge").Single().Attribute("rad")!.Value);
        Assert.AreEqual(slide.Shapes.Shapes[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture), IdOf(elements[0]));
    }

    [TestMethod]
    public void Package_HasThePartsThatAnElementLeadsTo_AndNoOthers()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        _ = slide.Shapes.Shapes.AddChart(ChartType.Pie, PictureDeck.Box(0, 0, 900_000, 900_000));
        PictureFrame picture = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(1, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));
        picture.Format.Effects = s_glow;
        picture.ClickAction = Hyperlink.ToSlide(AddSlide(presentation));
        _ = slide.Shapes.Shapes.AddPicture(presentation.Images.Add(PictureDeck.Png(2, 1)).Reference, PictureDeck.Box(0, 0, 914_400, 914_400));

        using ZipArchive package = OpenPackage(Save(presentation)[0]);

        string[] names = [.. package.Entries.Select(static entry => entry.FullName)];
        Assert.HasCount(1, names.Where(static name => name.StartsWith("ppt/charts/chart", StringComparison.Ordinal)));
        Assert.HasCount(1, names.Where(static name => name.StartsWith("ppt/embeddings/", StringComparison.Ordinal)));
        CollectionAssert.AreEqual(PictureDeck.Png(1, 1), Read(package, names.Single(static name => name.StartsWith("ppt/media/", StringComparison.Ordinal))));

        // The link leads to the second slide, which is not in the package.
        Assert.IsFalse(names.Any(static name => name.StartsWith("ppt/slide", StringComparison.Ordinal)));
        string links = Encoding.UTF8.GetString(Read(package, "ppt/elements/_rels/element2.xml.rels"));
        Assert.Contains("slides/slide2.xml", links);
    }

    [TestMethod]
    public void TransitionAndComments_AreWithTheSlide()
    {
        using var presentation = Presentation.Create();
        Slide slide = AddSlide(presentation);
        slide.GetOrCreateTransition().Set(TransitionKind.Vortex);
        Comment comment = slide.Comments.Add(presentation.CommentAuthors.Add("Ada", "A"), "question", new CommentOptions { Storage = CommentStorage.Modern });
        _ = comment.AddReply(comment.Author, "answer");

        using ZipArchive package = OpenPackage(Save(presentation)[0]);

        XElement properties = Elements(package).Single();
        Assert.AreEqual(s_presentation + "sld", properties.Name);
        Assert.IsTrue(properties.Descendants(s_presentation + "transition").Any());
        Assert.IsNull(properties.Element(s_presentation + "cSld"));
        string[] texts = [.. package.Entries.Where(static entry => entry.FullName.EndsWith(".xml", StringComparison.Ordinal)).Select(entry => Encoding.UTF8.GetString(Read(package, entry.FullName)))];
        Assert.IsTrue(texts.Any(static text => text.Contains("question", StringComparison.Ordinal) && text.Contains("answer", StringComparison.Ordinal)));
        Assert.IsTrue(texts.Any(static text => text.Contains("\"Ada\"", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void Hash_IsThatOfTheSlide_AndTheSameInEachSave()
    {
        using Presentation presentation = CreateGlowing(out AutoShape shape);

        byte[] first = FindTag(Save(presentation)[0])!;
        byte[] second = FindTag(Save(presentation)[0])!;
        CollectionAssert.AreEqual(first, second);

        byte[] with = Container(Save(presentation)[0]);
        byte[] without = Container(Save(presentation, isOn: false)[0]);
        CollectionAssert.AreEqual(first[..HashLength], DowngradedOoxmlTagWriter.ComputeHash(with));
        CollectionAssert.AreEqual(first[..HashLength], DowngradedOoxmlTagWriter.ComputeHash(without), "The tag is not in the hash, and the slide around it is what it is without the option.");

        shape.Name = "Other";
        CollectionAssert.AreNotEqual(first[..HashLength], FindTag(Save(presentation)[0])![..HashLength]);
    }

    [TestMethod]
    public void Hash_ChangesWithEveryByteOfTheSlide_AndNotWithTheTag()
    {
        using Presentation presentation = CreateGlowing(out _);
        byte[] slide = Container(Save(presentation)[0]);
        byte[] hash = DowngradedOoxmlTagWriter.ComputeHash(slide)!;
        int tag = slide.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName));

        // The last byte of the slide atom, and a byte of the package behind the name, the header of the data and the hash.
        byte[] edited = [.. slide];
        edited[8 + 8 + 23] ^= 1;
        byte[] other = [.. slide];
        other[tag + (DowngradedOoxmlTagWriter.TagName.Length * 2) + 8 + HashLength + 40] ^= 1;

        CollectionAssert.AreNotEqual(hash, DowngradedOoxmlTagWriter.ComputeHash(edited));
        CollectionAssert.AreEqual(hash, DowngradedOoxmlTagWriter.ComputeHash(other));
        Assert.IsNull(DowngradedOoxmlTagWriter.ComputeHash(slide.AsSpan(0, slide.Length - 1)));
        Assert.IsNull(DowngradedOoxmlTagWriter.ComputeHash([1, 2, 3]));
    }

    [TestMethod]
    public void FileThatIsReadAndSavedAgain_HasOneTagOfItsNewContent()
    {
        using Presentation presentation = CreateGlowing(out _);
        presentation.Slides[0].CustomData.Tags.Add("KEY", "value");
        using var read = Presentation.Load(SaveFile(presentation));
        read.Slides[0].Shapes.Shapes[0].Name = "Other";
        ((AutoShape)read.Slides[0].Shapes.Shapes[0]).Format.Effects = s_glow;

        WrittenRecord slide = Save(read)[0];

        byte[] tag = slide.All.Single(IsPrivate)[RecordType.BinaryTagDataBlob].Body;
        CollectionAssert.AreEqual(tag[..HashLength], DowngradedOoxmlTagWriter.ComputeHash(Container(slide)));
        Assert.HasCount(1, slide.Children.Where(static child => child.Type == RecordType.ProgTags));
        Assert.HasCount(1, slide.All.Where(static record => record.Type == RecordType.ProgStringTag));
        Assert.AreEqual("value", read.Slides[0].CustomData.Tags["KEY"]);
    }

    [TestMethod]
    public void PresentationWithAPassword_HasItsTagInTheEncryptedSlide()
    {
        using Presentation presentation = CreateGlowing(out _);
        using (var password = SecretValue.FromChars("test-only"))
        {
            presentation.Security.SetPassword(password, new EncryptionSettings { Rc4KeyBits = 128 });
        }

        byte[] file = SaveFile(presentation);

        Assert.IsTrue(file.AsSpan().IndexOf(Encoding.Unicode.GetBytes(DowngradedOoxmlTagWriter.TagName)) < 0);
        using var open = SecretValue.FromChars("test-only");
        using var read = Presentation.Load(file, new LoadOptions { Password = open });
        Assert.HasCount(1, read.Slides);
    }

    private static Slide AddSlide(Presentation presentation)
    {
        return presentation.Slides.Add(presentation.Masters[0].Layouts.Single(static layout => layout.LayoutType == SlideLayoutType.Blank));
    }

    private static AutoShape AddShape(Slide slide, string name)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, PictureDeck.Box(1_270_000, 1_270_000, 2_540_000, 1_270_000));
        shape.Name = name;
        return shape;
    }

    private static Presentation CreateGlowing(out AutoShape shape)
    {
        var presentation = Presentation.Create();
        shape = AddShape(AddSlide(presentation), "Glowing");
        shape.Format.Effects = s_glow;
        return presentation;
    }

    private static byte[] SaveFile(Presentation presentation, bool isOn = true)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Ppt, new SaveOptions { Ppt = new PptSaveOptions { PreserveDowngradedOoxml = isOn } });
        return output.ToArray();
    }

    private static WrittenRecord[] Save(Presentation presentation, bool isOn = true)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var file = CompoundFile.Open(new MemoryStream(SaveFile(presentation, isOn), writable: false), scope);
        using Stream stream = file.Root.GetStream("PowerPoint Document")!.OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return [.. WrittenRecord.Parse(copy.ToArray()).Where(static record => record.Type == RecordType.Slide)];
    }

    // The bytes of a slide with its header.
    private static byte[] Container(WrittenRecord slide)
    {
        byte[] header = new byte[8];
        BinaryPrimitives.WriteUInt16LittleEndian(header, 0xF);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2), (ushort)RecordType.Slide);
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(4), slide.Body.Length);
        return [.. header, .. slide.Body];
    }

    private static bool IsPrivate(WrittenRecord record)
    {
        return record.Type == RecordType.ProgBinaryTag && Encoding.Unicode.GetString(record[RecordType.CString].Body) == DowngradedOoxmlTagWriter.TagName;
    }

    private static byte[]? FindTag(WrittenRecord slide)
    {
        return slide.Children.SingleOrDefault(static record => record.Type == RecordType.ProgTags)?.Children.SingleOrDefault(IsPrivate)?[RecordType.BinaryTagDataBlob].Body;
    }

    private static ZipArchive OpenPackage(WrittenRecord slide)
    {
        return new ZipArchive(new MemoryStream(FindTag(slide)![HashLength..]), ZipArchiveMode.Read);
    }

    private static XElement[] Elements(ZipArchive package)
    {
        return [.. package.Entries.Where(static entry => entry.FullName.StartsWith("ppt/elements/element", StringComparison.Ordinal))
            .OrderBy(static entry => entry.FullName, StringComparer.Ordinal)
            .Select(entry => XElement.Parse(Encoding.UTF8.GetString(Read(package, entry.FullName)).TrimStart('\uFEFF')))];
    }

    private static byte[] Read(ZipArchive package, string name)
    {
        using Stream input = package.GetEntry(name)!.Open();
        using var copy = new MemoryStream();
        input.CopyTo(copy);
        return copy.ToArray();
    }

    private static string NameOf(XElement element)
    {
        return element.Descendants(s_presentation + "cNvPr").First().Attribute("name")!.Value;
    }

    private static string IdOf(XElement element)
    {
        return element.Descendants(s_presentation + "cNvPr").First().Attribute("id")!.Value;
    }
}
