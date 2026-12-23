// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Equations;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Objects;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Builder;
using PowerSharp.Tests.Formats.Odf.Media;

namespace PowerSharp.Tests.Formats.Odf.Objects;

[TestClass]
public sealed class OdfObjectReaderTests
{
    private const string OdfType = "application/vnd.oasis.opendocument.";
    private const string Formula = "<math xmlns=\"http://www.w3.org/1998/Math/MathML\"><semantics><mrow><mfrac><mi>a</mi><mn>2</mn></mfrac></mrow><annotation encoding=\"StarMath 5.0\">a over 2</annotation></semantics></math>";

    private static readonly string[] s_packed = ["mimetype", "content.xml", "Pictures/p.png", "Object 2/content.xml", "META-INF/manifest.xml"];

    private static string Object(string element = "object", string href = "./Object 1")
    {
        return "<draw:" + element + " xlink:href=\"" + href + "\"><loext:p xmlns:loext=\"urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0\"/></draw:" + element + ">";
    }

    private static string Replacement(string href = "./ObjectReplacements/Object 1")
    {
        return "<draw:image xlink:href=\"" + href + "\"/>";
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-255")]
    public void Formula_IsMath()
    {
        using var run = OdfPackageRun.Open(("Object 1/", [], OdfType + "formula"), ("Object 1/content.xml", Encoding.UTF8.GetBytes(Formula), "text/xml"));
        var shape = (AutoShape)run.Shape(OdfPackageRun.Frame(Object()));
        var item = (MathItem)shape.TextBody!.Paragraphs.Single().Items.Single();
        Assert.Contains("\\frac", MathConverter.ToLatex(item.Content));
        Assert.AreEqual((OdfReadRun.Cm(1), OdfReadRun.Cm(2), OdfReadRun.Cm(4), OdfReadRun.Cm(3)), OdfReadRun.Box(shape));
        Assert.IsEmpty(run.Read.ShapeCodes);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-255")]
    [DataRow("formula", "odf", "<a/>", DisplayName = "formula without MathML")]
    [DataRow("spreadsheet", "ods", "<a/>")]
    [DataRow("text", "odt", "<a/>")]
    [DataRow("graphics", "odg", "<a/>")]
    [DataRow("presentation", "odp", "<a/>")]
    public void EmbeddedDocument_IsAnObjectWithItsOwnPackage(string kind, string extension, string content)
    {
        byte[] picture = TestPng.Create(4, 4);
        using var run = OdfPackageRun.Open(
            ("Object 1/", [], OdfType + kind),
            ("Object 1/content.xml", Encoding.UTF8.GetBytes(content), "text/xml"),
            ("Object 1/Pictures/p.png", picture, "image/png"),
            ("Object 1/Object 2/", [], OdfType + "chart"),
            ("Object 1/Object 2/content.xml", "<b/>"u8.ToArray(), "text/xml"),
            ("Object 10/", [], OdfType + "text"),
            ("Object 10/content.xml", "<c/>"u8.ToArray(), "text/xml"),
            ("ObjectReplacements/Object 1", TestPng.Create(8, 8), string.Empty));
        var frame = (OleObjectFrame)run.Shape(OdfPackageRun.Frame(Object() + Replacement()));
        OleEmbeddedData data = ((EmbeddedOle)frame.Source).Data;
        Assert.AreEqual("image/png", frame.Preview!.Blip.Image!.Value.ContentType);
        Assert.AreEqual(OdfType + kind, data.ContentType);
        Assert.AreEqual(extension, data.Extension);
        Assert.AreEqual(1, run.Read.Count("PS2319"));

        using var zip = new ZipArchive(new MemoryStream(run.Blob(data.Data)));
        CollectionAssert.AreEqual(
            s_packed, zip.Entries.Select(static entry => entry.FullName).ToArray());
        Assert.AreEqual(OdfType + kind, ReadText(zip, "mimetype"));
        Assert.AreEqual(content, ReadText(zip, "content.xml"));
        string manifest = ReadText(zip, "META-INF/manifest.xml");
        Assert.Contains("full-path=\"Object 2/\"", manifest);
        Assert.Contains("full-path=\"/\"", manifest);
        Assert.DoesNotContain("Object 1", manifest);
    }

    private static string ReadText(ZipArchive zip, string name)
    {
        using var reader = new StreamReader(zip.GetEntry(name)!.Open());
        return reader.ReadToEnd();
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-256")]
    [Requirement("FR-ODP-175")]
    [DataRow("draw:ole-draw-aspect=\"4\"", true)]
    [DataRow("draw:draw-aspect=\"icon\"", true)]
    [DataRow("draw:ole-draw-aspect=\"1\"", false)]
    public void OleObject_KeepsItsBytesProgIdAndAspect(string aspect, bool icon)
    {
        byte[] file = CreateCompoundFile("Word.Document.8");
        using var run = OdfPackageRun.Open(("Object 1", file, "application/vnd.sun.star.oleobject"));
        var frame = (OleObjectFrame)run.Shape(
            OdfPackageRun.Frame(Object("object-ole"), "draw:style-name=\"gr1\""),
            "<style:style style:name=\"gr1\" style:family=\"graphic\"><style:graphic-properties " + aspect + "/></style:style>");
        OleEmbeddedData data = ((EmbeddedOle)frame.Source).Data;
        Assert.AreEqual(BlobId.Compute(file), data.Data);
        Assert.AreEqual(OleDataKind.CompoundFile, data.Kind);
        Assert.AreEqual("Word.Document.8", frame.ProgId);
        Assert.AreEqual(icon, frame.DisplayAsIcon);
        Assert.IsTrue(frame.Preserved.Any(static p => p.LocalName == "graphic-properties" && p.Text!.Contains("aspect", StringComparison.Ordinal)));
    }

    // The CompObj stream of MS-OLEDS 2.3.7 with ANSI strings only.
    private static byte[] CreateCompoundFile(string progId)
    {
        using var stream = new MemoryStream();
        using (var writer = new BinaryWriter(stream, Encoding.ASCII, leaveOpen: true))
        {
            writer.Write(0xFFFE0001);
            writer.Write(0x00000A03);
            writer.Write(0xFFFFFFFF);
            writer.Write(new byte[16]);
            WriteAnsi(writer, "A document");
            writer.Write(0);
            WriteAnsi(writer, progId);
        }

        using var file = CompoundFile.Create();
        file.Root.AddStream("\u0001CompObj").SetContent(stream.ToArray());

        using var run = new OdfReadRun();
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), run.Scope);
        return output.ToArray();
    }

    private static void WriteAnsi(BinaryWriter writer, string text)
    {
        writer.Write(text.Length + 1);
        writer.Write(Encoding.ASCII.GetBytes(text + "\0"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-256")]
    public void DamagedOleObject_KeepsItsBytes()
    {
        byte[] file = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 1, 2, 3];
        using var run = OdfPackageRun.Open(("Object 1", file, string.Empty));
        var frame = (OleObjectFrame)run.Shape(OdfPackageRun.Frame(Object("object-ole")));
        Assert.AreEqual(BlobId.Compute(file), ((EmbeddedOle)frame.Source).Data.Data);
        Assert.IsNull(frame.ProgId);
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-257")]
    public void SvmReplacement_IsKeptButNotShown()
    {
        byte[] svm = [.. "VCLMTF"u8, 1, 0, 49, 0, 0, 0];
        using var run = OdfPackageRun.Open(("Object 1", new byte[4], string.Empty), ("ObjectReplacements/Object 1", svm, string.Empty));
        var frame = (OleObjectFrame)run.Shape(OdfPackageRun.Frame(Object("object-ole") + Replacement()));
        Assert.IsNull(frame.Preview);
        Assert.IsTrue(frame.Preserved.Any(static p => p.LocalName == "image"));
        Assert.AreEqual(1, run.Read.Count("PS2320"));
        Assert.AreEqual(0, run.Read.Count("PS2306"));
        CollectionAssert.AreEqual(svm, run.Blob(run.Images.Undecoded["ObjectReplacements/Object 1"]));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-255")]
    public void LinksAndMissingObjects()
    {
        using var run = OdfPackageRun.Open();
        _ = run.Shape(OdfPackageRun.Frame(Object(href: "../book.ods")) + OdfPackageRun.Frame(Object(href: "./Object 7")));
        ShapeCollection shapes = run.Read.Presentation.Slides[0].Shapes.Shapes;
        Assert.AreEqual("book.ods", ((LinkedOle)((OleObjectFrame)shapes[0]).Source).Target.OriginalString);
        Assert.IsTrue(shapes[1].Preserved.Any(static p => p.LocalName == "object"));
        Assert.AreEqual(1, run.Read.Count("PS2306"));
    }

    [TestMethod]
    [TestCategory(TestCategories.Unit)]
    [Requirement("FR-ODP-255")]
    public void FlatDocument_HasItsObjectsInline()
    {
        const string Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
        string page = OdfPackageRun.Frame("<draw:object>" + Formula + "</draw:object>")
            + OdfPackageRun.Frame("<draw:object><office:document office:mimetype=\"" + OdfType + "text\" office:version=\"1.3\"><office:body><office:text/></office:body></office:document></draw:object>");
        string flat = "<office:document " + OdfReadRun.Namespaces + " office:mimetype=\"" + OdfPackageRun.PresentationType + "\" office:version=\"1.3\"><office:body><office:presentation>"
            + "<draw:page draw:master-page-name=\"Default\">" + page + "</draw:page></office:presentation></office:body></office:document>";
        using var run = new OdfReadRun();
        FlatOdfDocument document = FlatOdfReader.Read(new MemoryStream(Encoding.UTF8.GetBytes(flat)), run.Presentation.Blobs, run.Scope);
        _ = OdfPackageRun.Attach(run, document);
        _ = run.ReadStyles(string.Empty, OdfReadRun.Master);
        using (Stream part = document.Content!.OpenRead())
        using (var copy = new MemoryStream())
        {
            part.CopyTo(copy);
            run.ReadContentPart(copy.ToArray());
        }

        ShapeCollection shapes = run.Presentation.Slides[0].Shapes.Shapes;
        Assert.IsInstanceOfType<MathItem>(((AutoShape)shapes[0]).TextBody!.Paragraphs[0].Items[0]);
        OleEmbeddedData data = ((EmbeddedOle)((OleObjectFrame)shapes[1]).Source).Data;
        Assert.AreEqual("odt", data.Extension);
        using Stream packed = run.Presentation.Blobs.Get(data.Data).OpenRead();
        using var zip = new ZipArchive(packed);
        Assert.Contains(Office, ReadText(zip, "content.xml"));
    }
}
