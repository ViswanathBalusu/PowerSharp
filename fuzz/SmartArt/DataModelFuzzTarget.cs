// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;

namespace PowerSharp.Fuzz.Diagrams;

/// <summary>
/// The reader, the repair, the builder and the writer of the data part of a diagram (spec 18 sections 5.2, 6.3 and 8.2): the input is the whole part. A part that cannot be read leaves an opaque frame, which the oracle accepts.
/// One that can keeps the invariants I1 to I9, also after its presentation points are built and a node was added and removed, and what is read from the written part writes the same part again.
/// </summary>
internal sealed class DataModelFuzzTarget : IFuzzTarget
{
    /// <summary>The data part of the deck of all targets: A with the assistant B and the child C, and D.</summary>
    public static readonly byte[] Tree = SmartArtFuzz.Data(
        "<dgm:pt modelId=\"0\" type=\"doc\"/>" + SmartArtFuzz.Point(1, "Alpha beta gamma") + SmartArtFuzz.Point(2, "Assistant", "asst") + SmartArtFuzz.Point(3, "Child") + SmartArtFuzz.Point(4, "Delta"),
        SmartArtFuzz.Connection(0, 1, 0) + SmartArtFuzz.Connection(1, 2, 0) + SmartArtFuzz.Connection(1, 3, 1) + SmartArtFuzz.Connection(0, 4, 1));

    public string Name => "smartart-data";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Tree,

        // Presentation points with the properties that a user can set.
        SmartArtFuzz.Data(
            "<dgm:pt modelId=\"0\" type=\"doc\"><dgm:prSet loTypeId=\"urn:test:fuzz\" loCatId=\"list\" qsTypeId=\"q\" csTypeId=\"c\" phldr=\"1\"/><dgm:spPr/></dgm:pt>" + SmartArtFuzz.Point(1, "A", more: "<dgm:prSet phldrT=\"[Text]\"/><dgm:spPr/>")
                + "<dgm:pt modelId=\"10\" type=\"pres\"><dgm:prSet presAssocID=\"0\" presName=\"row\" presStyleCnt=\"0\"><dgm:presLayoutVars><dgm:dir val=\"rev\"/><dgm:chMax val=\"7\"/><dgm:hierBranch val=\"l\"/></dgm:presLayoutVars></dgm:prSet><dgm:spPr/></dgm:pt>"
                + "<dgm:pt modelId=\"11\" type=\"pres\"><dgm:prSet presAssocID=\"1\" presName=\"item\" presStyleLbl=\"node1\" presStyleIdx=\"0\" presStyleCnt=\"1\" custAng=\"600000\" custFlipHor=\"1\" custScaleX=\"150000\" custT=\"1\" custLinFactNeighborX=\"-5000\" custRadScaleRad=\"90000\"/>"
                + "<dgm:spPr><a:prstGeom prst=\"ellipse\"><a:avLst/></a:prstGeom><a:solidFill><a:srgbClr val=\"FF0000\"/></a:solidFill></dgm:spPr></dgm:pt>",
            SmartArtFuzz.Connection(0, 1, 0) + "<dgm:cxn modelId=\"20\" type=\"presOf\" srcId=\"0\" destId=\"10\" srcOrd=\"0\" destOrd=\"0\" presId=\"urn:test:fuzz\"/><dgm:cxn modelId=\"21\" type=\"presOf\" srcId=\"1\" destId=\"11\" srcOrd=\"0\" destOrd=\"0\"/>"
                + "<dgm:cxn modelId=\"22\" type=\"presParOf\" srcId=\"10\" destId=\"11\" srcOrd=\"0\" destOrd=\"0\"/>",
            "<dgm:bg><a:solidFill><a:schemeClr val=\"accent1\"/></a:solidFill></dgm:bg><dgm:whole><a:ln w=\"9525\"/></dgm:whole>"),

        // What the repair has to do: two documents, a cycle, a node without a parent and one with two, a duplicate ID and gaps in the order.
        SmartArtFuzz.Data(
            "<dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"9\" type=\"doc\"/>" + SmartArtFuzz.Point(1, "A") + SmartArtFuzz.Point(2, "B") + SmartArtFuzz.Point(3, "C") + SmartArtFuzz.Point(4, "D") + SmartArtFuzz.Point(4, "E"),
            SmartArtFuzz.Connection(1, 2, 3) + SmartArtFuzz.Connection(2, 1, 0) + SmartArtFuzz.Connection(0, 4, 7) + SmartArtFuzz.Connection(3, 4, 2) + SmartArtFuzz.Connection(0, 77, 0)),
        SmartArtFuzz.Data(string.Empty, string.Empty),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. SmartArtFuzz.Tokens,
        "<dgm:pt modelId=\"1\"/>", "<dgm:cxn modelId=\"9\" srcId=\"1\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/>", "type=\"doc\"", "type=\"asst\"", "type=\"pres\"", "type=\"parTrans\"", "type=\"presOf\"", "type=\"presParOf\"", "srcId=\"1\"", "destId=\"0\"",
        "srcOrd=\"4294967295\"", "cxnId=\"301\"", "presAssocID=\"1\"", "presName=\"item\"", "<dgm:presLayoutVars>", "<dgm:chPref val=\"-1\"/>", "<dgm:orgChart val=\"1\"/>", "custScaleX=\"-2147483648\"", "<dgm:t><a:bodyPr/><a:p/></dgm:t>",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using Presentation presentation = SmartArtFuzz.Open(SmartArtFuzz.DataPart, input, scope);
        if (SmartArtFuzz.FrameOf(presentation)?.Diagram is not { } diagram)
        {
            return new FuzzRunResult(0, SmartArtFuzz.Opaque);
        }

        Check(diagram, "the load", isBuilt: false);
        string first = Write(diagram, scope);
        using (Presentation again = SmartArtFuzz.Open(SmartArtFuzz.DataPart, Encoding.UTF8.GetBytes(first), scope))
        {
            string? second = SmartArtFuzz.FrameOf(again)?.Diagram is { } reread ? Write(reread, scope) : null;
            if (SmartArtFuzz.FindDifference(first, second) is { } difference)
            {
                throw new InvalidOperationException("The written data part reads as another one" + difference);
            }
        }

        int nodes = diagram.GetAllNodes().Count;
        bool isBuilt = diagram.RebuildPresentation(cancellationToken: scope.Cancellation);
        Check(diagram, "the build", isBuilt);
        _ = diagram.GetAccessibleSummary();
        foreach (SmartArtNode node in diagram.GetAllNodes())
        {
            _ = node.IsHidden;
            _ = node.Format.Shapes.Count;
        }

        SmartArtNode added = diagram.AddNode("new");
        Check(diagram, "the added node", isBuilt);
        added.Remove();
        if (diagram.Nodes.Count > 0)
        {
            diagram.Nodes[0].Remove(NodeRemoval.PromoteChildren);
        }

        Check(diagram, "the removed nodes", isBuilt);
        return new FuzzRunResult(nodes, isBuilt ? TextInput.Ok : "not-built", ZipFuzz.HashOf(first + Write(diagram, scope)));
    }

    // The repairs of a load leave the presentation points as they are (spec 18 section 8.2): the build puts them in order.
    private static void Check(SmartArtDiagram diagram, string step, bool isBuilt)
    {
        SmartArtViolation[] violations = [.. SmartArtInvariants.Check(diagram).Where(violation => isBuilt || violation.Invariant != SmartArtInvariant.PresentationTree)];
        if (violations.Length > 0)
        {
            throw new InvalidOperationException("The diagram is not valid after " + step + ": " + string.Join("; ", violations.Select(static violation => violation.ToString())));
        }
    }

    private static string Write(SmartArtDiagram diagram, OperationScope scope)
    {
        return SmartArtFuzz.Write(scope, writer => DataModelWriter.Write(writer, diagram.Data, CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance, diagram.Data.DrawingLink));
    }
}
