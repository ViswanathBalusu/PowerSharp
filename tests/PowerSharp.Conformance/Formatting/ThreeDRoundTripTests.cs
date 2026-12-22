// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.DrawingML.RoundTrip;
using PowerSharp.Tests.Formats.Pptx.Repairs;

namespace PowerSharp.Conformance.Formatting;

/// <summary>
/// The 3D round trip (T10.04.06, TR-FMT-001, FR-FMT-188): shapes, a group, text bodies and a theme effect style with 3D, loaded, changed elsewhere so that their parts are
/// written again, and saved. Every 3D element must come back with no semantic difference.
/// </summary>
[TestClass]
[Requirement("TR-FMT-001")]
[Requirement("FR-FMT-188")]
public sealed class ThreeDRoundTripTests
{
    private const string Camera = "<a:camera prst=\"perspectiveFront\" fov=\"2700000\" zoom=\"90000\"><a:rot lat=\"0\" lon=\"1200000\" rev=\"0\"/></a:camera>";

    private const string Scene = "<a:scene3d>" + Camera + "<a:lightRig rig=\"threePt\" dir=\"t\"><a:rot lat=\"0\" lon=\"0\" rev=\"1200000\"/></a:lightRig>"
        + "<a:backdrop><a:anchor x=\"1\" y=\"2\" z=\"3\"/><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/></a:backdrop></a:scene3d>";

    private const string PlainScene = "<a:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"balanced\" dir=\"bl\"/></a:scene3d>";

    private const string Format = "<a:sp3d z=\"12700\" extrusionH=\"76200\" contourW=\"12700\" prstMaterial=\"metal\"><a:bevelT w=\"38100\" h=\"38100\" prst=\"angle\"/><a:bevelB/>"
        + "<a:extrusionClr><a:schemeClr val=\"accent2\"/></a:extrusionClr><a:contourClr><a:srgbClr val=\"102030\"/></a:contourClr></a:sp3d>";

    private const string Bare = "<a:sp3d/>";

    private static readonly XNamespace s_drawing = RepairDeck.A;

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void LoadEditAndSave_KeepsEvery3DElement_WithNoSemanticDifference()
    {
        byte[] input = Build();
        byte[] output = EditAndSave(input);

        foreach (string part in new[] { RepairDeck.Slide1, RepairDeck.Theme1 })
        {
            List<string> before = ThreeDElements(input, part);
            List<string> after = ThreeDElements(output, part);
            Assert.AreNotEqual(Read(input, part), Read(output, part), part + " was not written again, so the test would prove nothing.");
            Assert.HasCount(before.Count, after, part);
            for (int i = 0; i < before.Count; i++)
            {
                IReadOnlyList<string> differences = EffectSemanticComparer.Compare(before[i], after[i]);
                Assert.IsEmpty(differences, part + ", element " + i + ": " + string.Join("; ", differences));
            }
        }

        Assert.HasCount(9, ThreeDElements(input, RepairDeck.Slide1));
        Assert.HasCount(2, ThreeDElements(input, RepairDeck.Theme1));
    }

    [TestMethod]
    [TestCategory(TestCategories.Integration)]
    public void LoadSaveLoadSave_GivesTheSameBytesTwice()
    {
        byte[] first = EditAndSave(Build());
        using var presentation = Presentation.Load(first, new LoadOptions { Format = DocumentFormat.Pptx });
        using var second = new MemoryStream();
        presentation.Save(second, DocumentFormat.Pptx);
        CollectionAssert.AreEqual(first, second.ToArray());
    }

    private static string Shape(int id, string format, string body)
    {
        return "<p:sp><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"s" + id + "\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"914400\" cy=\"914400\"/></a:xfrm>"
            + "<a:prstGeom prst=\"rect\"><a:avLst/></a:prstGeom>" + format + "</p:spPr>"
            + (body.Length == 0 ? string.Empty : "<p:txBody>" + body + "<a:p><a:r><a:t>x</a:t></a:r></a:p></p:txBody>") + "</p:sp>";
    }

    private static byte[] Build()
    {
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"10\" name=\"g\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr>" + Scene + "</p:grpSpPr>"
            + Shape(11, string.Empty, string.Empty) + "</p:grpSp>";
        string slide = "<p:sld xmlns:p=\"" + RepairDeck.P + "\" xmlns:a=\"" + RepairDeck.A + "\" xmlns:r=\"" + RepairDeck.R + "\"><p:cSld><p:spTree>"
            + "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + Shape(2, Scene + Format, string.Empty)
            + Shape(3, PlainScene + Bare, "<a:bodyPr>" + Scene + Format + "</a:bodyPr>")
            + Shape(4, string.Empty, "<a:bodyPr wrap=\"none\"><a:spAutoFit/>" + PlainScene + "<a:flatTx z=\"63500\"/></a:bodyPr>")
            + group + "</p:spTree></p:cSld></p:sld>";
        byte[] package = new RepairDeck().With(RepairDeck.Slide1, slide).Build().Build();
        string theme = Read(package, RepairDeck.Theme1);
        const string empty = "<a:effectStyle><a:effectLst/></a:effectStyle>";
        int at = theme.LastIndexOf(empty, StringComparison.Ordinal);
        theme = theme[..at] + "<a:effectStyle><a:effectLst/>" + Scene + Format + "</a:effectStyle>" + theme[(at + empty.Length)..];

        using var stream = new MemoryStream();
        stream.Write(package);
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            archive.GetEntry(RepairDeck.Theme1[1..])!.Delete();
            using Stream entry = archive.CreateEntry(RepairDeck.Theme1[1..]).Open();
            entry.Write(Encoding.UTF8.GetBytes(theme));
        }

        return stream.ToArray();
    }

    private static byte[] EditAndSave(byte[] package)
    {
        using var presentation = Presentation.Load(package, new LoadOptions { Format = DocumentFormat.Pptx });
        foreach (Shape shape in presentation.Slides[0].Shapes.Shapes)
        {
            shape.Name += " edited";
        }

        presentation.Masters[0].Theme.Name = "edited";
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static string Read(byte[] package, string part)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var reader = new StreamReader(archive.GetEntry(part[1..])!.Open(), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static List<string> ThreeDElements(byte[] package, string part)
    {
        return
        [
            .. XDocument.Parse(Read(package, part)).Descendants()
                .Where(static e => e.Name == s_drawing + "scene3d" || e.Name == s_drawing + "sp3d" || e.Name == s_drawing + "flatTx")
                .Select(static e => e.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)),
        ];
    }
}
