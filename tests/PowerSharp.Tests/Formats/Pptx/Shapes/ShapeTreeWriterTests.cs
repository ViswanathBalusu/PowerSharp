// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the shape-tree writer (T09.02.07): the written XML of shapes made or changed in memory against markup written out here from ECMA-376 Part 1 and spec 09
/// section 5, and a read-write-read identity check on every hand-written fixture of the shape-tree reader tests (T09.02.03) and of the non-visual reader tests
/// (T09.02.04), each read once with no readers registered (everything kept verbatim) and once with the non-visual and transform readers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-003")]
[Requirement("SR-SHP-004")]
[Requirement("SR-SHP-005")]
[Requirement("SR-SHP-006")]
[Requirement("SR-SHP-007")]
[Requirement("SR-SHP-008")]
[Requirement("SR-SHP-009")]
[Requirement("SR-SHP-028")]
[Requirement("SR-SHP-036")]
[Requirement("SR-SHP-045")]
[Requirement("SR-SHP-080")]
[Requirement("SR-SHP-083")]
[Requirement("FR-SHP-008")]
[Requirement("FR-SHP-028")]
[Requirement("FR-SHP-040")]
[Requirement("FR-SHP-044")]
public sealed class ShapeTreeWriterTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A14 = "http://schemas.microsoft.com/office/drawing/2010/main";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Adec = "http://schemas.microsoft.com/office/drawing/2017/decorative";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string HyperlinkType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/hyperlink";

    private const string Namespaces =
        " xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a14=\"" + A14 + "\" xmlns:a16=\"" + A16
        + "\" xmlns:adec=\"" + Adec + "\" xmlns:p14=\"" + P14 + "\"";

    private const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";
    private const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";
    private const string ExampleUri = "http://example.com/2026/unknown-graphic";
    private const string CreationIdUri = "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}";
    private const string DecorativeUri = "{C183D7F6-B498-43B3-948B-1728B52AA6E4}";
    private const string UnknownA = "{11111111-2222-3333-4444-555555555555}";
    private const string UnknownB = "{AAAAAAAA-2222-3333-4444-555555555555}";

    // ---- the fixtures of the shape-tree reader tests (T09.02.03) ----

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"7\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string TableFrame =
        "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"9\" name=\"Table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData></a:graphic></p:graphicFrame>";

    private const string ChartFrame =
        "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"12\" name=\"Chart\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"5\" y=\"6\"/><a:ext cx=\"7\" cy=\"8\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"" + ChartUri + "\"/></a:graphic></p:graphicFrame>";

    private const string ExampleFrame =
        "<p:graphicFrame bwMode=\"gray\" foo=\"bar\"><p:nvGraphicFramePr><p:cNvPr id=\"13\" name=\"Example\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
        + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"9\" cy=\"9\"/></p:xfrm>"
        + "<a:graphic><a:graphicData uri=\"" + ExampleUri + "\"><x:thing xmlns:x=\"urn:x\" k=\"v\"/></a:graphicData></a:graphic>"
        + "<p:extLst><p:ext uri=\"{11111111-2222-3333-4444-555555555555}\"><x:keep xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:graphicFrame>";

    private const string Hologram = "<f:hologram xmlns:f=\"urn:future\" depth=\"3\"/>";

    private const string EveryKind =
        Header
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Title\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
        + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Inner\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
        + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"5\" name=\"Line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>"
        + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"6\" name=\"Nested\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"8\" name=\"Deep\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:grpSp>"
        + "</p:grpSp>"
        + TableFrame
        + ChartFrame
        + ExampleFrame
        + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"14\" name=\"Top line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>"
        + "<p:pic><p:nvPicPr><p:cNvPr id=\"10\" name=\"Pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>"
        + "<p:contentPart r:id=\"rId9\"/>"
        + "<p14:contentPart r:id=\"rId10\"/>"
        + Hologram
        + "<p:extLst><p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:tree xmlns:x=\"urn:x\"/></p:ext></p:extLst>";

    private const string Alternate =
        Header
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Before\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
        + "<mc:AlternateContent><mc:Choice Requires=\"a16\"><p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Choice>"
        + "<mc:Fallback><p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Fallback\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></mc:Fallback></mc:AlternateContent>"
        + "<p:sp><p:nvSpPr><p:cNvPr id=\"5\" name=\"After\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";

    // ---- harness ----

    private enum Readers
    {
        // No reader is registered: every child of a shape element is kept verbatim.
        None,

        // The non-visual reader, the transform reader of frames and test readers of p:spPr and p:grpSpPr that read only the transform.
        Full,
    }

    private sealed class Reading
    {
        public required ShapeTree Tree { get; init; }

        public required PagePartLayout Layout { get; init; }

        public required ShapeReadState State { get; init; }

        public required ShapeTransformTable Transforms { get; init; }

        public Shape this[int index] => Tree.Shapes[index];
    }

    public static IEnumerable<object[]> Fixtures()
    {
        // The fixtures of T09.02.03: every element kind, frames, unknown elements, group payloads, the root and alternate content.
        yield return ["every kind", EveryKind];
        yield return ["frames", Header + TableFrame + ChartFrame + ExampleFrame];
        yield return [
            "unknown element between shapes",
            Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"First\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + Hologram
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Last\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>",
        ];
        yield return [
            "unresolved picture and content part",
            Header
            + "<p:pic><p:nvPicPr><p:cNvPr id=\"10\" name=\"Pic\"/><p:cNvPicPr/><p:nvPr/></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>"
            + "<p:contentPart r:id=\"rId9\"/>",
        ];
        yield return [
            "children of a shape",
            Header + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:xfrm/></p:spPr><p:style/><p:txBody/></p:sp>",
        ];
        yield return [
            "useBgFill and other attributes",
            Header
            + "<p:sp useBgFill=\"1\" extra=\"x\"><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp useBgFill=\"0\"><p:nvSpPr><p:cNvPr id=\"3\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"C\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>",
        ];
        yield return ["duplicate header", Header + "<p:nvGrpSpPr><p:cNvPr id=\"99\" name=\"\"/></p:nvGrpSpPr>"];
        yield return [
            "group payloads",
            Header
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"5\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:extLst><p:ext uri=\"{BBBBBBBB-0000-0000-0000-000000000002}\"><x:g xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:grpSp>",
        ];
        yield return ["root", Header + "<p:sp><p:nvSpPr><p:cNvPr id=\"1\" name=\"Takes 1\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"];
        yield return ["empty tree", Header];
        yield return ["alternate content", Alternate];

        // The fixtures of T09.02.04 that use the canonical forms of their values.
        yield return ["cNvPr attributes", Header + Sp("<p:cNvPr id=\"42\" name=\"Title 1\" descr=\"A cat on a mat\" hidden=\"1\" title=\"Cat\"/>")];
        yield return [
            "empty description and title",
            Header + Sp("<p:cNvPr id=\"2\" name=\"Absent\"/>") + Sp("<p:cNvPr id=\"3\" name=\"Empty\" descr=\"\" title=\"\"/>") + Sp("<p:cNvPr id=\"4\" name=\"\"/>"),
        ];
        yield return ["explicit defaults", Header + Sp("<p:cNvPr id=\"3\" name=\"b\" hidden=\"0\"/>", "<p:cNvSpPr txBox=\"0\"/>", "<p:nvPr isPhoto=\"0\" userDrawn=\"0\"/>")];
        yield return ["cNvPr unknown content", Header + Sp("<p:cNvPr id=\"2\" name=\"S\" other=\"1\"><f:before xmlns:f=\"urn:f\"/></p:cNvPr>")];
        yield return [
            "cNvPr extensions",
            Header + Sp(
                "<p:cNvPr id=\"2\" name=\"S\"><a:extLst>"
                + Ext(UnknownA)
                + Ext(CreationIdUri, "<a16:creationId id=\"{6A9C2D3E-1B4F-4C5A-8E7D-9F0A1B2C3D4E}\"/>")
                + Ext(UnknownB)
                + Ext(DecorativeUri, "<adec:decorative val=\"1\"/>")
                + "</a:extLst></p:cNvPr>"),
        ];
        yield return ["decorative off", Header + Sp("<p:cNvPr id=\"3\" name=\"off\"><a:extLst>" + Ext(DecorativeUri, "<adec:decorative val=\"0\"/>") + "</a:extLst></p:cNvPr>")];
        yield return ["hyperlinks kept verbatim", Header + Sp("<p:cNvPr id=\"2\" name=\"S\"><a:hlinkClick r:id=\"rId1\"/><a:hlinkHover r:id=\"rId1\"/></p:cNvPr>")];
        yield return [
            "locks",
            Header
            + Sp(cNvSpPr: "<p:cNvSpPr txBox=\"1\"><a:spLocks noGrp=\"1\" noRot=\"0\" noTextEdit=\"1\" future=\"x\"><f:inside xmlns:f=\"urn:f\"/></a:spLocks></p:cNvSpPr>")
            + Sp("<p:cNvPr id=\"3\" name=\"T\"/>", "<p:cNvSpPr><a:spLocks/><a:extLst>" + Ext(UnknownA) + "</a:extLst></p:cNvSpPr>"),
        ];
        yield return [
            "connector",
            Header
            + "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"5\" name=\"C\"/><p:cNvCxnSpPr><a:cxnSpLocks noMove=\"1\"/><a:stCxn id=\"3\" idx=\"1\"/><a:endCxn id=\"4\" idx=\"0\"/></p:cNvCxnSpPr>"
            + "<p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>",
        ];
        yield return [
            "graphic frame and group locks",
            Header
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"9\" name=\"Table\"/><p:cNvGraphicFramePr><a:graphicFrameLocks noGrp=\"1\"/></p:cNvGraphicFramePr><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData></a:graphic></p:graphicFrame>"
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr><a:grpSpLocks noUngrp=\"1\"/></p:cNvGrpSpPr><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:grpSp>",
        ];
        yield return [
            "application properties",
            Header
            + Sp(nvPr: "<p:nvPr isPhoto=\"1\" userDrawn=\"1\"><p:ph type=\"title\"/></p:nvPr>")
            + Sp("<p:cNvPr id=\"3\" name=\"Body\"/>", nvPr: "<p:nvPr><p:ph type=\"body\" sz=\"quarter\" idx=\"13\" hasCustomPrompt=\"1\"/></p:nvPr>")
            + Sp(
                "<p:cNvPr id=\"4\" name=\"Data\"/>",
                nvPr: "<p:nvPr other=\"1\"><p:custDataLst><p:tags r:id=\"rId5\"/></p:custDataLst><p:extLst><p:ext uri=\"" + UnknownA + "\"><x:k xmlns:x=\"urn:x\"/></p:ext></p:extLst></p:nvPr>"),
        ];
        yield return [
            "container content",
            Header
            + "<p:sp><p:nvSpPr foo=\"1\"><f:first xmlns:f=\"urn:f\"/><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/><f:last xmlns:f=\"urn:f\"/></p:nvSpPr><p:spPr/></p:sp>",
        ];
        yield return [
            "transforms",
            Header
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"R\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm rot=\"5400000\" flipH=\"1\"><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm></p:spPr></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Partial\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr>"
            + "<p:spPr><a:xfrm flipV=\"0\"><a:off x=\"1\" y=\"2\"/></a:xfrm></p:spPr></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"Kept\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm foo=\"1\"><a:off x=\"1\" y=\"2\"/><f:mid xmlns:f=\"urn:f\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr></p:sp>"
            + "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"5\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"3\" cy=\"4\"/></a:xfrm></p:grpSpPr>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"6\" name=\"In\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:grpSp>"
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"17\" name=\"F\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData></a:graphic></p:graphicFrame>",
        ];
    }

    private static string Sp(string cNvPr = "<p:cNvPr id=\"2\" name=\"S\"/>", string cNvSpPr = "<p:cNvSpPr/>", string nvPr = "<p:nvPr/>")
    {
        return "<p:sp><p:nvSpPr>" + cNvPr + cNvSpPr + nvPr + "</p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Ext(string uri, string content = "<x:k xmlns:x=\"urn:x\"/>")
    {
        return "<a:ext uri=\"" + uri + "\">" + content + "</a:ext>";
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static Reading Read(string treeContent, Readers readers, IHyperlinkReadHost? hyperlinks = null, ContentPartResolver? contentParts = null)
    {
        string xml = "<p:sld" + Namespaces + "><p:cSld><p:spTree>" + treeContent + "</p:spTree></p:cSld></p:sld>";
        OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        var seams = new ShapeTreeSeams { ContentPartResolver = contentParts };
        var transforms = new ShapeTransformTable();
        NonVisualPropertiesReader? nonVisual = null;
        if (readers == Readers.Full)
        {
            nonVisual = new NonVisualPropertiesReader(hyperlinks);
            nonVisual.Register(seams);
            _ = seams
                .RegisterChild(ShapeElementKind.GraphicFrame, "xfrm", transforms.CreateGraphicFrameReader())
                .RegisterChild(ShapeElementKind.Sp, "spPr", TransformOnlyReader(transforms))
                .RegisterChild(ShapeElementKind.CxnSp, "spPr", TransformOnlyReader(transforms))
                .RegisterChild(ShapeElementKind.GrpSp, "grpSpPr", TransformOnlyReader(transforms));
        }

        ShapeTreeReadResult result = new ShapeTreeReader(context, reader, recorder, preserver, seams).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout blocks = preserver.Complete(CommonSlideDataMapper.DefaultCanonical);
        _ = AlternateContentShapeReader.Apply(blocks, scope, SlidePart);
        var layout = new PagePartLayout(reader.Mce.PartContext, blocks, [], null, null, result.ExtensionLists, result.DeclaredBackgroundFill);
        return new Reading
        {
            Tree = tree,
            Layout = layout,
            State = new ShapeReadState { NonVisual = nonVisual, Transforms = transforms },
            Transforms = transforms,
        };
    }

    // A reader of p:spPr and p:grpSpPr for these tests: it reads the transform into the table and drops the rest of the element.
    private static ShapeChildReader TransformOnlyReader(ShapeTransformTable table)
    {
        return (services, reader, shape) =>
        {
            if (reader.IsEmptyElement)
            {
                return true;
            }

            int depth = reader.Depth;
            _ = reader.Read();
            while (!(reader.NodeType == XmlNodeType.EndElement && reader.Depth == depth))
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "xfrm" && reader.NamespaceURI == A)
                {
                    if (shape is GroupShape group)
                    {
                        table.SetRead(group, TransformReader.ReadGroupTransform(services.Context, reader, services.Recorder));
                    }
                    else
                    {
                        table.SetRead(shape, TransformReader.ReadTransform(services.Context, reader, services.Recorder));
                    }

                    _ = reader.Read();
                }
                else if (reader.NodeType == XmlNodeType.Element)
                {
                    reader.Skip();
                }
                else
                {
                    _ = reader.Read();
                }
            }

            return true;
        };
    }

    private static XElement Write(Reading reading, ShapeTreeWriteSeams? seams = null)
    {
        return Write(reading.Tree, reading.Layout, new ShapeTreeWriter(seams, reading.State));
    }

    private static XElement Write(ShapeTree tree, PagePartLayout layout, ShapeTreeWriter shapeTreeWriter)
    {
        string text = WriteText(tree, layout, shapeTreeWriter);
        return XElement.Parse(text).Descendants(XName.Get("spTree", P)).Single();
    }

    private static string WriteText(ShapeTree tree, PagePartLayout layout, ShapeTreeWriter shapeTreeWriter)
    {
        OperationScope scope = NewScope();
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var emitter = new PreservedXmlEmitter(scope, layout.MceContext, SlidePart);
            AlternateContentSave save = layout.AlternateContent.PrepareSave(CommonSlideDataMapper.DefaultCanonical, scope, SlidePart);
            var session = new PageWriteSession(writer, emitter, save, ExtensionListHandler.Default, layout, shapeTreeWriter);
            shapeTreeWriter.Plan(session, tree);
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            shapeTreeWriter.RegisterNamespaces(namespaces, tree);
            emitter.StartRoot(writer, "sld", namespaces);
            writer.StartElement("p", "cSld");
            session.WriteShapeTree(tree);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        stream.Position = 0;
        using var text = new StreamReader(stream, Encoding.UTF8);
        return text.ReadToEnd();
    }

    private static XElement Tree(string content)
    {
        return XElement.Parse("<p:spTree" + Namespaces + ">" + content + "</p:spTree>");
    }

    private static XElement Element(string xml)
    {
        return XElement.Parse("<root" + Namespaces + ">" + xml + "</root>").Elements().Single();
    }

    // Compares markup with namespace declarations left out and attributes in name order: neither carries meaning in XML.
    private static void AssertXml(XElement expected, XElement actual, string message)
    {
        XElement left = Normalize(expected);
        XElement right = Normalize(actual);
        Assert.IsTrue(XNode.DeepEquals(left, right), message + ": expected\n" + left + "\nbut was\n" + right);
    }

    private static XElement Normalize(XElement element)
    {
        var copy = new XElement(element.Name, element.Attributes()
            .Where(static attribute => !attribute.IsNamespaceDeclaration)
            .OrderBy(static attribute => attribute.Name.NamespaceName, StringComparer.Ordinal)
            .ThenBy(static attribute => attribute.Name.LocalName, StringComparer.Ordinal)
            .Select(static attribute => new XAttribute(attribute.Name, attribute.Value)));
        foreach (XNode node in element.Nodes())
        {
            copy.Add(node is XElement child ? Normalize(child) : node);
        }

        return copy;
    }

    // The shapes of a tree as the model holds them, for the identity check.
    private static string Describe(ShapeTree tree)
    {
        var builder = new StringBuilder();
        foreach (Shape shape in tree.Descendants())
        {
            _ = builder.Append(CultureInfo.InvariantCulture, $"{shape.GetType().Name}|{shape.Id}|{shape.Name}|{shape.AltText}|{shape.AltTextTitle}|{shape.IsHidden}")
                .Append(CultureInfo.InvariantCulture, $"|{shape.IsPhoto}|{shape.IsUserDrawn}|{shape.Locks}|{shape.CreationId}|{shape.DeclaredDecorative}")
                .Append(CultureInfo.InvariantCulture, $"|{shape.BlackWhiteModeToken}|{shape.Placeholder?.TypeToken}|{shape.ClickAction?.Url}|{shape.HoverAction?.Url}")
                .Append(CultureInfo.InvariantCulture, $"|{(shape as AutoShape)?.IsTextBox}|{(shape as AutoShape)?.UseBackgroundFill}|{shape.PreservedOrNull?.Count ?? 0}")
                .Append('\n');
        }

        return builder.ToString();
    }

    private static Reading ReadOne(string shapeXml, Readers readers = Readers.Full)
    {
        return Read(Header + shapeXml, readers);
    }

    // The content of a written tree as markup without added white space, to read it again.
    private static string Content(XElement tree)
    {
        return string.Concat(tree.Nodes().Select(static node => node.ToString(System.Xml.Linq.SaveOptions.DisableFormatting)));
    }

    private static void AssertSequence(string message, IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray(), message);
    }

    // The shape elements of a written tree, without its root properties.
    private static XElement[] Shapes(XElement tree)
    {
        return [.. tree.Elements().Skip(2)];
    }

    // ---- read, write, read ----

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void RoundTrip_WithoutReaders_WritesTheFixtureBackAndReadsTheSameModel(string name, string content)
    {
        AssertRoundTrip(name, content, Readers.None);
    }

    [TestMethod]
    [DynamicData(nameof(Fixtures))]
    public void RoundTrip_WithTheNonVisualAndTransformReaders_WritesTheFixtureBackAndReadsTheSameModel(string name, string content)
    {
        AssertRoundTrip(name, content, Readers.Full);
    }

    private static void AssertRoundTrip(string name, string content, Readers readers)
    {
        Reading first = Read(content, readers);
        XElement written = Write(first);
        AssertXml(Tree(content), written, name + ": the written tree is the fixture");

        Reading second = Read(Content(written), readers);
        Assert.AreEqual(Describe(first.Tree), Describe(second.Tree), name + ": the second read has the model of the first");
        AssertXml(written, Write(second), name + ": the second write is the first");
    }

    [TestMethod]
    public void RoundTrip_ATreeWithoutRootPropertiesGainsTheDefaultOnesAndKeepsItsShapes()
    {
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
        Reading first = Read(Shape, Readers.Full);

        XElement written = Write(first);

        XElement[] children = [.. written.Elements()];
        Assert.AreEqual(XName.Get("nvGrpSpPr", P), children[0].Name, "FR-SHP-008: the tree's own nvGrpSpPr and grpSpPr come first.");
        Assert.AreEqual(XName.Get("grpSpPr", P), children[1].Name);
        AssertXml(Element(Shape), children[2], "The shape");
        Reading second = Read(Content(written), Readers.Full);
        Assert.AreEqual(Describe(first.Tree), Describe(second.Tree));
    }

    [TestMethod]
    public void RoundTrip_UnknownPayloadsAreWrittenByteForByte()
    {
        Reading reading = Read(EveryKind, Readers.Full);

        string text = WriteText(reading.Tree, reading.Layout, new ShapeTreeWriter(null, reading.State));

        foreach (UnknownShape unknown in reading.Tree.Shapes.OfType<UnknownShape>())
        {
            StringAssert.Contains(text, unknown.Element.Text, "An unknown shape is written as its payload holds it.");
        }

        var frame = (UnknownGraphicFrame)reading.Tree.Shapes.Single(static shape => shape.Name == "Example");
        StringAssert.Contains(text, frame.GraphicData.Text, "SR-SHP-009: the graphic data of an unknown frame is written as read.");
        StringAssert.Contains(text, "<x:keep xmlns:x=\"urn:x\" />", "The unknown extension of the frame keeps its content.");
    }

    [TestMethod]
    public void RoundTrip_HyperlinksWithAHostAreWrittenFromTheModel()
    {
        string content = Header + Sp(
            "<p:cNvPr id=\"2\" name=\"S\">"
            + "<a:hlinkClick r:id=\"rId1\" tooltip=\"Go\"><a:extLst>" + Ext(UnknownA) + "</a:extLst></a:hlinkClick>"
            + "<a:hlinkHover r:id=\"rId2\"/>"
            + "</p:cNvPr>");
        var read = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = read.Add(HyperlinkType, "https://example.org/click", TargetMode.External, "rId1");
        _ = read.Add(HyperlinkType, "https://example.org/hover", TargetMode.External, "rId2");
        Reading reading = Read(content, Readers.Full, new RelationshipHyperlinkHost(read));
        var written = new RelationshipCollection(PartName.Parse(SlidePart));

        XElement tree = Write(reading, new ShapeTreeWriteSeams { Hyperlinks = new RelationshipHyperlinkHost(written) });

        AssertXml(Tree(content), tree, "The links, their tooltip and their unknown extension are written back");
        Assert.AreEqual("https://example.org/click", written.GetById("rId1")!.Target);
        Assert.AreEqual("https://example.org/hover", written.GetById("rId2")!.Target);
    }

    [TestMethod]
    public void RoundTrip_AContentPartWithItsTargetIsKeptVerbatim()
    {
        const string Part = "<p:contentPart r:id=\"rId9\" bwMode=\"ltGray\"><p:nvContentPartPr/></p:contentPart>";
        Reading reading = Read(
            Header + Part,
            Readers.Full,
            contentParts: id => new PartReference(id, "http://schemas.openxmlformats.org/officeDocument/2006/relationships/customXml", "/ppt/ink/ink1.xml", "application/inkml+xml"));
        Assert.IsInstanceOfType<UnknownContentPart>(reading[0]);

        AssertXml(Element(Part), Shapes(Write(reading)).Single(), "The content part");
    }

    // ---- shapes made in memory ----

    [TestMethod]
    public void Write_ANewShapeHasItsRequiredChildrenAndNoDefaults()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape { Name = "Box" };
        tree.Shapes.Add(shape);
        shape.Id = 2;
        var connector = new Connector { Name = "Line" };
        tree.Shapes.Add(connector);
        connector.Id = 3;

        XElement[] shapes = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter()));

        // SR-SHP-003, SR-SHP-005, SR-SHP-036, SR-SHP-083: nvSpPr with id and name, an spPr even without content, nothing for defaults.
        AssertXml(Element("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Box\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"), shapes[0], "The shape");
        AssertXml(Element("<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"3\" name=\"Line\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>"), shapes[1], "The connector");
    }

    [TestMethod]
    public void Write_AnEmptyNameIsWritten()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape();
        tree.Shapes.Add(shape);
        shape.Id = 5;
        shape.Name = string.Empty;

        XElement written = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter())).Single();

        XElement cNvPr = written.Descendants(XName.Get("cNvPr", P)).Single();
        Assert.AreEqual(string.Empty, (string?)cNvPr.Attribute("name"), "SR-SHP-036: cNvPr@name is required, an empty one included.");
        Assert.AreEqual("5", (string?)cNvPr.Attribute("id"));
    }

    [TestMethod]
    public void Write_TheNonVisualPropertiesOfTheModelGoIntoTheirElementsInSchemaOrder()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape
        {
            Name = "T",
            AltText = "d",
            AltTextTitle = "t",
            IsHidden = true,
            IsTextBox = true,
            UseBackgroundFill = true,
            IsDecorative = true,
            IsPhoto = true,
        };
        tree.Shapes.Add(shape);
        shape.Id = 2;
        shape.Locks = ShapeLockFlags.Move | ShapeLockFlags.Rotate | ShapeLockFlags.EditText;
        shape.CreationId = new Guid("6A9C2D3E-1B4F-4C5A-8E7D-9F0A1B2C3D4E");

        XElement written = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter())).Single();

        AssertXml(
            Element(
                "<p:sp useBgFill=\"1\"><p:nvSpPr>"
                + "<p:cNvPr id=\"2\" name=\"T\" descr=\"d\" hidden=\"1\" title=\"t\"><a:extLst>"
                + Ext(CreationIdUri, "<a16:creationId id=\"{6A9C2D3E-1B4F-4C5A-8E7D-9F0A1B2C3D4E}\"/>")
                + Ext(DecorativeUri, "<adec:decorative val=\"1\"/>")
                + "</a:extLst></p:cNvPr>"
                + "<p:cNvSpPr txBox=\"1\"><a:spLocks noRot=\"1\" noMove=\"1\" noTextEdit=\"1\"/></p:cNvSpPr>"
                + "<p:nvPr isPhoto=\"1\"/></p:nvSpPr><p:spPr/></p:sp>"),
            written,
            "The shape");
        string[] lockAttributes = [.. written.Descendants(XName.Get("spLocks", A)).Single().Attributes().Select(static attribute => attribute.Name.LocalName)];
        AssertSequence("Lock attributes are in the order of CT_ShapeLocking.", lockAttributes, "noRot", "noMove", "noTextEdit");
    }

    [TestMethod]
    public void Write_ConnectionEndsAreWrittenAfterTheLockElement()
    {
        var tree = new ShapeTree();
        var connector = new Connector { Name = "C", Start = new ConnectionEnd(3, 1), End = new ConnectionEnd(4, 0) };
        tree.Shapes.Add(connector);
        connector.Id = 5;
        connector.Locks = ShapeLockFlags.Move;

        XElement written = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter())).Single();

        AssertXml(
            Element("<p:cNvCxnSpPr><a:cxnSpLocks noMove=\"1\"/><a:stCxn id=\"3\" idx=\"1\"/><a:endCxn id=\"4\" idx=\"0\"/></p:cNvCxnSpPr>"),
            written.Descendants(XName.Get("cNvCxnSpPr", P)).Single(),
            "CT_NonVisualConnectorProperties");
    }

    [TestMethod]
    public void Write_AHyperlinkWithoutAHostCannotBeWritten()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape { Name = "L", ClickAction = Hyperlink.ToUrl("https://example.org/") };
        tree.Shapes.Add(shape);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => Write(tree, PagePartLayout.Empty, new ShapeTreeWriter()));
    }

    [TestMethod]
    public void Write_AHyperlinkOfTheModelReplacesOneKeptVerbatim()
    {
        Reading reading = ReadOne(Sp("<p:cNvPr id=\"2\" name=\"S\"><a:hlinkClick r:id=\"rId7\"/></p:cNvPr>"));
        reading[0].ClickAction = Hyperlink.ToUrl("https://example.org/new");
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));

        XElement written = Shapes(Write(reading, new ShapeTreeWriteSeams { Hyperlinks = new RelationshipHyperlinkHost(relationships) })).Single();

        XElement link = written.Descendants(XName.Get("hlinkClick", A)).Single();
        string id = (string)link.Attribute(XName.Get("id", R))!;
        Assert.AreEqual("https://example.org/new", relationships.GetById(id)!.Target);
    }

    // ---- defaults ----

    [TestMethod]
    public void Write_ADefaultIsWrittenOnlyWhereTheFileHadIt()
    {
        Reading reading = ReadOne(
            Sp("<p:cNvPr id=\"2\" name=\"Was hidden\" hidden=\"1\"/>", "<p:cNvSpPr txBox=\"1\"/>")
            + Sp("<p:cNvPr id=\"3\" name=\"Never hidden\"/>"));
        reading[0].IsHidden = false;
        ((AutoShape)reading[0]).IsTextBox = false;

        XElement[] written = Shapes(Write(reading));

        AssertXml(Element("<p:cNvPr id=\"2\" name=\"Was hidden\" hidden=\"0\"/>"), written[0].Descendants(XName.Get("cNvPr", P)).Single(), "A declared default stays");
        AssertXml(Element("<p:cNvSpPr txBox=\"0\"/>"), written[0].Descendants(XName.Get("cNvSpPr", P)).Single(), "A declared default stays");
        AssertXml(Element("<p:cNvPr id=\"3\" name=\"Never hidden\"/>"), written[1].Descendants(XName.Get("cNvPr", P)).Single(), "FR-SHP-008: no default is added");
    }

    [TestMethod]
    public void Write_ALockElementIsWrittenWhenNeededOrRead()
    {
        Reading reading = ReadOne(
            Sp(cNvSpPr: "<p:cNvSpPr><a:spLocks noGrp=\"1\"/></p:cNvSpPr>")
            + Sp("<p:cNvPr id=\"3\" name=\"Plain\"/>"));
        reading[0].Locks = ShapeLockFlags.None;

        XElement[] written = Shapes(Write(reading));

        AssertXml(Element("<p:cNvSpPr><a:spLocks noGrp=\"0\"/></p:cNvSpPr>"), written[0].Descendants(XName.Get("cNvSpPr", P)).Single(), "The element read stays, its unset lock as 0");
        AssertXml(Element("<p:cNvSpPr/>"), written[1].Descendants(XName.Get("cNvSpPr", P)).Single(), "FR-SHP-040: no lock element without a lock");
    }

    [TestMethod]
    public void Write_UseBgFillFollowsTheModelAndTheRead()
    {
        Reading reading = ReadOne(
            "<p:sp useBgFill=\"0\"><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"B\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"C\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>");
        ((AutoShape)reading[2]).UseBackgroundFill = true;

        XElement[] written = Shapes(Write(reading));

        Assert.AreEqual("0", (string?)written[0].Attribute("useBgFill"));
        Assert.IsNull(written[1].Attribute("useBgFill"));
        Assert.AreEqual("1", (string?)written[2].Attribute("useBgFill"));
    }

    // ---- transforms ----

    [TestMethod]
    public void Write_AChangedTransformWritesBothOffsetAndExtent()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape { Name = "S" };
        tree.Shapes.Add(shape);
        shape.Id = 2;
        var transforms = new ShapeTransformTable();
        transforms.Set(shape, new DeclaredTransform(new Point2D(new Length(100), new Length(200)), null, null, null, null));

        XElement written = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter(null, new ShapeReadState { Transforms = transforms }))).Single();

        // SR-SHP-045: an extent the transform does not declare is 0 for a shape that is not a placeholder, without an effective frame.
        AssertXml(
            Element("<p:spPr><a:xfrm><a:off x=\"100\" y=\"200\"/><a:ext cx=\"0\" cy=\"0\"/></a:xfrm></p:spPr>"),
            written.Element(XName.Get("spPr", P))!,
            "The shape properties");
    }

    [TestMethod]
    public void Write_TheTransformOfTheModelIsWrittenWithoutAnyReadState()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape
        {
            Name = "S",
            DeclaredTransform = new DeclaredTransform(new Point2D(new Length(1), new Length(2)), new Size2D(new Length(3), new Length(4)), null, null, null),
        };
        tree.Shapes.Add(shape);
        shape.Id = 2;

        XElement written = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter(null))).Single();

        AssertXml(
            Element("<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm></p:spPr>"),
            written.Element(XName.Get("spPr", P))!,
            "The shape properties");
    }

    [TestMethod]
    public void Write_TheEffectiveFrameCompletesAChangedTransform()
    {
        var tree = new ShapeTree();
        var shape = new AutoShape { Name = "S" };
        tree.Shapes.Add(shape);
        shape.Id = 2;
        var transforms = new ShapeTransformTable();
        transforms.Set(shape, new DeclaredTransform(null, new Size2D(new Length(30), new Length(40)), null, null, null));
        var seams = new ShapeTreeWriteSeams
        {
            EffectiveFrames = new FixedFrames(new ShapeFrame(new Length(7), new Length(8), new Length(1), new Length(1), Angle.Zero, false, false)),
        };

        XElement written = Shapes(Write(tree, PagePartLayout.Empty, new ShapeTreeWriter(seams, new ShapeReadState { Transforms = transforms }))).Single();

        AssertXml(
            Element("<p:spPr><a:xfrm><a:off x=\"7\" y=\"8\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm></p:spPr>"),
            written.Element(XName.Get("spPr", P))!,
            "The offset comes from the effective frame, the extent from the transform");
    }

    [TestMethod]
    public void Write_APlaceholderWithoutAnEffectiveFrameLeavesTheInheritedComponentOut()
    {
        Reading reading = ReadOne(
            "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Partial\"/><p:cNvSpPr/><p:nvPr><p:ph type=\"title\"/></p:nvPr></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"1\" y=\"2\"/></a:xfrm></p:spPr></p:sp>");
        reading.Transforms.Set(reading[0], new DeclaredTransform(new Point2D(new Length(5), new Length(6)), null, null, null, null));

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(Element("<p:spPr><a:xfrm><a:off x=\"5\" y=\"6\"/></a:xfrm></p:spPr>"), written.Element(XName.Get("spPr", P))!, "The extent is inherited");
    }

    [TestMethod]
    public void Write_RotationIsAddedOnlyToKindsThatRenderIt()
    {
        Reading reading = ReadOne(
            Sp()
            + TableFrame
            + "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"11\" name=\"Rotated table\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
            + "<p:xfrm rot=\"60000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"
            + "<a:graphic><a:graphicData uri=\"" + TableUri + "\"><a:tbl/></a:graphicData></a:graphic></p:graphicFrame>");
        var turned = new DeclaredTransform(
            new Point2D(new Length(1), new Length(2)),
            new Size2D(new Length(3), new Length(4)),
            Angle.FromDegrees(90),
            true,
            null);
        reading.Transforms.Set(reading[0], turned);
        reading.Transforms.Set(reading[1], turned);
        reading.Transforms.Set(reading[2], turned);

        XElement[] written = Shapes(Write(reading));

        AssertXml(
            Element("<a:xfrm rot=\"5400000\" flipH=\"1\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></a:xfrm>"),
            written[0].Descendants(XName.Get("xfrm", A)).Single(),
            "An auto shape renders rotation and flips");
        AssertXml(
            Element("<p:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"),
            written[1].Element(XName.Get("xfrm", P))!,
            "SR-SHP-080: a table does not get a rotation or a flip it did not have");
        AssertXml(
            Element("<p:xfrm rot=\"5400000\"><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/></p:xfrm>"),
            written[2].Element(XName.Get("xfrm", P))!,
            "A rotation that was read stays");
    }

    [TestMethod]
    public void Write_AFrameWithoutATransformHasAnEmptyXfrm()
    {
        Reading reading = ReadOne(TableFrame);
        reading.Transforms.Set(reading[0], null);

        XElement written = Shapes(Write(reading)).Single();

        // SR-SHP-083: p:xfrm is required in p:graphicFrame.
        string[] children = [.. written.Elements().Select(static element => element.Name.LocalName)];
        AssertSequence("The children of the frame", children, "nvGraphicFramePr", "xfrm", "graphic");
        Assert.IsFalse(written.Element(XName.Get("xfrm", P))!.HasElements);
    }

    [TestMethod]
    public void Write_AGroupWithoutAChildSpaceGetsTheOneThatKeepsItsChildren()
    {
        Reading reading = ReadOne(
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp></p:grpSp>");
        var group = (GroupShape)reading[0];
        reading.Transforms.SetGroup(
            group,
            new DeclaredGroupTransform(new Point2D(new Length(1), new Length(2)), new Size2D(new Length(3), new Length(4)), null, null, null, null, null));

        XElement written = Shapes(Write(reading)).Single();

        AssertXml(
            Element("<p:grpSpPr><a:xfrm><a:off x=\"1\" y=\"2\"/><a:ext cx=\"3\" cy=\"4\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"3\" cy=\"4\"/></a:xfrm></p:grpSpPr>"),
            written.Element(XName.Get("grpSpPr", P))!,
            "SR-SHP-004: the group properties");
    }

    // A group at (100, 100) of 180 × 120 with a child at (100, 100) of 60 × 40, as measured with PowerPoint: without a:chOff the child space starts at 0, so the child is at (200, 200); without
    // a:chExt the scale is 1, also when the size of the group changes. By hand: a turn of 90° about the center (190, 160) takes the center of the child from (230, 220) to (130, 200).
    [TestMethod]
    [DataRow("", "", 150, 130, 180, 120, 0, 250, 230, 60, 40, DisplayName = "moved")]
    [DataRow("", "", 100, 100, 360, 60, 0, 200, 200, 60, 40, DisplayName = "resized")]
    [DataRow("", "", 100, 100, 180, 120, 90, 110, 170, 40, 60, DisplayName = "rotated")]
    [DataRow("", "", 150, 130, 0, 0, 0, 250, 230, 60, 40, DisplayName = "resized to nothing")]
    [DataRow("<a:chOff x=\"100\" y=\"100\"/>", "", 150, 130, 360, 60, 0, 150, 130, 60, 40, DisplayName = "moved and resized, with a:chOff only")]
    [DataRow("", "<a:chExt cx=\"90\" cy=\"60\"/>", 150, 130, 180, 120, 0, 350, 330, 120, 80, DisplayName = "moved, with a:chExt only")]
    [Requirement("FR-SHP-055")]
    public void Write_AChangedGroupWithoutAChildSpace_KeepsTheSlidePositionOfItsChildren(
        string childOffset, string childExtent, int x, int y, int width, int height, int degrees, int left, int top, int boundsWidth, int boundsHeight)
    {
        Reading reading = ReadOne(
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
            + "<p:grpSpPr><a:xfrm><a:off x=\"100\" y=\"100\"/><a:ext cx=\"180\" cy=\"120\"/>" + childOffset + childExtent + "</a:xfrm></p:grpSpPr>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"100\" y=\"100\"/><a:ext cx=\"60\" cy=\"40\"/></a:xfrm></p:spPr></p:sp></p:grpSp>");
        var group = (GroupShape)reading[0];
        group.DeclaredGroupTransform = new DeclaredGroupTransform(
            new Point2D(new Length(x), new Length(y)),
            new Size2D(new Length(width), new Length(height)),
            group.DeclaredGroupTransform!.ChildOffset,
            group.DeclaredGroupTransform.ChildExtent,
            degrees == 0 ? null : Angle.FromDegrees(degrees),
            null,
            null);
        var expected = new Rect2D(new Length(left), new Length(top), new Length(boundsWidth), new Length(boundsHeight));
        Assert.AreEqual(expected, group.Shapes[0].GetSlideBounds(), "Before the save");

        var again = (GroupShape)Read(Content(Write(reading)), Readers.Full)[0];

        Assert.AreEqual(expected, again.Shapes[0].GetSlideBounds(), "After the save");
        Assert.AreEqual(group.Shapes[0].GetSlideBounds(BoundsKind.Frame), again.Shapes[0].GetSlideBounds(BoundsKind.Frame));
        Assert.AreEqual(group.GetSlideBounds(), again.GetSlideBounds());
    }

    [TestMethod]
    public void Write_AChangedGroupWithoutAnExtent_KeepsTheSlidePositionOfItsChildren()
    {
        Reading reading = ReadOne(
            "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr><a:xfrm><a:off x=\"100\" y=\"100\"/></a:xfrm></p:grpSpPr>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"4\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr>"
            + "<p:spPr><a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"60\" cy=\"40\"/></a:xfrm></p:spPr></p:sp></p:grpSp>");
        var group = (GroupShape)reading[0];
        group.DeclaredGroupTransform = new DeclaredGroupTransform(new Point2D(new Length(300), new Length(400)), null, null, null, null, null, null);
        var expected = new Rect2D(new Length(310), new Length(420), new Length(60), new Length(40));
        Assert.AreEqual(expected, group.Shapes[0].GetSlideBounds());

        XElement written = Write(reading);

        AssertXml(
            Element("<a:xfrm><a:off x=\"300\" y=\"400\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm>"),
            Shapes(written).Single().Element(XName.Get("grpSpPr", P))!.Element(XName.Get("xfrm", A))!,
            "An extent of 0 means the scale 1");
        Assert.AreEqual(expected, ((GroupShape)Read(Content(written), Readers.Full)[0]).Shapes[0].GetSlideBounds());
    }

    // ---- order and seams ----

    [TestMethod]
    public void Write_ShapesFollowTheZOrderOfTheModelAndPayloadsKeepTheirGaps()
    {
        Reading reading = ReadOne(
            Sp("<p:cNvPr id=\"2\" name=\"First\"/>") + Hologram + Sp("<p:cNvPr id=\"3\" name=\"Second\"/>") + Sp("<p:cNvPr id=\"4\" name=\"Third\"/>"));
        Shape second = reading.Tree.Shapes.Single(static shape => shape.Name == "Second");
        _ = reading.Tree.Shapes.Remove(second);
        reading.Tree.Shapes.Add(second);

        XElement[] written = Shapes(Write(reading));

        string[] order = [.. written.Select(static element => (string?)element.Descendants(XName.Get("cNvPr", P)).FirstOrDefault()?.Attribute("name") ?? element.Name.LocalName)];
        AssertSequence("SR-SHP-008: z-order is the order of the collection.", order, "First", "hologram", "Third", "Second");
    }

    [TestMethod]
    public void Write_RegisteredWritersFillTheirChildrenInSchemaOrder()
    {
        Reading reading = ReadOne(Sp());
        var calls = new List<string>();
        var seams = new ShapeTreeWriteSeams
        {
            ShapePropertiesContent = (services, shape) =>
            {
                calls.Add("spPr content");
                services.Writer.StartElement("a", "prstGeom");
                services.Writer.WriteAttribute("prst", "rect");
                services.Writer.EndElement();
                return true;
            },
        };
        _ = seams
            .RegisterChild(ShapeElementKind.Sp, "txBody", (services, shape) =>
            {
                calls.Add("txBody");
                services.Writer.StartElement("p", "txBody");
                services.Writer.EndElement();
                return true;
            })
            .RegisterChild(ShapeElementKind.Sp, "style", (services, shape) =>
            {
                calls.Add("style");
                return false;
            });

        XElement written = Shapes(Write(reading, seams)).Single();

        AssertSequence("The writers called", calls, "spPr content", "style", "txBody");
        AssertXml(
            Element("<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"S\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:prstGeom prst=\"rect\"/></p:spPr><p:txBody/></p:sp>"),
            written,
            "SR-SHP-003: nvSpPr, spPr, style, txBody");
    }

    [TestMethod]
    public void Write_AChildKeptVerbatimIsWrittenInsteadOfAGeneratedOne()
    {
        const string Shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"A\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr><a:prstGeom prst=\"ellipse\"/></p:spPr><p:style/><p:txBody/></p:sp>";
        Reading reading = Read(Header + Shape, Readers.None);
        bool called = false;
        var seams = new ShapeTreeWriteSeams { ShapePropertiesContent = (services, shape) => called = true };

        XElement written = Shapes(Write(reading, seams)).Single();

        AssertXml(Element(Shape), written, "The kept spPr, style and txBody");
        Assert.IsFalse(called, "A kept p:spPr is not generated.");
    }

    [TestMethod]
    public void Write_AChangedShapeOfAnAlternateContentBlockIsWrittenByTheShapeWriter()
    {
        Reading reading = Read(Alternate, Readers.Full);
        reading.Tree.Shapes.Single(static shape => shape.Name == "Chosen").Name = "Renamed";

        string text = WriteText(reading.Tree, reading.Layout, new ShapeTreeWriter(null, reading.State));
        XElement written = XElement.Parse(text).Descendants(XName.Get("spTree", P)).Single();

        XElement choice = written.Descendants(XName.Get("Choice", Mc)).Single();
        Assert.AreEqual(A16, choice.GetNamespaceOfPrefix("a16")?.NamespaceName, "The prefix that Requires names is declared in the written part: " + text);
        Reading again = Read(Content(written), Readers.Full);
        AssertSequence("The shapes read back", again.Tree.Shapes.Select(static shape => shape.Name), "Before", "Renamed", "After");
    }

    private sealed class FixedFrames(ShapeFrame frame) : IShapeFrameSource
    {
        public ShapeFrame GetFrame(Shape shape)
        {
            return frame;
        }

        public Rect2D GetChildSpace(GroupShape group)
        {
            return frame.Bounds;
        }
    }
}
