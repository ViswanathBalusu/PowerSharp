// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Regression tests of what the text fuzz target found (T11.25.03, FR-TXT-345, TR-TXT-012): a damaged text body ends in the documented failure and is written back, never in an
/// <see cref="ArgumentException"/> of the framework. The documents are written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-345")]
[Requirement("TR-TXT-012")]
public sealed class TextBodyFuzzRegressionTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName)));
    }

    // Reads the body element that the harness is on, with the recorder of the part.
    private static TextBody Read(string body, out TextBodyReadResult details)
    {
        using TextReadHarness harness = new(body);
        TextBody result = TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out details, harness.Recorder);
        harness.Finish();
        return result;
    }

    // Writes the body as p:txBody inside a part root that declares a and p, with the emitter of the part, and returns the part.
    private static string Write(TextBody body, TextBodyReadResult details)
    {
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextPropertiesWriteHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
            _ = namespaces.Use("p", P);
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "txBody", namespaces);
            TextBodyWriter.Write(writer, scope, TextPropertiesWriteHarness.PartName, "p", body, NewHost(), emitter, details);
            writer.EndElement();
            writer.Complete();
        }

        return System.Text.Encoding.UTF8.GetString(stream.ToArray());
    }

    [TestMethod]
    [DataRow("<a:pPr><a:buClr><xmlns:x val=\"1\"/></a:buClr></a:pPr>", DisplayName = "an unknown color choice")]
    [DataRow("<a:pPr><a:buClr><a:srgbClr val=\"FF0000\"/><xmlns:x/></a:buClr></a:pPr>", DisplayName = "an extra color choice")]
    public void ElementWithTheXmlnsPrefix_InAColorGroup_IsACorruptDocumentWithPs0610(string properties)
    {
        // The framework reader lets <xmlns:x/> through, and the reader of the color choice copies unknown elements with ReadOuterXml, which the framework writer refuses with an
        // ArgumentException ("Cannot bind to the reserved namespace"). Damaged input is a corrupt document, as it is for the content that markup compatibility keeps as raw XML.
        string body = "<a:txBody><a:bodyPr/><a:lstStyle/><a:p>" + properties + "</a:p></a:txBody>";

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(body, out _));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(TextReadHarness.PartName, exception.Location?.PartName);
        Assert.IsNotNull(exception.Location?.Line);
        Assert.IsNotNull(exception.InnerException, "The refusal of the writer is kept as the cause.");
    }

    [TestMethod]
    public void ElementWithTheXmlnsPrefix_AmongThePreservedChildren_IsACorruptDocumentWithPs0610()
    {
        const string Body = "<a:txBody><a:bodyPr/><a:lstStyle/><xmlns:x/><a:p/></a:txBody>";

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => Read(Body, out _));

        Assert.AreEqual("PS0610", exception.Code.Value);
    }

    [TestMethod]
    public void PreservedElement_WithTheMcPrefixBoundToAnotherNamespace_IsWrittenWithItsOwnDeclaration()
    {
        // mc:Ignorable makes the writer declare the markup compatibility namespace on the root as mc. The preserved element binds the prefix mc to another namespace: it declares it
        // itself, and must not take the prefix from the root (MceWriter.WriteRootDeclarations refuses a prefix that is bound twice with an ArgumentException).
        const string Body = "<p:txBody xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:fz=\"urn:test:fz\" mc:Ignorable=\"fz\"><a:bodyPr/><fz:e/>"
            + "<mc:AlternateContent xmlns:mc=\"urn:test:other\"><fz:x/></mc:AlternateContent><a:p/></p:txBody>";
        TextBody body = Read(Body, out TextBodyReadResult details);

        string part = Write(body, details);

        XElement root = XDocument.Parse(part).Root!;
        Assert.AreEqual(Mc, root.GetNamespaceOfPrefix("mc")?.NamespaceName);
        XElement other = root.Descendants(XName.Get("AlternateContent", "urn:test:other")).Single();
        Assert.AreEqual(XName.Get("x", "urn:test:fz"), other.Elements().Single().Name);
        Assert.AreEqual("urn:test:other", other.GetNamespaceOfPrefix("mc")?.NamespaceName);
        Assert.HasCount(1, root.Descendants(XName.Get("e", "urn:test:fz")));
    }
}
