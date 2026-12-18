// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Writer;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Writer;

/// <summary>
/// Tests of <see cref="OdfXmlPartWriter"/> (T23.16.01, FR-ODP-370, FR-ODP-394): the root element and version of each part, the declaration of the
/// namespaces that the part uses in the fixed order of the namespace table, namespaces named only by an attribute, foreign namespaces, one call of the
/// callback, and the refusal of what XML cannot hold. Expected text is written out by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-370")]
public sealed class OdfXmlPartWriterTests
{
    private const string OfficeNs = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string Declaration = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\r\n";

    private static string Write(OdfRootKind kind, OdfVersion version, Action<XmlWriter> body, IReadOnlyCollection<OdfNamespace>? alsoDeclare = null, ResourceLimits? limits = null)
    {
        using var scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();
        OdfXmlPartWriter.Write(output, kind, version, body, scope, alsoDeclare);
        return Encoding.UTF8.GetString(output.ToArray());
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    [DataRow(0, "content.xml", "document-content")]
    [DataRow(1, "styles.xml", "document-styles")]
    [DataRow(2, "meta.xml", "document-meta")]
    [DataRow(3, "settings.xml", "document-settings")]
    public void EveryKindHasItsFileNameAndRootElement(int kindNumber, string fileName, string root)
    {
        var kind = (OdfRootKind)kindNumber;
        Assert.AreEqual(fileName, OdfXmlPartWriter.PartName(kind));
        Assert.AreEqual(root, OdfXmlPartWriter.RootName(kind));
        Assert.AreEqual(
            Declaration + "<office:" + root + " xmlns:office=\"" + OfficeNs + "\" office:version=\"1.3\" />",
            Write(kind, OdfVersion.Odf13, static _ => { }));
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void KindsAndVersionsThatAreNotMembersAreRefused()
    {
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfXmlPartWriter.PartName((OdfRootKind)9));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfXmlPartWriter.RootName((OdfRootKind)9));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfXmlPartWriter.VersionText((OdfVersion)9));
        Assert.AreEqual("1.2", OdfXmlPartWriter.VersionText(OdfVersion.Odf12));
        Assert.AreEqual("1.4", OdfXmlPartWriter.VersionText(OdfVersion.Odf14));
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void TheNamespacesAreDeclaredInTheOrderOfTheTableWhateverTheOrderOfUse()
    {
        string text = Write(
            OdfRootKind.Styles,
            OdfVersion.Odf14,
            static xml =>
            {
                xml.WriteStartElement("svg", "a", "urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0");
                xml.WriteAttributeString("fo", "b", "urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0", "1");
                xml.WriteAttributeString("style", "c", "urn:oasis:names:tc:opendocument:xmlns:style:1.0", "2");
                xml.WriteAttributeString("loext", "d", OdfNamespaces.LoextUri, "3");
                xml.WriteAttributeString("ps", "e", OdfNamespaces.PowerSharpUri, "4");
                xml.WriteEndElement();
            });

        Assert.AreEqual(
            Declaration
            + "<office:document-styles xmlns:office=\"" + OfficeNs + "\""
            + " xmlns:style=\"urn:oasis:names:tc:opendocument:xmlns:style:1.0\""
            + " xmlns:fo=\"urn:oasis:names:tc:opendocument:xmlns:xsl-fo-compatible:1.0\""
            + " xmlns:svg=\"urn:oasis:names:tc:opendocument:xmlns:svg-compatible:1.0\""
            + " xmlns:loext=\"" + OdfNamespaces.LoextUri + "\""
            + " xmlns:ps=\"" + OdfNamespaces.PowerSharpUri + "\""
            + " office:version=\"1.4\">"
            + "<svg:a fo:b=\"1\" style:c=\"2\" loext:d=\"3\" ps:e=\"4\" /></office:document-styles>",
            text);
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void ANamespaceBoundToAnotherPrefixIsNotDeclaredAtTheRootAndStaysWhereItIsDeclared()
    {
        string text = Write(
            OdfRootKind.Content,
            OdfVersion.Odf13,
            static xml =>
            {
                xml.WriteStartElement("t", "p", "urn:oasis:names:tc:opendocument:xmlns:text:1.0");
                xml.WriteEndElement();
            });

        Assert.AreEqual(
            Declaration
            + "<office:document-content xmlns:office=\"" + OfficeNs + "\" office:version=\"1.3\">"
            + "<t:p xmlns:t=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" /></office:document-content>",
            text);
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void TheCallbackIsCalledOnceAndItsWritingStartsInsideTheRoot()
    {
        int calls = 0;
        string text = Write(
            OdfRootKind.Meta,
            OdfVersion.Odf12,
            xml =>
            {
                calls++;
                Assert.AreEqual(WriteState.Element, xml.WriteState);
                Assert.AreEqual("office", xml.LookupPrefix(OfficeNs));
                xml.WriteStartElement("office", "meta", OfficeNs);
                xml.WriteString("x");
                xml.WriteEndElement();
            });

        Assert.AreEqual(1, calls);
        StringAssert.Contains(text, "office:version=\"1.2\"><office:meta>x</office:meta></office:document-meta>");
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void ACharacterThatXmlForbidsIsRefusedAndNothingReachesTheOutput()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<ArgumentException>(
            () => OdfXmlPartWriter.Write(output, OdfRootKind.Content, OdfVersion.Odf13, static xml => xml.WriteString("a\u0001b"), scope));

        Assert.AreEqual(0, output.Length);
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void ALargePartIsCopiedWholeAndIdenticallyEveryTime()
    {
        static void Body(XmlWriter xml)
        {
            for (int i = 0; i < 2000; i++)
            {
                xml.WriteStartElement("text", "p", "urn:oasis:names:tc:opendocument:xmlns:text:1.0");
                xml.WriteAttributeString("text", "style-name", "urn:oasis:names:tc:opendocument:xmlns:text:1.0", "P" + i);
                xml.WriteString("line " + i);
                xml.WriteEndElement();
            }
        }

        string first = Write(OdfRootKind.Content, OdfVersion.Odf13, Body);

        Assert.AreEqual(first, Write(OdfRootKind.Content, OdfVersion.Odf13, Body));
        StringAssert.Contains(first, "<text:p text:style-name=\"P1999\">line 1999</text:p></office:document-content>");
        StringAssert.StartsWith(first, Declaration + "<office:document-content xmlns:office=\"" + OfficeNs + "\" xmlns:text=\"urn:oasis:names:tc:opendocument:xmlns:text:1.0\" office:version=\"1.3\"><text:p text:style-name=\"P0\">line 0</text:p>");
    }

    [TestMethod]
    [Requirement("FR-ODP-370")]
    public void ArgumentsAreChecked()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
        using var output = new MemoryStream();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfXmlPartWriter.Write(null!, OdfRootKind.Content, OdfVersion.Odf13, static _ => { }, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfXmlPartWriter.Write(output, OdfRootKind.Content, OdfVersion.Odf13, null!, scope));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => OdfXmlPartWriter.Write(output, OdfRootKind.Content, OdfVersion.Odf13, static _ => { }, null!));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfXmlPartWriter.Write(output, (OdfRootKind)9, OdfVersion.Odf13, static _ => { }, scope));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => OdfXmlPartWriter.Write(output, OdfRootKind.Content, (OdfVersion)9, static _ => { }, scope));
    }
}
