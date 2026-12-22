// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Tests.Formats.Pptx.Text;

[TestClass]
public sealed class Text3DMappingTests
{
    private const string Scene = "<a:scene3d><a:camera prst=\"isometricTopUp\"/><a:lightRig rig=\"flat\" dir=\"r\"/></a:scene3d>";

    [TestMethod]
    public void ExtrudedText_LoadsAndSurvivesAnEdit()
    {
        byte[] saved = Edit("<a:bodyPr>" + Scene + "<a:sp3d extrusionH=\"57150\" prstMaterial=\"plastic\"/></a:bodyPr>", body =>
        {
            Assert.AreEqual(PresetCamera.IsometricTopUp, body.Scene3D!.Camera.Preset);
            var extruded = (Text3DSpec.Extruded)body.Text3D!;
            Assert.AreEqual(new Length(57150), extruded.Shape.ExtrusionHeight);
            Assert.AreEqual(PresetMaterial.Plastic, extruded.Shape.Material);
            body.Wrap = TextWrapping.None;
        });

        string xml = Slide(saved);
        StringAssert.Contains(xml, "wrap=\"none\"");
        Assert.IsLessThan(xml.IndexOf("<a:sp3d", StringComparison.Ordinal), xml.IndexOf("<a:scene3d", StringComparison.Ordinal));
        StringAssert.Contains(xml, "extrusionH=\"57150\"");
    }

    [TestMethod]
    public void FlatText_KeepsItsPositionAndCanBeReplacedOrRemoved()
    {
        byte[] saved = Edit("<a:bodyPr><a:flatTx z=\"-12700\"/></a:bodyPr>", body =>
        {
            Assert.AreEqual(new Text3DSpec.Flat(new Length(-12700)), body.Text3D);
            Assert.IsNull(body.Scene3D);
            body.Upright = true;
        });
        StringAssert.Contains(Slide(saved), "<a:flatTx z=\"-12700\"");

        saved = Edit("<a:bodyPr><a:flatTx/></a:bodyPr>", body =>
        {
            Assert.AreEqual(new Text3DSpec.Flat(), body.Text3D);
            body.Text3D = null;
        });
        Assert.DoesNotContain("flatTx", Slide(saved));
    }

    private static byte[] Edit(string bodyPr, Action<TextBodyProperties> edit)
    {
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/><p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"t\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr/><p:txBody>" + bodyPr + "<a:p/></p:txBody></p:sp></p:spTree></p:cSld></p:sld>";
        using var presentation = Presentation.Load(new RepairDeck().With(RepairDeck.Slide1, slide).Build().Build(), new LoadOptions { Format = DocumentFormat.Pptx });
        edit(((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Properties);
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static string Slide(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(RepairDeck.Slide1[1..])!.Open());
        return reader.ReadToEnd();
    }
}
