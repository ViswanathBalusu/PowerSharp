// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Conformance.Media;

/// <summary>
/// The recording markup of a slide survives a load and a save (T15.14.03, FR-MED-222): the narration mark and the recorded show events and laser traces of [MS-PPTX]. The deck is built here; no
/// file recorded in PowerPoint is in the corpus yet (corpus/media/recordings).
/// </summary>
[TestClass]
public sealed class RecordingRoundTripTests
{
    private const string Slide = "ppt/slides/slide1.xml";
    private const string Narration = "<p:ext uri=\"{42D2F446-02D8-4167-A562-619A0277C38B}\"><p15:isNarration xmlns:p15=\"http://schemas.microsoft.com/office/powerpoint/2012/main\" val=\"1\"/></p:ext>";

    private const string Events = "<p:extLst><p:ext uri=\"{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}\"><p14:laserTraceLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\"><p14:tracePtLst>"
        + "<p14:tracePt t=\"100\" x=\"10\" y=\"20\"/></p14:tracePtLst></p14:laserTraceLst></p:ext><p:ext uri=\"{E180D4A7-C9FB-4DFB-919C-405C955672EB}\">"
        + "<p14:showEvtLst xmlns:p14=\"http://schemas.microsoft.com/office/powerpoint/2010/main\"><p14:playEvt time=\"0\" objId=\"2\"/></p14:showEvtLst></p:ext></p:extLst>";

    [TestMethod]
    public void RecordingMarkup_IsPreserved()
    {
        byte[] first = Save(Recorded());
        byte[] second = Save(first);

        string xml = Read(second);
        StringAssert.Contains(xml, "isNarration");
        StringAssert.Contains(xml, "t=\"100\" x=\"10\" y=\"20\"");
        StringAssert.Contains(xml, "time=\"0\" objId=\"2\"");
        Assert.AreEqual(Read(first), xml);
    }

    private static byte[] Recorded()
    {
        using var presentation = Presentation.Create();
        _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(2), Length.FromInches(1));
        _ = presentation.Slides[0].Shapes.Shapes.AddAudio(new byte[] { 1 }, bounds, "audio/mp4");
        var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);

        string xml = Read(stream.ToArray());
        int mark = xml.IndexOf("</p:extLst></p:nvPr>", StringComparison.Ordinal);
        xml = xml.Insert(mark, Narration).Replace("</p:sld>", Events + "</p:sld>", StringComparison.Ordinal);

        var copy = new MemoryStream();
        copy.Write(stream.ToArray());
        using (var zip = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(Slide)!.Delete();
            using Stream entry = zip.CreateEntry(Slide).Open();
            entry.Write(Encoding.UTF8.GetBytes(xml));
        }

        return copy.ToArray();
    }

    private static byte[] Save(byte[] package)
    {
        using var source = new MemoryStream(package);
        using var presentation = Presentation.Load(source);
        var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        return stream.ToArray();
    }

    private static string Read(byte[] package)
    {
        using var zip = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(zip.GetEntry(Slide)!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
