// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The readers and writers of the fill, line, effects, image effects and 3D of shapes (T10.21.04, TR-FMT-015): the input is the content of a <c>p:spPr</c> after its transform, which the target puts in one
/// shape of a slide part and reads through the shape tree with the readers of the formatting. What it read is written, read again and written: the written part must be XML that the safe reader accepts and the
/// second write must be the first. A part that is not XML, or exceeds a limit, ends the run the way the API ends it; anything else is a finding.
/// </summary>
internal sealed class FormattingTarget : IFuzzTarget
{
    private const string Color = "<a:srgbClr val=\"FF0000\"/>";
    private const string Gradient = "<a:gradFill rotWithShape=\"1\" flip=\"xy\"><a:gsLst><a:gs pos=\"0\">" + Color + "</a:gs><a:gs pos=\"100000\"><a:schemeClr val=\"accent1\"><a:lumMod val=\"75000\"/></a:schemeClr></a:gs></a:gsLst><a:lin ang=\"5400000\" scaled=\"1\"/></a:gradFill>";

    /// <inheritdoc />
    public string Name => "formatting";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } = TextInput.Seeds(
        "<a:noFill/>",
        "<a:solidFill><a:scrgbClr r=\"50000\" g=\"0\" b=\"100000\"/></a:solidFill><a:ln w=\"12700\" cap=\"rnd\" cmpd=\"dbl\" algn=\"in\"><a:solidFill>" + Color + "</a:solidFill><a:prstDash val=\"lgDashDot\"/><a:round/><a:headEnd type=\"arrow\" w=\"lg\" len=\"sm\"/><a:tailEnd type=\"oval\"/></a:ln>",
        Gradient + "<a:ln><a:custDash><a:ds d=\"300000\" sp=\"100000\"/><a:ds d=\"0\" sp=\"0\"/></a:custDash><a:miter lim=\"800000\"/></a:ln>",
        "<a:pattFill prst=\"dkHorz\"><a:fgClr>" + Color + "</a:fgClr><a:bgClr>" + Color + "</a:bgClr></a:pattFill><a:effectLst><a:blur rad=\"1\" grow=\"0\"/><a:glow rad=\"101600\">" + Color + "</a:glow><a:outerShdw blurRad=\"50800\" dist=\"38100\" dir=\"2700000\" algn=\"tl\" rotWithShape=\"0\">" + Color + "</a:outerShdw><a:reflection stA=\"50000\" endPos=\"35000\"/><a:softEdge rad=\"12700\"/></a:effectLst>",
        "<a:blipFill dpi=\"0\" rotWithShape=\"1\"><a:blip r:embed=\"rId2\" cstate=\"print\"><a:alphaModFix amt=\"50000\"/><a:grayscl/><a:biLevel thresh=\"50000\"/><a:duotone>" + Color + Color + "</a:duotone><a:lum bright=\"10000\" contrast=\"-10000\"/><a:alphaMod><a:cont type=\"tree\"><a:alphaBiLevel thresh=\"1\"/></a:cont></a:alphaMod></a:blip><a:srcRect l=\"1000\"/><a:tile tx=\"0\" ty=\"0\" sx=\"100000\" sy=\"100000\" flip=\"x\" algn=\"ctr\"/></a:blipFill>",
        "<a:grpFill/><a:effectDag type=\"sib\" name=\"root\"><a:cont type=\"tree\"><a:effect ref=\"fill\"/><a:blend blend=\"mult\"><a:cont/></a:blend></a:cont><a:fillOverlay blend=\"over\">" + Gradient + "</a:fillOverlay></a:effectDag>",
        "<a:scene3d><a:camera prst=\"perspectiveFront\" fov=\"2700000\" zoom=\"100000\"><a:rot lat=\"0\" lon=\"0\" rev=\"0\"/></a:camera><a:lightRig rig=\"threePt\" dir=\"t\"/><a:backdrop><a:anchor x=\"0\" y=\"0\" z=\"0\"/><a:norm dx=\"0\" dy=\"0\" dz=\"1\"/><a:up dx=\"0\" dy=\"1\" dz=\"0\"/></a:backdrop></a:scene3d><a:sp3d z=\"1\" extrusionH=\"76200\" contourW=\"12700\" prstMaterial=\"matte\"><a:bevelT w=\"63500\" h=\"25400\" prst=\"circle\"/><a:extrusionClr>" + Color + "</a:extrusionClr></a:sp3d>");

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
    [
        "<a:noFill/>", "<a:solidFill>", "</a:solidFill>", "<a:gradFill>", "</a:gradFill>", "<a:gsLst>", "<a:gs pos=\"", "<a:pattFill prst=\"", "<a:blipFill>", "<a:blip r:embed=\"rId2\">", "<a:grpFill/>", "<a:ln>", "</a:ln>",
        "<a:custDash>", "<a:ds d=\"1\" sp=\"1\"/>", "<a:effectLst>", "</a:effectLst>", "<a:effectDag>", "<a:cont>", "</a:cont>", "<a:scene3d>", "<a:sp3d>", "<a:srgbClr val=\"000000\"/>", "<a:scrgbClr r=\"", "NaN", "INF",
        "val=\"-1\"", "rad=\"9223372036854775807\"", "pos=\"2147483648\"", "w=\"-1\"", "dir=\"21600000\"", "amt=\"1.5\"", "prst=\"x\"", "<a:extLst>", "<mc:AlternateContent>", "<mc:Choice Requires=\"a14\">", "</mc:Choice>", "<x:unknown>",
    ];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] part = ShapeTreeFuzz.WrapShapeProperties(input);
        try
        {
            if (ShapeTreeFuzz.Read(scope, part, formatting: true) is not { } first)
            {
                return new FuzzRunResult(0, "no-tree");
            }

            byte[] written = ShapeTreeFuzz.Write(scope, first, formatting: true);
            FuzzShapeTreeReading second = ShapeTreeFuzz.Read(scope, written, formatting: true)
                ?? throw new InvalidOperationException("The written part has no shape tree: " + ShapeTreeFuzz.Show(written));
            byte[] again = ShapeTreeFuzz.Write(scope, second, formatting: true);
            if (ShapeTreeFuzz.Canonical(written) != ShapeTreeFuzz.Canonical(again))
            {
                throw new InvalidOperationException("The second write differs from the first: " + ShapeTreeFuzz.Show(written) + " / " + ShapeTreeFuzz.Show(again));
            }

            return new FuzzRunResult(written.Length, "read");
        }
        catch (XmlException)
        {
            return new FuzzRunResult(0, "xml-error");
        }
    }
}
