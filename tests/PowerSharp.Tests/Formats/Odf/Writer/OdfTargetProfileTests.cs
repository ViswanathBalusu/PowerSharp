// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Flat;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfTargetProfile"/>, <see cref="OdfProfileXmlWriter"/> and <see cref="FlatOdfWriter"/> (T23.16.06, FR-ODP-023, FR-ODP-392,
/// FR-ODP-393): the flat output inlines binaries and subdocuments, templates use the template media type, the version and extension profiles leave out
/// what they do not allow and report it, and the package and the flat output of the same input hold the same content. The XML is parsed with the
/// framework; the expected media types, namespaces and bytes are literals of the specification or of the test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-392")]
public sealed class OdfTargetProfileTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string DrawNs = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string TextNs = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";
    private const string StyleNs = "urn:oasis:names:tc:opendocument:xmlns:style:1.0";
    private const string MetaNs = "urn:oasis:names:tc:opendocument:xmlns:meta:1.0";
    private const string XlinkNs = "http://www.w3.org/1999/xlink";
    private const string LoextNs = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";
    private const string PsNs = "urn:powersharp:odf:2026";
    private const string ForeignNs = "urn:example:foreign";
    private const string Presentation = "application/vnd.oasis.opendocument.presentation";
    private const string PresentationTemplate = "application/vnd.oasis.opendocument.presentation-template";
    private const string Graphics = "application/vnd.oasis.opendocument.graphics";

    private static readonly byte[] s_picture = [.. Enumerable.Range(0, 200).Select(static i => (byte)((i * 7) + 3))];
    private static readonly byte[] s_unused = [9, 8, 7, 6, 5];
    private static readonly XNamespace s_office = OfficeNs;
    private static readonly XNamespace s_draw = DrawNs;
    private static readonly XNamespace s_xlink = XlinkNs;
    private static readonly string[] s_strictMarkers = ["loext", "powersharp", "example:foreign", "glow", "xmlns:ps", "xmlns:x="];
    private static readonly string[] s_strictReport = ["PS2305 odf.extension.loext.note x1", "PS2305 odf.extension.ps x1", "PS2305 odf.foreign x2", "PS2342 effect.glow x1"];
    private static readonly string[] s_libreOfficeReport = ["PS2305 odf.extension.ps x1"];
    private static readonly string[] s_unreferencedReport = ["PS2305 odf.flat.unreferencedFile x1"];
    private static readonly string[] s_leadingChildren = ["meta", "settings"];
    private static readonly string[] s_fonts = ["Arial", "Calibri"];
    private static readonly string[] s_styleNames = ["Mgr1", "gr1"];
    private static readonly string[] s_bodyOrder = ["font-face-decls", "styles", "automatic-styles", "master-styles", "body"];

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Blobs = new BlobStore();
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public BlobStore Blobs { get; }

        public IBlobSource Blob(byte[] content)
        {
            return Blobs.Get(Blobs.Add(content));
        }

        public void Dispose()
        {
            Blobs.Dispose();
            Scope.Dispose();
        }
    }

    private static void WriteBody(XmlWriter xml)
    {
        xml.WriteStartElement("office", "body", OfficeNs);
        xml.WriteStartElement("office", "presentation", OfficeNs);
        xml.WriteStartElement("draw", "page", DrawNs);
        xml.WriteAttributeString("draw", "name", DrawNs, "page1");
        xml.WriteStartElement("draw", "frame", DrawNs);
        xml.WriteAttributeString("draw", "name", DrawNs, "frame1");
        xml.WriteAttributeString("loext", "glow-radius", LoextNs, "0.2cm");
        xml.WriteAttributeString("ps", "id", PsNs, "7");
        xml.WriteAttributeString("x", "foreign", ForeignNs, "1");
        xml.WriteStartElement("draw", "image", DrawNs);
        xml.WriteAttributeString("xlink", "href", XlinkNs, "Pictures/a.png");
        xml.WriteAttributeString("xlink", "type", XlinkNs, "simple");
        xml.WriteAttributeString("xlink", "show", XlinkNs, "embed");
        xml.WriteAttributeString("xlink", "actuate", XlinkNs, "onLoad");
        xml.WriteEndElement();
        xml.WriteStartElement("loext", "note", LoextNs);
        xml.WriteString("only for LibreOffice");
        xml.WriteEndElement();
        xml.WriteStartElement("x", "extra", ForeignNs);
        xml.WriteStartElement("text", "p", TextNs);
        xml.WriteString("inside a foreign element");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("text", "p", TextNs);
        xml.WriteString("Hello");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteEndElement();
    }

    private static void WriteEmpty(XmlWriter xml, string prefix, string name, string ns)
    {
        xml.WriteStartElement(prefix, name, ns);
        xml.WriteEndElement();
    }

    private static void WritePackage(Run run, OdfTargetProfile profile, Stream output, Action<OdfPackageWriter>? more = null)
    {
        var writer = new OdfPackageWriter(profile.Version, profile.IsTemplate, run.Scope);
        writer.SetPart(OdfRootKind.Content, profile.Filter(WriteBody));
        writer.SetPart(OdfRootKind.Styles, profile.Filter(static xml => WriteEmpty(xml, "office", "styles", OfficeNs)));
        writer.SetPart(OdfRootKind.Meta, profile.Filter(static xml => WriteEmpty(xml, "office", "meta", OfficeNs)));
        writer.SetPart(OdfRootKind.Settings, profile.Filter(static xml => WriteEmpty(xml, "office", "settings", OfficeNs)));
        writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_picture));
        more?.Invoke(writer);
        writer.Write(output);
    }

    private static FlatOdfWriter FlatWriter(Run run, OdfTargetProfile profile)
    {
        var writer = new FlatOdfWriter(profile, run.Scope);
        writer.SetPart(OdfRootKind.Content, WriteBody);
        writer.SetPart(OdfRootKind.Styles, static xml => WriteEmpty(xml, "office", "styles", OfficeNs));
        writer.SetPart(OdfRootKind.Meta, static xml => WriteEmpty(xml, "office", "meta", OfficeNs));
        writer.SetPart(OdfRootKind.Settings, static xml => WriteEmpty(xml, "office", "settings", OfficeNs));
        writer.AddFile("Pictures/a.png", "image/png", run.Blob(s_picture));
        return writer;
    }

    private static byte[] WriteFlat(Run run, OdfTargetProfile profile, Action<FlatOdfWriter>? more = null)
    {
        FlatOdfWriter writer = FlatWriter(run, profile);
        more?.Invoke(writer);
        using var output = new MemoryStream();
        writer.Write(output);
        return output.ToArray();
    }

    private static string Entry(byte[] package, string name)
    {
        return Encoding.UTF8.GetString(EntryBytes(package, name));
    }

    private static byte[] EntryBytes(byte[] package, string name)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new AssertFailedException("The package has no entry " + name + ".");
        using Stream stream = entry.Open();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static XElement Parse(byte[] xml)
    {
        return XDocument.Parse(Encoding.UTF8.GetString(xml)).Root!;
    }

    private static string[] Reported(OdfTargetProfile profile)
    {
        return [.. profile.GetOmissions().Select(static l => l.Code + " " + l.Feature + " x" + l.Occurrences)];
    }

    [TestMethod]
    public void Package_StrictOutputHasNoExtensionAndNoForeignConstructs()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None);
        using var output = new MemoryStream();

        WritePackage(run, profile, output);
        string content = Entry(output.ToArray(), "content.xml");

        foreach (string marker in s_strictMarkers)
        {
            Assert.IsFalse(content.Contains(marker, StringComparison.OrdinalIgnoreCase), marker + " in " + content);
        }

        XElement page = XElement.Parse(content).Descendants(s_draw + "page").Single();
        Assert.AreEqual("Hello", page.Descendants().Single(static e => e.Name.LocalName == "p" && e.Value == "Hello").Value);
        Assert.AreEqual(0, page.Descendants().Count(static e => e.Value == "inside a foreign element"));
    }

    [TestMethod]
    public void Strict_ReportsWhatItLeavesOut()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf14, OdfExtensions.None);

        _ = WriteFlat(run, profile);

        CollectionAssert.AreEqual(
            s_strictReport,
            Reported(profile));
        Assert.AreEqual(5, profile.OmittedCount);
        Assert.IsTrue(profile.GetOmissions().All(static l => l.Kind == ConversionLossKind.Dropped && l.Action == "omitted"));
    }

    [TestMethod]
    public void LibreOfficeExtensionsKeepLoextAndForeignConstructsAndLeaveOutPowerSharp()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice);

        string flat = Encoding.UTF8.GetString(WriteFlat(run, profile));

        Assert.IsTrue(flat.Contains("loext:glow-radius=\"0.2cm\"", StringComparison.Ordinal), flat);
        Assert.IsTrue(flat.Contains("only for LibreOffice", StringComparison.Ordinal));
        Assert.IsFalse(flat.Contains(PsNs, StringComparison.Ordinal));
        CollectionAssert.AreEqual(s_libreOfficeReport, Reported(profile));
    }

    [TestMethod]
    public void RoundTripMarkersKeepPowerSharpAndAllExtensionsKeepForeignConstructs()
    {
        using var run = new Run();
        var markers = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.PowerSharpRoundTrip);
        var all = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);

        string withMarkers = Encoding.UTF8.GetString(WriteFlat(run, markers));
        string everything = Encoding.UTF8.GetString(WriteFlat(run, all));

        Assert.IsTrue(withMarkers.Contains("ps:id=\"7\"", StringComparison.Ordinal), withMarkers);
        Assert.IsFalse(withMarkers.Contains("glow-radius", StringComparison.Ordinal));
        Assert.IsTrue(everything.Contains("ps:id=\"7\"", StringComparison.Ordinal));
        Assert.IsTrue(everything.Contains("glow-radius", StringComparison.Ordinal));
        Assert.IsTrue(everything.Contains("inside a foreign element", StringComparison.Ordinal));
        Assert.AreEqual(0, all.OmittedCount);
    }

    [TestMethod]
    public void Odf12LeavesOutWhatOdf13Introduced()
    {
        string WriteFiltered(OdfVersion version)
        {
            var profile = new OdfTargetProfile(version, OdfExtensions.None);
            var builder = new StringBuilder();
            using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
            using (XmlWriter filtered = profile.Wrap(xml))
            {
                filtered.WriteStartElement("office", "annotation", OfficeNs);
                filtered.WriteElementString("dc", "creator", "http://purl.org/dc/elements/1.1/", "A. Writer");
                filtered.WriteElementString("meta", "creator-initials", MetaNs, "AW");
                filtered.WriteEndElement();
            }

            return builder.ToString() + "|" + string.Join(';', Reported(profile));
        }

        string odf12 = WriteFiltered(OdfVersion.Odf12);
        string odf13 = WriteFiltered(OdfVersion.Odf13);

        Assert.IsFalse(odf12.Contains("creator-initials", StringComparison.Ordinal), odf12);
        Assert.IsTrue(odf12.Contains("A. Writer", StringComparison.Ordinal));
        Assert.IsTrue(odf12.EndsWith("|PS2305 comment.creatorInitials x1", StringComparison.Ordinal), odf12);
        Assert.IsTrue(odf13.Contains("<meta:creator-initials", StringComparison.Ordinal), odf13);
        Assert.IsTrue(odf13.EndsWith('|'), odf13);
    }

    [TestMethod]
    public void Filter_ADroppedElementTakesItsContentAndKeepsTheBalance()
    {
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None);
        var builder = new StringBuilder();
        using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        using (XmlWriter filtered = profile.Wrap(xml))
        {
            filtered.WriteStartElement("draw", "frame", DrawNs);
            filtered.WriteStartElement("loext", "outer", LoextNs);
            filtered.WriteAttributeString("loext", "a", LoextNs, "1");
            filtered.WriteStartElement("draw", "inner", DrawNs);
            filtered.WriteString("gone");
            filtered.WriteEndElement();
            filtered.WriteComment("gone too");
            filtered.WriteEndElement();
            filtered.WriteAttributeString("draw", "name", DrawNs, "kept");
            filtered.WriteString("after");
            filtered.WriteEndElement();
        }

        var frame = XElement.Parse(builder.ToString());

        Assert.AreEqual("after", frame.Value);
        Assert.AreEqual(0, frame.Elements().Count());
        Assert.AreEqual("kept", (string?)frame.Attribute(s_draw + "name"));
    }

    [TestMethod]
    public void Filter_ANamespaceDeclarationOfAnExtensionIsLeftOutWithIt()
    {
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None);
        var builder = new StringBuilder();
        using (var xml = XmlWriter.Create(builder, new XmlWriterSettings { OmitXmlDeclaration = true, ConformanceLevel = ConformanceLevel.Fragment }))
        using (XmlWriter filtered = profile.Wrap(xml))
        {
            filtered.WriteStartElement("draw", "frame", DrawNs);
            filtered.WriteAttributeString("xmlns", "loext", "http://www.w3.org/2000/xmlns/", LoextNs);
            filtered.WriteAttributeString("xmlns", "text", "http://www.w3.org/2000/xmlns/", TextNs);
            filtered.WriteAttributeString("xmlns", "x", "http://www.w3.org/2000/xmlns/", ForeignNs);
            filtered.WriteEndElement();
        }

        string text = builder.ToString();

        Assert.IsFalse(text.Contains("loext", StringComparison.Ordinal), text);
        Assert.IsFalse(text.Contains("foreign", StringComparison.Ordinal), text);
        Assert.IsTrue(text.Contains("xmlns:text=\"" + TextNs + "\"", StringComparison.Ordinal), text);
    }

    [TestMethod]
    [Requirement("FR-ODP-023")]
    public void Templates_UseTheTemplateMediaTypeInThePackageAndInTheFlatFile()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, template: true);
        using var package = new MemoryStream();

        WritePackage(run, profile, package);
        byte[] flat = WriteFlat(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, template: true, flat: true));
        byte[] plainFlat = WriteFlat(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true));

        Assert.AreEqual(PresentationTemplate, Entry(package.ToArray(), "mimetype"));
        Assert.AreEqual(PresentationTemplate, (string?)Parse(flat).Attribute(s_office + "mimetype"));
        Assert.AreEqual(Presentation, (string?)Parse(plainFlat).Attribute(s_office + "mimetype"));
        Assert.AreEqual(PresentationTemplate, profile.MediaType);
    }

    [TestMethod]
    public void From_FollowsTheSaveOptions()
    {
        var options = new OdpSaveOptions { Version = OdfVersion.Odf12, Extensions = OdfExtensions.LibreOffice, Flat = true };

        var profile = OdfTargetProfile.From(options);

        Assert.AreEqual(OdfVersion.Odf12, profile.Version);
        Assert.AreEqual("1.2", profile.VersionText);
        Assert.IsTrue(profile.IsFlat);
        Assert.IsFalse(profile.IsTemplate);
        Assert.IsTrue(profile.WritesLibreOfficeExtensions);
        Assert.IsFalse(profile.WritesRoundTripMarkers);
        Assert.IsFalse(profile.IsStrict);
    }

    [TestMethod]
    public void Flat_HasTheRootAttributesAndTheChildrenInTheOrderOfTheSchema()
    {
        using var run = new Run();
        XElement root = Parse(WriteFlat(run, new OdfTargetProfile(OdfVersion.Odf14, OdfExtensions.None, flat: true), static writer =>
        {
            writer.SetPart(OdfRootKind.Styles, static xml =>
            {
                xml.WriteStartElement("office", "font-face-decls", OfficeNs);
                WriteFontFace(xml, "Arial");
                xml.WriteEndElement();
                xml.WriteStartElement("office", "styles", OfficeNs);
                xml.WriteEndElement();
                xml.WriteStartElement("office", "automatic-styles", OfficeNs);
                WriteStyle(xml, "gr1");
                xml.WriteEndElement();
                xml.WriteStartElement("office", "master-styles", OfficeNs);
                xml.WriteEndElement();
            });
        }));

        Assert.AreEqual(s_office + "document", root.Name);
        Assert.AreEqual("1.4", (string?)root.Attribute(s_office + "version"));
        Assert.AreEqual(Presentation, (string?)root.Attribute(s_office + "mimetype"));
        string[] names = [.. root.Elements().Select(static e => e.Name.LocalName)];
        CollectionAssert.AreEqual(s_leadingChildren, names.Take(2).ToArray());
        CollectionAssert.AreEqual(s_bodyOrder, names.Skip(2).ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-023")]
    public void Flat_HoldsTheSameContentAsThePackage()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip);
        using var package = new MemoryStream();
        WritePackage(run, profile, package);
        byte[] flat = WriteFlat(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip, flat: true));

        XElement packageBody = XElement.Parse(Entry(package.ToArray(), "content.xml")).Element(s_office + "body")!;
        XElement flatBody = Parse(flat).Element(s_office + "body")!;
        foreach (XElement image in flatBody.Descendants(s_draw + "image"))
        {
            Assert.AreEqual(1, image.Elements().Count());
            Assert.AreEqual(s_office + "binary-data", image.Elements().Single().Name);
            image.RemoveNodes();
        }

        foreach (XElement image in packageBody.Descendants(s_draw + "image"))
        {
            Assert.AreEqual("Pictures/a.png", (string?)image.Attribute(s_xlink + "href"));
            image.Attributes().Where(static a => a.Name.Namespace == XlinkNs).Remove();
        }

        Assert.IsTrue(XNode.DeepEquals(Normalize(packageBody), Normalize(flatBody)), packageBody + Environment.NewLine + flatBody);
    }

    [TestMethod]
    [Requirement("FR-ODP-023")]
    public void Flat_InlinesABinaryAsBase64InLinesOf76Characters()
    {
        using var run = new Run();
        byte[] flat = WriteFlat(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true));

        XElement image = Parse(flat).Descendants(s_draw + "image").Single();
        string text = image.Element(s_office + "binary-data")!.Value;
        string[] lines = text.Split('\n');

        Assert.AreEqual(0, image.Attributes().Count(static a => a.Name.Namespace == XlinkNs));
        Assert.AreEqual(4, lines.Length);
        Assert.IsTrue(lines.Take(3).All(static l => l.Length == 76));
        Assert.AreEqual(Convert.ToBase64String(s_picture).Length - (3 * 76), lines[3].Length);
        CollectionAssert.AreEqual(s_picture, Convert.FromBase64String(string.Concat(lines)));
    }

    [TestMethod]
    public void Flat_ReadsBackWithTheFlatReaderToTheSameBytes()
    {
        using var run = new Run();
        byte[] flat = WriteFlat(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true));

        using var source = new MemoryStream(flat);
        FlatOdfDocument document = FlatOdfReader.Read(source, run.Blobs, run.Scope);

        Assert.AreEqual(Presentation, document.MediaType);
        Assert.AreEqual("1.3", document.Version);
        FlatOdfResource resource = document.Resources.Single();
        using Stream blob = run.Blobs.Get(resource.Id).OpenRead();
        using var copy = new MemoryStream();
        blob.CopyTo(copy);
        CollectionAssert.AreEqual(s_picture, copy.ToArray());
        using XmlReader reader = document.CreateXmlReader(document.Content!);
        XElement content = XDocument.Load(reader).Root!;
        Assert.AreEqual(resource.Path, (string?)content.Descendants(s_draw + "image").Single().Attribute(s_xlink + "href"));
    }

    [TestMethod]
    public void Flat_InlinesASubdocumentWhereAnObjectRefersToIt()
    {
        using var run = new Run();
        const string Sub =
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><office:document-content xmlns:office=\"" + OfficeNs + "\" xmlns:draw=\"" + DrawNs + "\" office:version=\"1.3\">"
            + "<office:body><office:drawing><draw:page draw:name=\"inner\"/></office:drawing></office:body></office:document-content>";
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true);
        FlatOdfWriter withObject = FlatWriter(run, profile);
        withObject.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("office", "presentation", OfficeNs);
            xml.WriteStartElement("draw", "frame", DrawNs);
            xml.WriteStartElement("draw", "object", DrawNs);
            xml.WriteAttributeString("xlink", "href", XlinkNs, "./Object 1");
            xml.WriteAttributeString("xlink", "type", XlinkNs, "simple");
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        withObject.AddDirectory("Object 1/", Graphics);
        withObject.AddFile("Object 1/content.xml", "text/xml", run.Blob(Encoding.UTF8.GetBytes(Sub)));
        using var output = new MemoryStream();

        withObject.Write(output);
        XElement root = Parse(output.ToArray());

        XElement inner = root.Descendants(s_draw + "object").Single().Element(s_office + "document")!;
        Assert.AreEqual(Graphics, (string?)inner.Attribute(s_office + "mimetype"));
        Assert.AreEqual("1.3", (string?)inner.Attribute(s_office + "version"));
        Assert.AreEqual("inner", (string?)inner.Descendants(s_draw + "page").Single().Attribute(s_draw + "name"));
        Assert.IsNull(root.Descendants(s_draw + "object").Single().Attribute(s_xlink + "href"));

        using var source = new MemoryStream(output.ToArray());
        FlatOdfDocument document = FlatOdfReader.Read(source, run.Blobs, run.Scope);
        FlatOdfSubdocument? sub = document.FindSubdocument("./Object 1");
        Assert.IsNotNull(sub);
        Assert.AreEqual(Graphics, sub.MediaType);
    }

    [TestMethod]
    public void Flat_AFileThatNoElementRefersToIsReportedAndThumbnailsAndSignaturesAreNot()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.LibreOffice | OdfExtensions.PowerSharpRoundTrip, flat: true);

        byte[] flat = WriteFlat(run, profile, writer =>
        {
            writer.AddFile("Pictures/unused.png", "image/png", run.Blob(s_unused));
            writer.AddFile("Thumbnails/thumbnail.png", "image/png", run.Blob(s_unused));
            writer.AddFile("META-INF/documentsignatures.xml", "text/xml", run.Blob(s_unused));
        });

        CollectionAssert.AreEqual(s_unreferencedReport, Reported(profile));
        Assert.AreEqual(1, Parse(flat).Descendants(s_office + "binary-data").Count());
    }

    [TestMethod]
    public void Flat_MergesFontFacesAndAutomaticStylesOfBothFiles()
    {
        using var run = new Run();
        FlatOdfWriter writer = FlatWriter(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true));
        writer.SetPart(OdfRootKind.Styles, static xml =>
        {
            xml.WriteStartElement("office", "font-face-decls", OfficeNs);
            WriteFontFace(xml, "Arial");
            xml.WriteEndElement();
            xml.WriteStartElement("office", "automatic-styles", OfficeNs);
            WriteStyle(xml, "Mgr1");
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "font-face-decls", OfficeNs);
            WriteFontFace(xml, "Arial");
            WriteFontFace(xml, "Calibri");
            xml.WriteEndElement();
            xml.WriteStartElement("office", "automatic-styles", OfficeNs);
            WriteStyle(xml, "gr1");
            xml.WriteEndElement();
            WriteBody(xml);
        });
        using var output = new MemoryStream();

        writer.Write(output);
        XElement root = Parse(output.ToArray());

        CollectionAssert.AreEqual(
            s_fonts,
            root.Element(s_office + "font-face-decls")!.Elements().Select(static e => (string)e.Attribute(XName.Get("name", StyleNs))!).ToArray());
        CollectionAssert.AreEqual(
            s_styleNames,
            root.Element(s_office + "automatic-styles")!.Elements().Select(static e => (string)e.Attribute(XName.Get("name", StyleNs))!).ToArray());
    }

    [TestMethod]
    public void Flat_ANameThatBothFilesUseForTheSameKindOfStyleIsRefused()
    {
        using var run = new Run();
        FlatOdfWriter writer = FlatWriter(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true));
        writer.SetPart(OdfRootKind.Styles, static xml =>
        {
            xml.WriteStartElement("office", "automatic-styles", OfficeNs);
            WriteStyle(xml, "gr1");
            xml.WriteEndElement();
        });
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "automatic-styles", OfficeNs);
            WriteStyle(xml, "gr1");
            xml.WriteEndElement();
            WriteBody(xml);
        });

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Write(new MemoryStream()));
    }

    [TestMethod]
    public void Flat_AStyleNameOfBothFilesOfASubdocumentKeepsWhatEachFileMeans()
    {
        using var run = new Run();
        const string Namespaces = " xmlns:office=\"" + OfficeNs + "\" xmlns:style=\"" + StyleNs + "\" xmlns:draw=\"" + DrawNs + "\" xmlns:text=\"" + TextNs + "\" office:version=\"1.3\">";
        const string Same = "<style:style style:name=\"P2\" style:family=\"paragraph\" style:display-name=\"same\"/>";
        const string Styles = "<office:document-styles" + Namespaces + "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\" style:display-name=\"of the master\"/>" + Same
            + "</office:automatic-styles><office:master-styles><style:master-page style:name=\"P1\"><text:p text:style-name=\"P1\"/><text:p text:style-name=\"P2\"/></style:master-page></office:master-styles></office:document-styles>";
        const string Content = "<office:document-content" + Namespaces + "<office:automatic-styles><style:style style:name=\"P1\" style:family=\"paragraph\" style:display-name=\"of the page\"/>" + Same
            + "<style:style style:name=\"P1s\" style:family=\"paragraph\"/></office:automatic-styles><office:body><text:p text:style-name=\"P1\"/><text:p text:style-name=\"P2\"/></office:body></office:document-content>";
        FlatOdfWriter writer = FlatWriter(run, new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true));
        writer.SetPart(OdfRootKind.Content, static xml =>
        {
            xml.WriteStartElement("office", "body", OfficeNs);
            xml.WriteStartElement("draw", "object", DrawNs);
            xml.WriteAttributeString("xlink", "href", XlinkNs, "./Object 1");
            xml.WriteEndElement();
            xml.WriteEndElement();
        });
        writer.AddDirectory("Object 1/", "application/vnd.oasis.opendocument.text");
        writer.AddFile("Object 1/styles.xml", "text/xml", run.Blob(Encoding.UTF8.GetBytes(Styles)));
        writer.AddFile("Object 1/content.xml", "text/xml", run.Blob(Encoding.UTF8.GetBytes(Content)));
        using var output = new MemoryStream();

        writer.Write(output);

        XElement inner = Parse(output.ToArray()).Descendants(s_draw + "object").Single().Element(s_office + "document")!;
        var name = XName.Get("name", StyleNs);
        var text = XName.Get("style-name", TextNs);
        Assert.AreEqual(
            "P1ss of the master, P2 same, P1 of the page, P1s ",
            string.Join(", ", inner.Element(s_office + "automatic-styles")!.Elements().Select(style => (string?)style.Attribute(name) + " " + (string?)style.Attribute(XName.Get("display-name", StyleNs)))));
        XElement master = inner.Element(s_office + "master-styles")!.Elements().Single();
        Assert.AreEqual("P1", (string?)master.Attribute(name), "Only the automatic style has another name.");
        Assert.AreEqual("P1ss, P2", string.Join(", ", master.Elements().Select(paragraph => (string?)paragraph.Attribute(text))));
        Assert.AreEqual("P1, P2", string.Join(", ", inner.Element(s_office + "body")!.Elements().Select(paragraph => (string?)paragraph.Attribute(text))));
    }

    [TestMethod]
    public void Flat_RepeatedWritesGiveEqualBytes()
    {
        using var run = new Run();
        var options = new OdpSaveOptions { Flat = true, Extensions = OdfExtensions.LibreOffice };

        byte[] first = WriteFlat(run, OdfTargetProfile.From(options));
        byte[] second = WriteFlat(run, OdfTargetProfile.From(options));

        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual((byte)'<', first[0]);
        Assert.AreNotEqual(0xEF, first[0]);
    }

    /// <summary>The strings of a damaged file can have characters that XML forbids. They are left out, and pairs of surrogates stay.</summary>
    [TestMethod]
    [Requirement("NFR-NFR-153")]
    [DataRow("a\u0001b\uFFFFc", "abc")]
    [DataRow("<a>", "a")]
    [DataRow("a\tb \U0001F600", "a\tb \U0001F600")]
    public void Filter_ForbiddenCharacters_AreDropped(string text, string expected)
    {
        // The arguments of an attribute are stored as UTF-8, which has no half of a pair.
        text = text.Replace('<', '\uD800').Replace('>', '\uDC00');
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None);
        Action<XmlWriter> write = xml =>
        {
            xml.WriteStartElement("style", "style", StyleNs);
            xml.WriteAttributeString("style", "name", StyleNs, text);
            xml.WriteString(text);
            xml.WriteEndElement();
        };

        foreach (Action<XmlWriter> filtered in (Action<XmlWriter>[])[profile.Filter(write), OdfProfileXmlWriter.DropForbiddenCharacters(write)])
        {
            var output = new StringBuilder();
            using (var xml = XmlWriter.Create(output))
            {
                filtered(xml);
            }

            var element = XElement.Parse(output.ToString());
            Assert.AreEqual((expected, expected), (element.Attribute(XName.Get("name", StyleNs))!.Value, element.Value));
        }
    }

    [TestMethod]
    public void Flat_NeedsAllFourPartsAndSafePaths()
    {
        using var run = new Run();
        var profile = new OdfTargetProfile(OdfVersion.Odf13, OdfExtensions.None, flat: true);
        var incomplete = new FlatOdfWriter(profile, run.Scope);
        incomplete.SetPart(OdfRootKind.Content, WriteBody);
        FlatOdfWriter complete = FlatWriter(run, profile);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => incomplete.Write(new MemoryStream()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => complete.AddFile("Pictures/a.png", "image/png", run.Blob(s_unused)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => complete.AddFile("../x.png", "image/png", run.Blob(s_unused)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => complete.AddFile("content.xml", "text/xml", run.Blob(s_unused)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => complete.AddDirectory("Object 1", Graphics));
    }

    private static void WriteFontFace(XmlWriter xml, string name)
    {
        xml.WriteStartElement("style", "font-face", StyleNs);
        xml.WriteAttributeString("style", "name", StyleNs, name);
        xml.WriteEndElement();
    }

    private static void WriteStyle(XmlWriter xml, string name)
    {
        xml.WriteStartElement("style", "style", StyleNs);
        xml.WriteAttributeString("style", "name", StyleNs, name);
        xml.WriteAttributeString("style", "family", StyleNs, "graphic");
        xml.WriteEndElement();
    }

    // The same element without the namespace declarations and with the attributes in name order, so that two writers that declare differently compare equal.
    private static XElement Normalize(XElement element)
    {
        return new XElement(
            element.Name,
            element.Attributes().Where(static a => !a.IsNamespaceDeclaration).OrderBy(static a => a.Name.ToString(), StringComparer.Ordinal),
            element.Nodes().Select(static n => n is XElement child ? Normalize(child) : n));
    }
}
