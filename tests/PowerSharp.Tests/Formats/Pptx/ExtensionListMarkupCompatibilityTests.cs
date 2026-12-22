// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// An extension list is an application-defined extension element (ECMA-376-1:2016 clause 10), inside which markup compatibility is suspended
/// (ECMA-376-3:2015 clauses 8 and 9): its content, <c>mc:AlternateContent</c> and foreign namespaces included, raises nothing and is written back as it was
/// after an edit of its part. No PowerPoint-written deck of the corpus has such a block, so the slide is made here.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-239")]
public sealed class ExtensionListMarkupCompatibilityTests
{
    private const string ExtensionList =
        "<a:extLst xmlns:mc=\"http://schemas.openxmlformats.org/markup-compatibility/2006\" xmlns:f=\"urn:test:foreign\"><a:ext uri=\"{00000000-0000-0000-0000-000000000001}\">"
        + "<mc:AlternateContent><mc:Choice Requires=\"f\"><f:first/></mc:Choice><mc:Fallback><f:second f:a=\"1\"/></mc:Fallback></mc:AlternateContent></a:ext></a:extLst>";

    [TestMethod]
    public void AlternateContentInAnExtension_AfterAnEditOfItsShape_IsUnchangedAndRaisesNoWarning()
    {
        byte[] package = AreaDecks.BuildSlide(
            "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"box\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1\" cy=\"1\"/></a:xfrm>" + ExtensionList + "</p:spPr></p:sp>");
        var sink = new RecordingDiagnosticsSink();
        using var output = new MemoryStream();
        using (Presentation presentation = PageRoundTrip.Load(package, new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } }))
        {
            Shape shape = presentation.Slides[0].Shapes.Shapes[0];
            shape.Name = "edited";
            presentation.Save(output, DocumentFormat.Pptx);
        }

        Assert.AreEqual(string.Empty, string.Join("; ", sink.Diagnostics.Where(static d => d.Severity >= DiagnosticSeverity.Warning).Select(static d => d.ToString())));
        output.Position = 0;
        using var zip = new ZipArchive(output);
        using Stream slide = zip.GetEntry("ppt/slides/slide1.xml")!.Open();
        var written = XDocument.Load(slide);
        XNamespace a = "http://schemas.openxmlformats.org/drawingml/2006/main";
        Assert.AreEqual("edited", written.Descendants().Single(static e => e.Name.LocalName == "cNvPr" && (string?)e.Attribute("id") == "2").Attribute("name")!.Value);
        XElement expected = XElement.Parse("<root xmlns:a=\"" + a.NamespaceName + "\">" + ExtensionList + "</root>").Elements().Single();
        Assert.IsTrue(XNode.DeepEquals(Bare(expected), Bare(written.Descendants(a + "extLst").Single())), written.ToString());
    }

    // The element without its namespace declarations, which the writer may put on the root of the part.
    private static XElement Bare(XElement element)
    {
        var copy = new XElement(element);
        copy.DescendantsAndSelf().Attributes().Where(static x => x.IsNamespaceDeclaration).Remove();
        return copy;
    }
}
