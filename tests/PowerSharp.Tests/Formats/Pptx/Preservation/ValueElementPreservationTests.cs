// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of the unknown content of elements that the model holds as values (<see cref="ValueElementContent"/>, T21.23.03, FR-PPTX-100, FR-PPTX-101, SR-TXT-163, SR-TXT-164): one case for each element. The
/// documents are written by hand, and what is written back is compared with them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-100")]
[Requirement("FR-PPTX-101")]
[Requirement("SR-TXT-163")]
[Requirement("SR-TXT-164")]
public sealed class ValueElementPreservationTests
{
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string X = "urn:test:x";
    private const string Attribute = " x:a=\"1\" plain=\"2\"";
    private const string Child = "<x:c v=\"3\"><x:d/></x:c>";
    private const string Ratios = "<a:sx n=\"1\" d=\"2\"/><a:sy n=\"3\" d=\"4\"/>";
    private const string Lists = "<a:ahLst/><a:cxnLst/>";
    private const string Tail = "<a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst/>";
    private const string View = "<p:cViewPr><p:scale>" + Ratios + "</p:scale><p:origin x=\"5\" y=\"6\"/></p:cViewPr>";

    [TestMethod]
    [DataRow("<a:noAutofit@/>", DisplayName = "noAutofit")]
    [DataRow("<a:normAutofit fontScale=\"90000\"@/>", DisplayName = "normAutofit")]
    [DataRow("<a:spAutoFit@/>", DisplayName = "spAutoFit")]
    [DataRow("<a:prstTxWarp prst=\"textArchUp\"@><a:avLst/></a:prstTxWarp>", DisplayName = "prstTxWarp")]
    [DataRow("<a:prstTxWarp prst=\"textArchUp\"><a:avLst/>#</a:prstTxWarp>", DisplayName = "prstTxWarp, behind the list")]
    [DataRow("<a:prstTxWarp prst=\"textArchUp\"><a:avLst@/></a:prstTxWarp>", DisplayName = "avLst")]
    [DataRow("<a:prstTxWarp prst=\"textArchUp\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"/>#<a:gd name=\"b\" fmla=\"val 2\"/></a:avLst></a:prstTxWarp>", DisplayName = "avLst, between guides")]
    [DataRow("<a:prstTxWarp prst=\"textArchUp\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"/><a:gd name=\"b\" fmla=\"val 2\"@/></a:avLst></a:prstTxWarp>", DisplayName = "gd")]
    [DataRow("<a:prstTxWarp prst=\"textArchUp\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"/><a:gd name=\"adj\" fmla=\"val 2\"@/></a:avLst></a:prstTxWarp>", DisplayName = "gd with a name that two guides have")]
    public void Save_UnknownContentOfAnElementOfTheBodyProperties_IsWrittenBackIntoIt(string template)
    {
        string body = Fill(template);
        using Presentation presentation = LoadSlide(body);
        TextBodyProperties properties = Properties(presentation);

        Assert.IsTrue(properties.HasPreserved);
        AssertSame("<a:bodyPr xmlns:a=\"" + A + "\" xmlns:x=\"" + X + "\">" + body + "</a:bodyPr>", SavedBody(presentation));
    }

    [TestMethod]
    [DataRow("<a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"@/></a:avLst></a:prstGeom>", DisplayName = "gd of a preset")]
    [DataRow("<a:prstGeom prst=\"roundRect\"@><a:avLst x:b=\"4\"><a:gd name=\"adj\" fmla=\"val 1\"/><a:gd name=\"adj\" fmla=\"val 2\"@/>#</a:avLst>#</a:prstGeom>", DisplayName = "every level of a preset")]
    [DataRow("<a:custGeom><a:avLst><a:gd name=\"a\" fmla=\"val 1\"@/></a:avLst><a:gdLst><a:gd name=\"g\" fmla=\"val 1\"/>#<a:gd name=\"h\" fmla=\"val 2\"@/></a:gdLst>" + Lists + Tail + "</a:custGeom>", DisplayName = "gd of the lists")]
    [DataRow("<a:custGeom><a:avLst/><a:gdLst/><a:ahLst><a:ahXY minX=\"1\"@><a:pos x=\"1\" y=\"2\"/>#</a:ahXY><a:ahPolar minR=\"1\"@>#<a:pos x=\"1\" y=\"2\"@/></a:ahPolar></a:ahLst><a:cxnLst/>" + Tail + "</a:custGeom>", DisplayName = "handles")]
    [DataRow("<a:custGeom><a:avLst/><a:gdLst/><a:ahLst/><a:cxnLst><a:cxn ang=\"0\"><a:pos x=\"1\" y=\"2\"/></a:cxn><a:cxn ang=\"5\"@><a:pos x=\"1\" y=\"2\"@/>#</a:cxn></a:cxnLst>" + Tail + "</a:custGeom>", DisplayName = "sites")]
    [DataRow(
        "<a:custGeom><a:avLst/><a:gdLst/>" + Lists + "<a:rect l=\"l\" t=\"t\" r=\"r\" b=\"b\"/><a:pathLst><a:path/><a:path@><a:moveTo@><a:pt x=\"1\" y=\"2\"/></a:moveTo>#<a:lnTo>#<a:pt x=\"1\" y=\"2\"@/></a:lnTo><a:arcTo wR=\"1\" hR=\"2\" stAng=\"3\" swAng=\"4\"@/>"
        + "<a:quadBezTo><a:pt x=\"1\" y=\"2\"/>#<a:pt x=\"3\" y=\"4\"@/></a:quadBezTo><a:cubicBezTo@><a:pt x=\"1\" y=\"2\"/><a:pt x=\"1\" y=\"2\"@/><a:pt x=\"5\" y=\"6\"/>#</a:cubicBezTo><a:close@/></a:path></a:pathLst></a:custGeom>",
        DisplayName = "commands")]
    public void Save_UnknownContentOfAnElementOfTheGeometry_IsWrittenBackIntoIt(string template)
    {
        string geometry = Fill(template);
        using Presentation presentation = LoadGeometry(geometry);
        ShapeCollection shapes = presentation.Slides[0].Shapes.Shapes;
        shapes.InsertClone(1, shapes[0]).Name = "Clone";

        XElement[] saved = SavedGeometries(presentation);

        string expected = "<x xmlns:a=\"" + A + "\" xmlns:x=\"" + X + "\">" + geometry + "</x>";
        AssertSame(expected, "<x>" + saved[0] + "</x>");
        AssertSame(expected, "<x>" + saved[1] + "</x>");
    }

    [TestMethod]
    public void Save_GeometryWithAnotherCommandAndAMalformedOne_KeepsTheContentOfTheElementsThatAreStillThere()
    {
        const string Path = "<a:path><a:moveTo x:a=\"0\"><a:pt x=\"1\"/></a:moveTo><a:moveTo x:a=\"1\"><a:pt x=\"1\" y=\"2\"/></a:moveTo><a:lnTo x:a=\"2\"><a:pt x=\"3\" y=\"4\"/></a:lnTo></a:path>";
        using Presentation presentation = LoadGeometry("<a:custGeom><a:avLst/><a:gdLst/>" + Lists + "<a:pathLst>" + Path + "</a:pathLst></a:custGeom>");
        var shape = (AutoShape)presentation.Slides[0].Shapes.Shapes[0];
        var read = (CustomGeometry)shape.DeclaredGeometry!;
        IReadOnlyList<PathCommand> commands = read.Paths[0].Commands;
        GeometryPath path = new(0, 0, PathFillMode.Normal, true, true, [commands[0], new LineToCommand(new GeometryPoint(GeometryValue.Of(7), GeometryValue.Of(8)))]);
        shape.DeclaredGeometry = new CustomGeometry(read.AdjustValues, read.Guides, read.Handles, read.ConnectionSites, read.TextRect, [path]);

        XElement saved = SavedGeometries(presentation)[0];

        Assert.AreEqual("1", saved.Descendants(XName.Get("moveTo", A)).Single().Attribute(XName.Get("a", X))?.Value);
        Assert.IsNull(saved.Descendants(XName.Get("lnTo", A)).Single().Attribute(XName.Get("a", X)));
    }

    [TestMethod]
    public void Save_AnotherAutofitOrAnotherGuide_LeavesTheContentOfTheOldElementOut()
    {
        using Presentation presentation = LoadSlide(Fill("<a:prstTxWarp prst=\"textArchUp\"><a:avLst><a:gd name=\"adj\" fmla=\"val 1\"@/></a:avLst></a:prstTxWarp><a:noAutofit@/>"));
        Properties(presentation).Autofit = new Autofit.Shape();
        Properties(presentation).Warp = null;

        AssertSame("<a:bodyPr xmlns:a=\"" + A + "\"><a:spAutoFit/></a:bodyPr>", SavedBody(presentation));
    }

    [TestMethod]
    [DataRow("<p:normalViewPr><p:restoredLeft sz=\"10000\"@/><p:restoredTop sz=\"20000\"/></p:normalViewPr>", DisplayName = "restoredLeft")]
    [DataRow("<p:normalViewPr><p:restoredLeft sz=\"10000\"/><p:restoredTop sz=\"20000\"@/></p:normalViewPr>", DisplayName = "restoredTop")]
    [DataRow("<p:slideViewPr x:a=\"1\"><p:cSldViewPr>" + View + "</p:cSldViewPr></p:slideViewPr>", DisplayName = "slideViewPr")]
    [DataRow("<p:slideViewPr><p:cSldViewPr x:b=\"2\"><p:cViewPr x:a=\"1\"><p:scale>" + Ratios + "</p:scale><p:origin x=\"5\" y=\"6\"/></p:cViewPr></p:cSldViewPr></p:slideViewPr>", DisplayName = "cViewPr")]
    [DataRow("<p:slideViewPr><p:cSldViewPr><p:cViewPr><p:scale x:a=\"1\"><a:sx n=\"1\" d=\"2\"/>#<a:sy n=\"3\" d=\"4\"/></p:scale><p:origin x=\"5\" y=\"6\"/></p:cViewPr></p:cSldViewPr></p:slideViewPr>", DisplayName = "scale")]
    [DataRow("<p:slideViewPr><p:cSldViewPr><p:cViewPr><p:scale><a:sx n=\"1\" d=\"2\"@/><a:sy n=\"3\" d=\"4\"/></p:scale><p:origin x=\"5\" y=\"6\"/></p:cViewPr></p:cSldViewPr></p:slideViewPr>", DisplayName = "sx")]
    [DataRow("<p:slideViewPr><p:cSldViewPr><p:cViewPr><p:scale>" + Ratios + "</p:scale><p:origin x=\"5\" y=\"6\"@/></p:cViewPr></p:cSldViewPr></p:slideViewPr>", DisplayName = "origin")]
    [DataRow("<p:slideViewPr><p:cSldViewPr>" + View + "<p:guideLst x:a=\"1\"><p:guide pos=\"100\"/>#<p:guide orient=\"horz\" pos=\"200\"@/></p:guideLst></p:cSldViewPr></p:slideViewPr>", DisplayName = "guideLst and guide")]
    [DataRow("<p:outlineViewPr x:a=\"1\">" + View + "<p:sldLst x:a=\"1\"><p:sld r:id=\"rId1\"/><p:sld r:id=\"rId2\" collapse=\"1\"@/></p:sldLst></p:outlineViewPr>", DisplayName = "outlineViewPr, sldLst and sld")]
    [DataRow("<p:notesTextViewPr x:a=\"1\">" + View + "</p:notesTextViewPr>", DisplayName = "notesTextViewPr")]
    [DataRow("<p:gridSpacing cx=\"7\" cy=\"8\"@/>", DisplayName = "gridSpacing")]
    public void Write_UnknownContentOfAnElementOfTheViewProperties_IsWrittenBackIntoIt(string template)
    {
        string xml = "<p:viewPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:x=\"" + X + "\">" + Fill(template) + "</p:viewPr>";
        using Presentation presentation = ReadView(xml);

        AssertSame(xml, WriteView(presentation));
    }

    [TestMethod]
    public void Write_AGuideThatWasRemoved_TakesItsContentWithIt()
    {
        string head = "<p:viewPr xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:x=\"" + X + "\"><p:slideViewPr><p:cSldViewPr>" + View + "<p:guideLst>";
        const string Tail = "</p:guideLst></p:cSldViewPr></p:slideViewPr></p:viewPr>";
        using Presentation presentation = ReadView(head + "<p:guide pos=\"100\" x:a=\"1\"/><p:guide pos=\"200\" x:a=\"2\"/>" + Tail);
        presentation.ViewProperties.Slide!.Guides.RemoveAt(0);

        AssertSame(head + "<p:guide pos=\"200\" x:a=\"2\"/>" + Tail, WriteView(presentation));
    }

    // @ stands for unknown attributes (and, in an empty element, an unknown child), # for an unknown child.
    private static string Fill(string template)
    {
        int at = template.IndexOf("@/>", StringComparison.Ordinal);
        while (at >= 0)
        {
            int start = template.LastIndexOf('<', at) + 1;
            int end = template.IndexOfAny([' ', '@'], start);
            template = template[..at] + Attribute + ">" + Child + "</" + template[start..end] + ">" + template[(at + 3)..];
            at = template.IndexOf("@/>", StringComparison.Ordinal);
        }

        return template.Replace("@", Attribute, StringComparison.Ordinal).Replace("#", Child, StringComparison.Ordinal);
    }

    private static void AssertSame(string expected, string actual)
    {
        string left = Normalize(XElement.Parse(expected));
        string right = Normalize(XElement.Parse(actual));
        Assert.AreEqual(left, right);
    }

    // The declarations and the order of the attributes carry no content.
    private static string Normalize(XElement element)
    {
        string attributes = string.Concat(element.Attributes().Where(static a => !a.IsNamespaceDeclaration).Select(static a => " " + a.Name + "=" + a.Value).Order(StringComparer.Ordinal));
        return "<" + element.Name + attributes + ">" + string.Concat(element.Elements().Select(Normalize)) + "</>";
    }

    private static Presentation LoadGeometry(string geometry)
    {
        string shape = "<p:sp xmlns:x=\"" + X + "\"><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>" + geometry + "</p:spPr></p:sp>";
        return PptxPresentationLoader.Load(new MemoryStream(AreaDecks.BuildSlide(shape), writable: false), DocumentFormat.Pptx, new LoadOptions());
    }

    private static XElement[] SavedGeometries(Presentation presentation)
    {
        presentation.Slides[0].Shapes.Shapes[0].Name = "Edited";
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        using var archive = new System.IO.Compression.ZipArchive(stream);
        using Stream part = archive.GetEntry("ppt/slides/slide1.xml")!.Open();
        return [.. XDocument.Load(part).Descendants().Where(static element => element.Name.LocalName is "prstGeom" or "custGeom")];
    }

    private static Presentation LoadSlide(string body)
    {
        string shape = "<p:sp xmlns:x=\"" + X + "\"><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr>" + body + "</a:bodyPr><a:p/></p:txBody></p:sp>";
        return PptxPresentationLoader.Load(new MemoryStream(AreaDecks.BuildSlide(shape), writable: false), DocumentFormat.Pptx, new LoadOptions());
    }

    private static TextBodyProperties Properties(Presentation presentation)
    {
        return ((AutoShape)presentation.Slides[0].Shapes.Shapes[0]).TextBody!.Properties;
    }

    // The a:bodyPr of the saved slide. An edit makes the saver write the page.
    private static string SavedBody(Presentation presentation)
    {
        presentation.Slides[0].Shapes.Shapes[0].Name = "Edited";
        using var stream = new MemoryStream();
        presentation.Save(stream, DocumentFormat.Pptx);
        stream.Position = 0;
        using var archive = new System.IO.Compression.ZipArchive(stream);
        using Stream part = archive.GetEntry("ppt/slides/slide1.xml")!.Open();
        return XDocument.Load(part).Descendants(XName.Get("bodyPr", A)).First().ToString(System.Xml.Linq.SaveOptions.DisableFormatting);
    }

    private static Presentation ReadView(string xml)
    {
        var presentation = Presentation.Create();
        for (int i = 0; i < 2; i++)
        {
            var slide = new Slide(presentation);
            presentation.PageIds.AssignNewId(slide);
            presentation.Slides.AttachLast(slide);
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "/ppt/viewProps.xml", ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, new TestNode("viewProps part"), scope);
        ViewPropsPartMapper.Read(context, reader, presentation, recorder, id => presentation.Slides[id == "rId1" ? 0 : 1]);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return presentation;
    }

    private static string WriteView(Presentation presentation)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, "/ppt/viewProps.xml"))
        {
            ViewPropsPartMapper.Write(writer, new PreservedXmlEmitter(scope), presentation, slide => ReferenceEquals(slide, presentation.Slides[0]) ? "rId1" : "rId2");
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
}
