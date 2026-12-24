// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formatting;

/// <summary>Switching hidden formatting on again (T10.13.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-005")]
public sealed class HiddenFormattingRestoreTests
{
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string Red = "<a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill>";

    private static string Ext(string name, string attributes, string content)
    {
        return "<a:ext uri=\"{" + name + "}\"><a14:" + name + " xmlns:a14=\"" + A14 + "\"" + attributes + ">" + content + "</a14:" + name + "></a:ext>";
    }

    private static PreservedPayload Payload(string name, string content, string attributes = "")
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Extension, PreservedAnchor.ExtensionList, DrawingMl, "ext", Ext(name, attributes, content), prefix: "a", namespaces: [new PreservedNamespace("a", DrawingMl)], extensionUri: "{" + name + "}");
    }

    private static ShapeFormat NewFormat(params PreservedPayload[] payloads)
    {
        var shape = new AutoShape();
        foreach (PreservedPayload payload in payloads)
        {
            shape.Format.Preserved.Add(payload);
        }

        return shape.Format;
    }

    [TestMethod]
    public void EveryKind_IsDeclaredAgain_AndItsExtensionIsGone()
    {
        PreservedPayload other = Payload("shadowObscured", string.Empty);
        ShapeFormat format = NewFormat(
            Payload("hiddenFill", Red),
            other,
            Payload("hiddenLine", "<a:solidFill><a:srgbClr val=\"00FF00\"/></a:solidFill><a:prstDash val=\"dash\"/>", " w=\"25400\" cap=\"rnd\""),
            Payload("hiddenEffects", "<a:effectLst><a:softEdge rad=\"63500\"/></a:effectLst>"),
            Payload("hiddenScene3d", "<a:camera prst=\"isometricTopUp\"/><a:lightRig rig=\"threePt\" dir=\"t\"/>"),
            Payload("hiddenSp3d", "<a:bevelT w=\"63500\" h=\"25400\"/>", " prstMaterial=\"metal\""));
        format.Fill = Fill.None;
        format.Line = new LineProperties(fill: Fill.None);

        Assert.IsTrue(format.Hidden!.Restore());

        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("FF0000")), format.Fill);
        Assert.AreEqual(Length.FromPoints(2), format.Line!.Width);
        Assert.AreEqual(LineCap.Round, format.Line.Cap);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("00FF00")), format.Line.Fill);
        Assert.AreEqual(Length.FromPoints(5), ((EffectList)format.Effects!).SoftEdge!.Radius);
        Assert.AreEqual(PresetCamera.IsometricTopUp, format.Scene3D!.Camera.Preset);
        Assert.AreEqual(PresetMaterial.Metal, format.Shape3D!.Material);
        Assert.AreEqual(Length.FromPoints(5), format.Shape3D.Top!.Width);
        Assert.IsNull(format.Hidden);
        Assert.AreSame(other, format.Preserved.Single());
    }

    [TestMethod]
    public void ALineInsideTheElement_IsReadToo()
    {
        ShapeFormat format = NewFormat(Payload("hiddenLine", "<a:ln w=\"12700\">" + Red + "</a:ln>"));

        Assert.IsTrue(format.Hidden!.Restore());

        Assert.AreEqual(Length.FromPoints(1), format.Line!.Width);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("FF0000")), format.Line.Fill);
    }

    [TestMethod]
    public void OfARepeatedKind_TheFirstCounts_AndAllAreRemoved()
    {
        ShapeFormat format = NewFormat(Payload("hiddenFill", Red), Payload("hiddenFill", "<a:noFill/>"));

        Assert.IsTrue(format.Hidden!.Restore());

        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("FF0000")), format.Fill);
        Assert.IsEmpty(format.Preserved);
    }

    [TestMethod]
    [DataRow("hiddenFill", "")]
    [DataRow("hiddenLine", "")]
    [DataRow("hiddenEffects", "")]
    [DataRow("hiddenScene3d", "")]
    [DataRow("hiddenSp3d", " ")]
    [DataRow("hiddenFill", "<a:blipFill><a:blip r:embed=\"rId7\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"/><a:stretch/></a:blipFill>")]
    [DataRow("hiddenFill", "<a:solidFill>")]
    public void WhatCannotBeRead_StaysHidden(string name, string content)
    {
        ShapeFormat format = NewFormat(Payload(name, content));
        format.Fill = Fill.None;

        Assert.IsFalse(format.Hidden!.Restore());

        Assert.AreEqual(Fill.None, format.Fill);
        Assert.HasCount(1, format.Hidden!.Payloads);
    }

    [TestMethod]
    public void ASecondCall_DoesNothing()
    {
        ShapeFormat format = NewFormat(Payload("hiddenFill", Red));
        HiddenFormatting hidden = format.Hidden!;
        Assert.IsTrue(hidden.Restore());
        format.Fill = Fill.None;

        Assert.IsFalse(hidden.Restore());

        Assert.AreEqual(Fill.None, format.Fill);
    }

    /// <summary>The saved file declares the fill, and has neither the extension nor an empty list of extensions.</summary>
    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void ARestoredFile_RoundTrips()
    {
        using Presentation loaded = Load(Red);
        ShapeFormat format = ((AutoShape)loaded.Slides[0].Shapes.Shapes[0]).Format;
        long version = loaded.Version;

        Assert.IsTrue(format.Hidden!.Restore());

        Assert.AreEqual(version + 1, loaded.Version);
        using var saved = new MemoryStream();
        loaded.Save(saved, DocumentFormat.Pptx);
        string xml = SlideXml(saved);
        Assert.DoesNotContain("hiddenFill", xml);
        Assert.Contains(Red, xml.Replace(" />", "/>", StringComparison.Ordinal));
        saved.Position = 0;
        using var again = Presentation.Load(saved);
        Assert.AreEqual(Fill.Solid(ColorSpec.FromHex("FF0000")), ((AutoShape)again.Slides[0].Shapes.Shapes[0]).Format.Fill);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void APictureOfTheFile_IsFound(bool isShown)
    {
        using Presentation loaded = Load("<a:blipFill><a:blip r:embed=\"{rel}\"/><a:stretch><a:fillRect/></a:stretch></a:blipFill>", isShown);
        ShapeFormat format = ((AutoShape)loaded.Slides[0].Shapes.Shapes[0]).Format;

        Assert.IsTrue(format.Hidden!.Restore());

        var fill = (PictureFill)format.Fill!;
        Assert.AreEqual(loaded.Images.Single().Reference, fill.Blip.Image);
        using var saved = new MemoryStream();
        loaded.Save(saved, DocumentFormat.Pptx);
        saved.Position = 0;
        using var again = Presentation.Load(saved);
        Assert.IsNotNull(((PictureFill)((AutoShape)again.Slides[0].Shapes.Shapes[0]).Format.Fill!).Blip.Image);
    }

    // A slide with a rectangle that hides a fill and one that shows a picture.
    private static Presentation Load(string hiddenFill, bool isShown = true)
    {
        using var saved = new MemoryStream();
        using (var presentation = Presentation.Create())
        {
            Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
            slide.Shapes.Shapes.Clear();
            var box = new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(100), Length.FromPoints(50));
            AutoShape shape = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, box);
            shape.Format.Fill = Fill.None;
            AutoShape picture = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, box);
            picture.Format.Fill = new PictureFill(new Blip(presentation.Images.Add(Png()).Reference), mode: new StretchMode(null));
            presentation.Save(saved, DocumentFormat.Pptx);
        }

        string xml = SlideXml(saved);
        int id = xml.IndexOf("r:embed=\"", StringComparison.Ordinal) + "r:embed=\"".Length;
        string fill = hiddenFill.Replace("{rel}", xml[id..xml.IndexOf('"', id)], StringComparison.Ordinal);
        int end = xml.IndexOf("</p:spPr>", StringComparison.Ordinal);
        xml = xml.Insert(end, "<a:extLst>" + Ext("hiddenFill", string.Empty, fill) + "</a:extLst>");
        if (!isShown)
        {
            // Only the hidden fill still refers to the picture.
            int shown = xml.LastIndexOf("<a:blipFill", StringComparison.Ordinal);
            int after = xml.IndexOf("</a:blipFill>", shown, StringComparison.Ordinal) + "</a:blipFill>".Length;
            xml = string.Concat(xml.AsSpan(0, shown), "<a:noFill/>", xml.AsSpan(after));
        }

        using (var zip = new ZipArchive(saved, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry("ppt/slides/slide1.xml")!.Delete();
            using var writer = new StreamWriter(zip.CreateEntry("ppt/slides/slide1.xml").Open(), new UTF8Encoding(false));
            writer.Write(xml);
        }

        return Presentation.Load(new MemoryStream(saved.ToArray()));
    }

    // The signature, an 8-bit RGBA IHDR and IEND; the sniffer does not check the CRCs.
    private static byte[] Png()
    {
        byte[] bytes = new byte[45];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }.CopyTo(bytes, 0);
        bytes[11] = 13;
        "IHDR"u8.CopyTo(bytes.AsSpan(12));
        bytes[19] = 2;
        bytes[23] = 2;
        bytes[24] = 8;
        bytes[25] = 6;
        "IEND"u8.CopyTo(bytes.AsSpan(37));
        return bytes;
    }

    private static string SlideXml(MemoryStream package)
    {
        package.Position = 0;
        using var zip = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        using var reader = new StreamReader(zip.GetEntry("ppt/slides/slide1.xml")!.Open());
        return reader.ReadToEnd();
    }
}
