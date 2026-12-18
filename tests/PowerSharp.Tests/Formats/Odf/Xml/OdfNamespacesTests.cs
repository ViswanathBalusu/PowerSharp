// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;

namespace PowerSharp.Tests.Formats.Odf.Xml;

/// <summary>
/// Tests of <see cref="OdfNamespaces"/>, <see cref="OdfVersions"/> and <see cref="OdfXmlReaderFactory"/> (T23.02.01, FR-ODP-030, FR-ODP-031,
/// FR-ODP-032): namespaces matched by URI whatever the prefix, the table of URIs, each ODF version and the cases around it, the hardened reader
/// settings, and the refusal of the OpenOffice.org 1.x namespaces. The URIs and codes are literals from the ODF standard and the registry; they are
/// not computed with the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-032")]
public sealed class OdfNamespacesTests
{
    private const string OfficeUri = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string DrawUri = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public XmlReader Open(string xml, out OdfDocumentVersion version)
        {
            return OdfXmlReaderFactory.OpenPart(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, "content.xml", out version);
        }

        public OdfDocumentVersion Version(string? versionAttribute)
        {
            string attribute = versionAttribute is null ? string.Empty : " office:version=\"" + versionAttribute + "\"";
            using XmlReader reader = Open("<office:document-content xmlns:office=\"" + OfficeUri + "\"" + attribute + "/>", out OdfDocumentVersion version);
            return version;
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static void AssertSingleCode(Run run, string code)
    {
        Assert.HasCount(1, run.Codes);
        Assert.AreEqual(code, run.Codes[0]);
    }

    [TestMethod]
    public void Identify_EveryNamespaceOfTheTable_ReturnsItsMemberAndRoundTrips()
    {
        (string Uri, OdfNamespace Expected, string Prefix)[] cases =
        [
            ("urn:oasis:names:tc:opendocument:xmlns:office:1.0", OdfNamespace.Office, "office"),
            ("urn:oasis:names:tc:opendocument:xmlns:style:1.0", OdfNamespace.Style, "style"),
            ("urn:oasis:names:tc:opendocument:xmlns:text:1.0", OdfNamespace.Text, "text"),
            ("urn:oasis:names:tc:opendocument:xmlns:table:1.0", OdfNamespace.Table, "table"),
            ("urn:oasis:names:tc:opendocument:xmlns:drawing:1.0", OdfNamespace.Draw, "draw"),
            ("urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0", OdfNamespace.Fo, "fo"),
            ("http://www.w3.org/1999/xlink", OdfNamespace.Xlink, "xlink"),
            ("http://purl.org/dc/elements/1.1/", OdfNamespace.Dc, "dc"),
            ("urn:oasis:names:tc:opendocument:xmlns:meta:1.0", OdfNamespace.Meta, "meta"),
            ("urn:oasis:names:tc:opendocument:xmlns:datastyle:1.0", OdfNamespace.Number, "number"),
            ("urn:oasis:names:tc:opendocument:xmlns:presentation:1.0", OdfNamespace.Presentation, "presentation"),
            ("urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0", OdfNamespace.Svg, "svg"),
            ("urn:oasis:names:tc:opendocument:xmlns:chart:1.0", OdfNamespace.Chart, "chart"),
            ("urn:oasis:names:tc:opendocument:xmlns:dr3d:1.0", OdfNamespace.Dr3d, "dr3d"),
            ("http://www.w3.org/1998/Math/MathML", OdfNamespace.Math, "math"),
            ("urn:oasis:names:tc:opendocument:xmlns:form:1.0", OdfNamespace.Form, "form"),
            ("urn:oasis:names:tc:opendocument:xmlns:script:1.0", OdfNamespace.Script, "script"),
            ("urn:oasis:names:tc:opendocument:xmlns:config:1.0", OdfNamespace.Config, "config"),
            ("urn:oasis:names:tc:opendocument:xmlns:animation:1.0", OdfNamespace.Anim, "anim"),
            ("urn:oasis:names:tc:opendocument:xmlns:smil-compatible:1.0", OdfNamespace.Smil, "smil"),
            ("urn:oasis:names:tc:opendocument:xmlns:manifest:1.0", OdfNamespace.Manifest, "manifest"),
            ("urn:oasis:names:tc:opendocument:xmlns:database:1.0", OdfNamespace.Db, "db"),
            ("urn:openoffice:names:experimental:ooo-ms-interop:xmlns:field:1.0", OdfNamespace.Field, "field"),
            ("urn:oasis:names:tc:opendocument:xmlns:of:1.2", OdfNamespace.OpenFormula, "of"),
            ("urn:oasis:names:tc:opendocument:xmlns:digitalsignature:1.0", OdfNamespace.DigitalSignature, "dsig"),
            ("http://www.w3.org/2000/09/xmldsig#", OdfNamespace.XmlSignature, "ds"),
            ("http://www.w3.org/2002/xforms", OdfNamespace.Xforms, "xforms"),
            ("http://www.w3.org/2001/xml-events", OdfNamespace.Dom, "dom"),
            ("http://www.w3.org/1999/xhtml", OdfNamespace.Xhtml, "xhtml"),
            ("http://www.w3.org/2003/g/data-view#", OdfNamespace.Grddl, "grddl"),
            ("http://www.w3.org/TR/css3-text/", OdfNamespace.Css3Text, "css3t"),
            ("http://www.w3.org/2001/XMLSchema", OdfNamespace.XmlSchema, "xsd"),
            ("http://www.w3.org/2001/XMLSchema-instance", OdfNamespace.XmlSchemaInstance, "xsi"),
            ("http://www.w3.org/XML/1998/namespace", OdfNamespace.Xml, "xml"),
            ("http://openoffice.org/2004/office", OdfNamespace.Ooo, "ooo"),
            ("http://openoffice.org/2004/writer", OdfNamespace.Ooow, "ooow"),
            ("http://openoffice.org/2004/calc", OdfNamespace.Oooc, "oooc"),
            ("http://openoffice.org/2009/office", OdfNamespace.Officeooo, "officeooo"),
            ("http://openoffice.org/2009/table", OdfNamespace.Tableooo, "tableooo"),
            ("http://openoffice.org/2010/draw", OdfNamespace.Drawooo, "drawooo"),
            ("urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0", OdfNamespace.Loext, "loext"),
            ("urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0", OdfNamespace.Calcext, "calcext"),
            ("urn:powersharp:odf:2026", OdfNamespace.PowerSharp, "ps"),
        ];

        foreach ((string uri, OdfNamespace expected, string prefix) in cases)
        {
            Assert.AreEqual(expected, OdfNamespaces.Identify(uri), uri);
            Assert.AreEqual(uri, OdfNamespaces.UriOf(expected), uri);
            Assert.AreEqual(prefix, OdfNamespaces.PrefixOf(expected), uri);
        }

        // Every member of the enumeration other than Unknown and the legacy marker has a row: nothing was forgotten in either direction.
        int members = Enum.GetValues<OdfNamespace>().Length - 2;
        Assert.HasCount(members, cases);
        Assert.AreEqual(cases.Length, cases.Select(static c => c.Uri).Distinct(StringComparer.Ordinal).Count());
        Assert.AreEqual(cases.Length, cases.Select(static c => c.Prefix).Distinct(StringComparer.Ordinal).Count());
    }

    [TestMethod]
    public void Identify_UnknownOrDifferentlyCasedOrEmpty_IsUnknown()
    {
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify(null));
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify(string.Empty));
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify("urn:example:foreign"));
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify("URN:OASIS:NAMES:TC:OPENDOCUMENT:XMLNS:OFFICE:1.0"));
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify(OfficeUri + "/"));

        // An older ODF edition never changed the URI of a namespace; a different version in the URI is not the namespace.
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify("urn:oasis:names:tc:opendocument:xmlns:office:2.0"));
        Assert.IsNull(OdfNamespaces.UriOf(OdfNamespace.Unknown));
        Assert.IsNull(OdfNamespaces.UriOf(OdfNamespace.LegacyOpenOffice));
        Assert.IsNull(OdfNamespaces.PrefixOf((OdfNamespace)9999));
    }

    [TestMethod]
    public void Identify_OpenOfficeOneNamespaces_AreLegacy()
    {
        string[] legacy =
        [
            "http://openoffice.org/2000/office",
            "http://openoffice.org/2000/style",
            "http://openoffice.org/2000/text",
            "http://openoffice.org/2000/table",
            "http://openoffice.org/2000/drawing",
            "http://openoffice.org/2000/presentation",
            "http://openoffice.org/2000/chart",
            "http://openoffice.org/2000/form",
            "http://openoffice.org/2000/script",
            "http://openoffice.org/2000/meta",
            "http://openoffice.org/2000/datastyle",
            "http://openoffice.org/2000/dialog",
            "http://openoffice.org/2000/manifest",
        ];

        foreach (string uri in legacy)
        {
            Assert.AreEqual(OdfNamespace.LegacyOpenOffice, OdfNamespaces.Identify(uri), uri);
            Assert.IsTrue(OdfNamespaces.IsLegacy(uri), uri);
        }

        // The 2004 and later OpenOffice.org namespaces are ODF extensions, not the 1.x format; a nearby host or year is not legacy.
        Assert.IsFalse(OdfNamespaces.IsLegacy("http://openoffice.org/2004/office"));
        Assert.IsFalse(OdfNamespaces.IsLegacy("http://openoffice.org/2001/office"));
        Assert.IsFalse(OdfNamespaces.IsLegacy("https://openoffice.org/2000/office"));
        Assert.IsFalse(OdfNamespaces.IsLegacy(OfficeUri));
        Assert.IsFalse(OdfNamespaces.IsLegacy(null));
    }

    [TestMethod]
    public void IsElement_WithAnyPrefixForTheNamespace_Matches()
    {
        const string Xml =
            "<o:document-content xmlns:o=\"" + OfficeUri + "\" xmlns:d=\"" + DrawUri + "\" xmlns:draw=\"urn:example:not-draw\" o:version=\"1.3\">"
            + "<d:page d:name=\"one\"/><draw:page draw:name=\"two\"/></o:document-content>";
        using var run = new Run();
        using XmlReader reader = run.Open(Xml, out _);

        Assert.IsTrue(OdfNamespaces.IsElement(reader, OdfNamespace.Office, "document-content"));
        Assert.IsFalse(OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "document-content"));
        Assert.AreEqual("1.3", OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "version"));

        Assert.IsTrue(reader.Read());
        Assert.AreEqual("d", reader.Prefix);
        Assert.IsTrue(OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "page"));
        Assert.IsFalse(OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "frame"));
        Assert.AreEqual("one", OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "name"));
        Assert.IsNull(OdfNamespaces.GetAttribute(reader, OdfNamespace.Office, "name"));

        // The prefix "draw" is bound to a foreign namespace here, so the element is not an ODF draw:page although it is spelled like one.
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("draw", reader.Prefix);
        Assert.IsFalse(OdfNamespaces.IsElement(reader, OdfNamespace.Draw, "page"));
        Assert.AreEqual(OdfNamespace.Unknown, OdfNamespaces.Identify(reader.NamespaceURI));
        Assert.IsNull(OdfNamespaces.GetAttribute(reader, OdfNamespace.Draw, "name"));
        Assert.IsNull(OdfNamespaces.GetAttribute(reader, OdfNamespace.Unknown, "name"));
    }

    [TestMethod]
    [Requirement("FR-ODP-031")]
    [DataRow("1.0", 1, 0)]
    [DataRow("1.1", 1, 1)]
    [DataRow("1.2", 1, 2)]
    [DataRow("1.3", 1, 3)]
    [DataRow("1.4", 1, 4)]
    [DataRow(" 1.2 ", 1, 2)]
    [DataRow("1.2.1", 1, 2)]
    public void Version_OfEachKnownEdition_IsReadAsDeclaredWithoutDiagnostics(string value, int major, int minor)
    {
        using var run = new Run();

        OdfDocumentVersion version = run.Version(value);

        Assert.AreEqual(new OdfDocumentVersion(major, minor, OdfVersionOrigin.Declared), version);
        Assert.IsFalse(version.IsNewer);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-031")]
    public void Version_Missing_IsReadAsOnePointOneWithoutDiagnostics()
    {
        using var run = new Run();

        OdfDocumentVersion absent = run.Version(null);
        OdfDocumentVersion blank = run.Version("  ");

        Assert.AreEqual(new OdfDocumentVersion(1, 1, OdfVersionOrigin.AssumedMissing), absent);
        Assert.AreEqual(absent, blank);
        Assert.AreEqual("1.1", absent.ToString());
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-031")]
    [DataRow("1.5", 1, 5)]
    [DataRow("1.10", 1, 10)]
    [DataRow("2.0", 2, 0)]
    [DataRow("12.3", 12, 3)]
    public void Version_Newer_IsReadBestEffortAndReportedOnceWithPs2304(string value, int major, int minor)
    {
        using var run = new Run();

        OdfDocumentVersion first = run.Version(value);
        OdfDocumentVersion second = run.Version(value);

        Assert.AreEqual(new OdfDocumentVersion(major, minor, OdfVersionOrigin.Newer), first);
        Assert.AreEqual(first, second);
        Assert.IsTrue(first.IsNewer);
        Assert.IsTrue(first.IsAtLeast(1, 4));
        AssertSingleCode(run, "PS2304");
        Assert.AreEqual(DiagnosticSeverity.Warning, run.Sink.Diagnostics[0].Severity);
        Assert.AreEqual("content.xml", run.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-ODP-031")]
    [DataRow("abc")]
    [DataRow("1")]
    [DataRow("1.")]
    [DataRow(".2")]
    [DataRow("1.2x")]
    [DataRow("0.9")]
    [DataRow("-1.2")]
    [DataRow("1.2.")]
    [DataRow("1.9999999")]
    [DataRow("99999999999.0")]
    public void Version_NotAVersionNumber_IsReadAsOnePointOneWithPs2308(string value)
    {
        using var run = new Run();

        OdfDocumentVersion version = run.Version(value);

        Assert.AreEqual(new OdfDocumentVersion(1, 1, OdfVersionOrigin.AssumedInvalid), version);
        AssertSingleCode(run, "PS2308");
    }

    [TestMethod]
    [Requirement("FR-ODP-031")]
    public void IsAtLeast_ComparesMajorBeforeMinor()
    {
        var version = new OdfDocumentVersion(1, 2, OdfVersionOrigin.Declared);

        Assert.IsTrue(version.IsAtLeast(1, 2));
        Assert.IsTrue(version.IsAtLeast(1, 0));
        Assert.IsFalse(version.IsAtLeast(1, 3));
        Assert.IsFalse(version.IsAtLeast(2, 0));
        Assert.IsTrue(new OdfDocumentVersion(2, 0, OdfVersionOrigin.Newer).IsAtLeast(1, 9));
    }

    [TestMethod]
    [Requirement("FR-ODP-032")]
    [DataRow("http://openoffice.org/2000/office", "document-content")]
    [DataRow("http://openoffice.org/2000/office", "document")]
    [DataRow("http://openoffice.org/2000/style", "document-styles")]
    public void OpenPart_RootInAnOpenOfficeOneNamespace_RaisesUnsupportedFormat(string uri, string local)
    {
        using var run = new Run();
        string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><o:" + local + " xmlns:o=\"" + uri + "\" o:class=\"presentation\"/>";

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => run.Open(xml, out _));

        StringAssert.Contains(exception.Message, "OpenOffice.org 1.x");
        AssertSingleCode(run, "PSA3102");
        Assert.AreEqual("content.xml", run.Sink.Diagnostics[0].Location?.PartName);
        Assert.AreEqual(1, run.Sink.Diagnostics[0].Location?.Line);
    }

    [TestMethod]
    [Requirement("FR-ODP-032")]
    public void OpenPart_WithTheLegacyNamespaceOnlyDeclaredOrInAChild_IsNotRefused()
    {
        // Only the root decides; a declaration or a descendant in a legacy namespace is foreign content to be preserved.
        using var run = new Run();
        string xml = "<office:document-content xmlns:office=\"" + OfficeUri + "\" xmlns:old=\"http://openoffice.org/2000/text\" office:version=\"1.2\"><old:p/></office:document-content>";

        using XmlReader reader = run.Open(xml, out OdfDocumentVersion version);

        Assert.AreEqual(new OdfDocumentVersion(1, 2, OdfVersionOrigin.Declared), version);
        Assert.IsTrue(OdfNamespaces.IsElement(reader, OdfNamespace.Office, "document-content"));
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-032")]
    public void OpenPart_FromAZipEntry_RefusesALegacyRootAndReadsTheVersionOfAnOdfRoot()
    {
        using var run = new Run();
        byte[] legacy = new UTF8Encoding(false).GetBytes("<office:document-content xmlns:office=\"http://openoffice.org/2000/office\"/>");
        byte[] current = new UTF8Encoding(false).GetBytes("<office:document-content xmlns:office=\"" + OfficeUri + "\" office:version=\"1.4\"/>");
        ZipBuilder builder = new ZipBuilder().Add("legacy.xml", legacy).Add("content.xml", current);
        using var source = new MemoryStream(builder.Build(), writable: false);
        using var zip = ZipPackageReader.Open(source, run.Scope);
        Assert.IsTrue(zip.TryGetEntry("legacy.xml", out ZipPackageEntry? legacyEntry));
        Assert.IsTrue(zip.TryGetEntry("content.xml", out ZipPackageEntry? currentEntry));

        Assert.ThrowsExactly<UnsupportedFormatException>(() => OdfXmlReaderFactory.OpenPart(zip, legacyEntry, run.Scope, out _));
        using XmlReader reader = OdfXmlReaderFactory.OpenPart(zip, currentEntry, run.Scope, out OdfDocumentVersion version);

        Assert.AreEqual(new OdfDocumentVersion(1, 4, OdfVersionOrigin.Declared), version);
        Assert.AreEqual("document-content", reader.LocalName);
        AssertSingleCode(run, "PSA3102");
        Assert.AreEqual("legacy.xml", run.Sink.Diagnostics[0].Location?.PartName);
    }

    [TestMethod]
    [Requirement("FR-ODP-032")]
    public void ThrowIfLegacy_OnAnOdfElementOrOnATextNode_DoesNothing()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<a:b xmlns:a=\"" + OfficeUri + "\">text</a:b>", out _);

        OdfXmlReaderFactory.ThrowIfLegacy(reader, run.Scope);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);
        OdfXmlReaderFactory.ThrowIfLegacy(reader, run.Scope);

        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-030")]
    public void Create_ADocumentTypeDeclarationWithAnExternalEntity_IsNeverProcessed()
    {
        // The DTD is skipped (chapter 06 allows that for ODF); the entity is not declared, so using it is an XML error and nothing is fetched.
        const string WithEntity =
            "<!DOCTYPE r [<!ENTITY secret SYSTEM \"file:///C:/Windows/win.ini\">]><r xmlns=\"urn:example\">&secret;</r>";
        const string WithoutUse = "<!DOCTYPE r [<!ENTITY secret SYSTEM \"file:///C:/Windows/win.ini\">]><r xmlns=\"urn:example\">plain</r>";
        using var run = new Run();

        using (XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(Encoding.UTF8.GetBytes(WithEntity)), run.Scope, "content.xml"))
        {
            Assert.ThrowsExactly<XmlException>(() =>
            {
                while (reader.Read())
                {
                }
            });
        }

        using XmlReader plain = OdfXmlReaderFactory.Create(new MemoryStream(Encoding.UTF8.GetBytes(WithoutUse)), run.Scope, "content.xml");
        Assert.AreEqual(XmlNodeType.Element, plain.MoveToContent());
        Assert.AreEqual("plain", plain.ReadElementContentAsString());
    }

    [TestMethod]
    [Requirement("FR-ODP-030")]
    public void Create_ExceedingTheXmlDepthLimit_FailsWithPs0511()
    {
        using var run = new Run(ResourceLimits.Server with { MaxXmlDepth = 8 });
        string xml = string.Concat(Enumerable.Repeat("<a>", 20)) + string.Concat(Enumerable.Repeat("</a>", 20));
        using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(Encoding.UTF8.GetBytes(xml)), run.Scope, "content.xml");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() =>
        {
            while (reader.Read())
            {
            }
        });

        Assert.AreEqual("PS0511", exception.Code.Value);
        Assert.AreEqual("MaxXmlDepth", exception.LimitId.Name);
    }

    [TestMethod]
    [Requirement("FR-ODP-030")]
    public void Create_ADeclaredLatinOneEncoding_IsReadWithoutPs0690()
    {
        // ODF allows any XML encoding; the reader of chapter 06 decodes it and the ODF options do not report it as non-UTF.
        using var run = new Run();
        byte[] bytes = [.. Encoding.ASCII.GetBytes("<?xml version=\"1.0\" encoding=\"ISO-8859-1\"?><r>caf"), 0xE9, .. "</r>"u8.ToArray()];
        using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(bytes), run.Scope, "content.xml");

        Assert.AreEqual(XmlNodeType.Element, reader.MoveToContent());
        Assert.AreEqual("caf\u00E9", reader.ReadElementContentAsString());
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    [Requirement("FR-ODP-030")]
    public void OpenPart_MalformedXml_SurfacesTheXmlException()
    {
        using var run = new Run();

        Assert.ThrowsExactly<XmlException>(() => run.Open("<office:document-content xmlns:office=\"" + OfficeUri + "\"", out _));
        Assert.ThrowsExactly<XmlException>(() => run.Open(string.Empty, out _));
    }
}
