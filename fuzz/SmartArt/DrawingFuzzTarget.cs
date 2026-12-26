// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp.Fuzz.Diagrams;

/// <summary>
/// The reader and the writer of the drawing part (spec 18 section 5.6) and the conversion of a drawing to shapes: the input is the whole part. A part that cannot be read leaves the diagram without a drawing, which the oracle
/// accepts. What is read from a written part writes the same part again.
/// </summary>
internal sealed class DrawingFuzzTarget : IFuzzTarget
{
    /// <summary>The drawing part of the deck of all targets: one shape with a text.</summary>
    public static readonly byte[] Shape = SmartArtFuzz.Drawing(
        "<dsp:sp modelId=\"1\"><dsp:nvSpPr><dsp:cNvPr id=\"0\" name=\"\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:xfrm rot=\"600000\" flipH=\"1\"><a:off x=\"10\" y=\"20\"/><a:ext cx=\"3000\" cy=\"4000\"/></a:xfrm><a:prstGeom prst=\"roundRect\"><a:avLst><a:gd name=\"adj\" fmla=\"val 10000\"/></a:avLst></a:prstGeom></dsp:spPr>"
        + "<dsp:style><a:lnRef idx=\"2\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:lnRef><a:fillRef idx=\"1\"><a:schemeClr val=\"accent1\"/></a:fillRef><a:effectRef idx=\"0\"><a:scrgbClr r=\"0\" g=\"0\" b=\"0\"/></a:effectRef><a:fontRef idx=\"minor\"/></dsp:style>"
        + "<dsp:txBody><a:bodyPr lIns=\"10\" anchor=\"ctr\"/><a:lstStyle/><a:p><a:pPr lvl=\"1\"/><a:r><a:rPr sz=\"1200\"/><a:t>Alpha</a:t></a:r></a:p></dsp:txBody><dsp:txXfrm rot=\"5400000\"><a:off x=\"11\" y=\"21\"/><a:ext cx=\"2000\" cy=\"3000\"/></dsp:txXfrm></dsp:sp>");

    public string Name => "smartart-drawing";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Shape,

        // Groups, which the reader takes apart, with a child space of another size, a custom geometry and an extension.
        SmartArtFuzz.Drawing(
            "<dsp:grpSp><dsp:nvGrpSpPr/><dsp:grpSpPr><a:xfrm rot=\"5400000\" flipV=\"1\"><a:off x=\"100\" y=\"200\"/><a:ext cx=\"200\" cy=\"200\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"100\" cy=\"100\"/></a:xfrm></dsp:grpSpPr>"
            + "<dsp:sp modelId=\"{00000001-0000-0000-0000-000000000000}\"><dsp:nvSpPr><dsp:cNvPr id=\"1\" name=\"N\"/><dsp:cNvSpPr/></dsp:nvSpPr><dsp:spPr><a:xfrm><a:off x=\"10\" y=\"20\"/><a:ext cx=\"30\" cy=\"40\"/></a:xfrm>"
            + "<a:custGeom><a:pathLst><a:path w=\"10\" h=\"10\"><a:moveTo><a:pt x=\"0\" y=\"0\"/></a:moveTo><a:lnTo><a:pt x=\"10\" y=\"10\"/></a:lnTo></a:path></a:pathLst></a:custGeom><a:noFill/><a:ln w=\"9525\"/></dsp:spPr></dsp:sp>"
            + "<dsp:grpSp><dsp:nvGrpSpPr/><dsp:grpSpPr/><dsp:sp modelId=\"3\"><dsp:nvSpPr/><dsp:spPr/></dsp:sp></dsp:grpSp></dsp:grpSp><dsp:extLst><a:ext uri=\"urn:test:x\"/></dsp:extLst>"),
        SmartArtFuzz.Drawing(string.Empty),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. SmartArtFuzz.Tokens,
        "<dsp:sp modelId=\"1\">", "<dsp:grpSp>", "<dsp:grpSpPr>", "<dsp:txXfrm>", "<dsp:txBody><a:bodyPr/><a:p/></dsp:txBody>", "<dsp:style>", "<a:off x=\"-9223372036854775808\" y=\"0\"/>", "<a:ext cx=\"0\" cy=\"0\"/>", "<a:chExt cx=\"0\" cy=\"0\"/>",
        "rot=\"-2147483648\"", "flipH=\"1\"", "<a:prstGeom prst=\"", "<a:blipFill><a:blip r:embed=\"rId1\"/></a:blipFill>", "<a:sp3d/>",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using Presentation presentation = SmartArtFuzz.Open(SmartArtFuzz.DrawingPart, input, scope);
        if (SmartArtFuzz.FrameOf(presentation) is not { } frame)
        {
            return new FuzzRunResult(0, SmartArtFuzz.Opaque);
        }

        if (frame.Diagram.Drawing is not { } drawing)
        {
            return new FuzzRunResult(0, "no-drawing");
        }

        string first = Write(drawing, scope);
        using (Presentation again = SmartArtFuzz.Open(SmartArtFuzz.DrawingPart, Encoding.UTF8.GetBytes(first), scope))
        {
            string? second = SmartArtFuzz.FrameOf(again)?.Diagram.Drawing is { } reread ? Write(reread, scope) : null;
            if (SmartArtFuzz.FindDifference(first, second) is { } difference)
            {
                throw new InvalidOperationException("The written drawing reads as another one" + difference);
            }
        }

        foreach (SmartArtNode node in frame.Diagram.GetAllNodes())
        {
            _ = node.GetDrawingShapes();
        }

        // A shape without a place shows nothing, so that no shape is made of it.
        int count = drawing.Shapes.Count(static shape => shape.Transform is not null);
        GroupShape group = frame.ConvertToShapes(ct: scope.Cancellation);
        return group.Shapes.Count >= count
            ? new FuzzRunResult(count, TextInput.Ok, ZipFuzz.HashOf(first))
            : throw new InvalidOperationException("The group has fewer shapes than the drawing shows.");
    }

    private static string Write(SmartArtDrawing drawing, OperationScope scope)
    {
        return SmartArtFuzz.Write(scope, writer => DrawingPartWriter.Write(writer, drawing, [], CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance));
    }
}
