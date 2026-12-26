// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Operations;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Fuzz.Diagrams;

/// <summary>
/// The builder and the layout engine (spec 18 sections 6.3 to 6.8): the input is the layout definition of a diagram with two nodes, an assistant and a child. Whatever the definition says, the layout ends within the limits, and
/// every shape has a place that a file can hold. The trace of the engine is made too.
/// </summary>
internal sealed class EngineFuzzTarget : IFuzzTarget
{
    // A coordinate that a file can hold (ST_Coordinate).
    private const long LargestCoordinate = 27_273_042_316_900;

    private const string Text = "<dgm:alg type=\"tx\"/><dgm:shape type=\"rect\"><dgm:adjLst/></dgm:shape>";
    private const string Fonts = "<dgm:ruleLst><dgm:rule type=\"primFontSz\" val=\"5\" fact=\"NaN\" max=\"NaN\"/><dgm:rule type=\"h\" val=\"INF\" fact=\"NaN\" max=\"NaN\"/></dgm:ruleLst>";

    private static readonly FontProvider s_fonts = FontProvider.Create(new FontOptions { Sources = new FontSources { IncludeSystemFonts = false, MemoryFonts = [FontFuzzFonts.Full] } });

    /// <summary>The layouts that this target and the one of the definitions start with; together they use every algorithm.</summary>
    public static readonly IReadOnlyList<ReadOnlyMemory<byte>> Layouts =
    [
        // A row with arrows between its texts.
        Layout(
            "<dgm:varLst><dgm:dir/><dgm:resizeHandles val=\"exact\"/></dgm:varLst><dgm:choose name=\"c\"><dgm:if name=\"i\" func=\"var\" arg=\"dir\" op=\"equ\" val=\"norm\"><dgm:alg type=\"lin\"/></dgm:if><dgm:else name=\"e\"><dgm:alg type=\"lin\"><dgm:param type=\"linDir\" val=\"fromR\"/></dgm:alg></dgm:else></dgm:choose>"
            + "<dgm:constrLst><dgm:constr type=\"w\" for=\"ch\" forName=\"step\" refType=\"w\"/><dgm:constr type=\"h\" for=\"ch\" forName=\"step\" op=\"equ\"/><dgm:constr type=\"w\" for=\"ch\" ptType=\"sibTrans\" refType=\"w\" refFor=\"ch\" refForName=\"step\" fact=\"0.4\"/><dgm:constr type=\"primFontSz\" for=\"des\" ptType=\"node\" op=\"equ\" val=\"65\"/></dgm:constrLst>"
            + "<dgm:forEach name=\"f\" axis=\"ch\" ptType=\"node\"><dgm:layoutNode name=\"step\" styleLbl=\"node1\">" + Text + "<dgm:presOf axis=\"desOrSelf\" ptType=\"node\"/><dgm:constrLst><dgm:constr type=\"h\" refType=\"w\" fact=\"0.6\"/><dgm:constr type=\"lMarg\" refType=\"primFontSz\" fact=\"0.3\"/></dgm:constrLst>" + Fonts + "</dgm:layoutNode>"
            + "<dgm:forEach axis=\"followSib\" ptType=\"sibTrans\" cnt=\"1\"><dgm:layoutNode name=\"arrow\"><dgm:alg type=\"conn\"><dgm:param type=\"begPts\" val=\"auto\"/><dgm:param type=\"endPts\" val=\"auto\"/></dgm:alg><dgm:shape type=\"conn\"/><dgm:presOf axis=\"self\"/><dgm:constrLst><dgm:constr type=\"connDist\"/><dgm:constr type=\"begPad\" refType=\"connDist\" fact=\"0.2\"/></dgm:constrLst></dgm:layoutNode></dgm:forEach></dgm:forEach>"),

        // A snake with spaces.
        Layout(
            "<dgm:alg type=\"snake\"><dgm:param type=\"grDir\" val=\"tL\"/><dgm:param type=\"flowDir\" val=\"row\"/><dgm:param type=\"contDir\" val=\"revDir\"/><dgm:param type=\"off\" val=\"ctr\"/></dgm:alg><dgm:constrLst><dgm:constr type=\"w\" for=\"ch\" forName=\"n\" refType=\"w\"/><dgm:constr type=\"h\" for=\"ch\" forName=\"n\" refType=\"w\" refFor=\"ch\" refForName=\"n\" fact=\"0.6\"/>"
            + "<dgm:constr type=\"sp\" refType=\"w\" fact=\"0.1\"/></dgm:constrLst><dgm:forEach axis=\"ch\" ptType=\"node\"><dgm:layoutNode name=\"n\">" + Text + "<dgm:presOf axis=\"desOrSelf\"/>" + Fonts + "</dgm:layoutNode><dgm:layoutNode name=\"s\"><dgm:alg type=\"sp\"/></dgm:layoutNode></dgm:forEach>"),

        // An organization chart, whose levels refer to one iteration.
        Layout(
            "<dgm:varLst><dgm:orgChart val=\"1\"/><dgm:chPref val=\"1\"/><dgm:hierBranch val=\"init\"/></dgm:varLst><dgm:alg type=\"hierChild\"><dgm:param type=\"linDir\" val=\"fromL\"/></dgm:alg><dgm:constrLst><dgm:constr type=\"w\" for=\"des\" forName=\"t\" refType=\"w\" fact=\"0.3\"/><dgm:constr type=\"h\" for=\"des\" forName=\"t\" refType=\"w\" refFor=\"des\" refForName=\"t\" fact=\"0.5\"/>"
            + "<dgm:constr type=\"sibSp\" refType=\"w\" fact=\"0.05\"/><dgm:constr type=\"sp\" for=\"des\" op=\"equ\" val=\"5\"/></dgm:constrLst><dgm:forEach name=\"level\" axis=\"ch\" ptType=\"node asst\"><dgm:layoutNode name=\"r\"><dgm:alg type=\"hierRoot\"><dgm:param type=\"hierAlign\" val=\"tL\"/></dgm:alg><dgm:layoutNode name=\"t\">" + Text + "<dgm:presOf axis=\"self\"/></dgm:layoutNode>"
            + "<dgm:layoutNode name=\"c\"><dgm:alg type=\"hierChild\"><dgm:param type=\"chAlign\" val=\"l\"/><dgm:param type=\"linDir\" val=\"fromT\"/></dgm:alg><dgm:forEach axis=\"ch\" ptType=\"parTrans\"><dgm:layoutNode name=\"l\"><dgm:alg type=\"conn\"><dgm:param type=\"dim\" val=\"1D\"/><dgm:param type=\"connRout\" val=\"bend\"/><dgm:param type=\"srcNode\" val=\"t\"/><dgm:param type=\"dstNode\" val=\"t\"/></dgm:alg><dgm:shape type=\"conn\"/><dgm:presOf axis=\"self\"/></dgm:layoutNode></dgm:forEach><dgm:forEach ref=\"level\"/></dgm:layoutNode></dgm:layoutNode></dgm:forEach>"),

        // A cycle with a center, and a pyramid.
        Layout(
            "<dgm:alg type=\"cycle\"><dgm:param type=\"stAng\" val=\"-90\"/><dgm:param type=\"spanAng\" val=\"360\"/><dgm:param type=\"ctrShpMap\" val=\"fNode\"/></dgm:alg><dgm:constrLst><dgm:constr type=\"diam\" refType=\"w\"/><dgm:constr type=\"w\" for=\"ch\" ptType=\"node\" refType=\"w\" fact=\"0.3\"/><dgm:constr type=\"sibSp\" refType=\"w\" refFor=\"ch\" refPtType=\"node\" op=\"gte\" fact=\"0.1\"/></dgm:constrLst>"
            + "<dgm:forEach axis=\"des\" ptType=\"node\" st=\"1\" cnt=\"0\" step=\"1\"><dgm:layoutNode name=\"n\">" + Text + "<dgm:presOf axis=\"self\"/></dgm:layoutNode></dgm:forEach>"),
        Layout(
            "<dgm:alg type=\"pyra\"><dgm:param type=\"linDir\" val=\"fromB\"/><dgm:param type=\"txDir\" val=\"fromT\"/><dgm:param type=\"pyraAcctPos\" val=\"aft\"/><dgm:param type=\"pyraAcctTxMar\" val=\"step\"/><dgm:param type=\"pyraAcctBkgdNode\" val=\"b\"/><dgm:param type=\"pyraLvlNode\" val=\"v\"/></dgm:alg><dgm:constrLst><dgm:constr type=\"pyraAcctRatio\" val=\"0.3\"/></dgm:constrLst>"
            + "<dgm:forEach axis=\"ch\" ptType=\"node\"><dgm:layoutNode name=\"g\"><dgm:alg type=\"composite\"/><dgm:layoutNode name=\"b\" styleLbl=\"bgAcc1\"><dgm:alg type=\"sp\"/><dgm:shape type=\"nonIsoscelesTrapezoid\"/><dgm:presOf axis=\"des\" ptType=\"node\"/></dgm:layoutNode><dgm:layoutNode name=\"v\"><dgm:alg type=\"tx\"/><dgm:shape type=\"trapezoid\" rot=\"180\"/><dgm:presOf axis=\"self\"/></dgm:layoutNode></dgm:layoutNode></dgm:forEach>"),

        // Places by edges and centers, a constraint cycle, and the functions of the conditions.
        Layout(
            "<dgm:alg type=\"composite\"><dgm:param type=\"ar\" val=\"1.5\"/><dgm:param type=\"vertAlign\" val=\"mid\"/></dgm:alg><dgm:choose><dgm:if axis=\"ch\" ptType=\"node\" func=\"cnt\" op=\"gte\" val=\"2\"><dgm:constrLst><dgm:constr type=\"l\" for=\"ch\" forName=\"a\"/><dgm:constr type=\"ctrY\" for=\"ch\" forName=\"a\" refType=\"h\" fact=\"0.5\"/><dgm:constr type=\"w\" for=\"ch\" forName=\"a\" refType=\"h\" refFor=\"ch\" refForName=\"b\"/>"
            + "<dgm:constr type=\"h\" for=\"ch\" forName=\"b\" refType=\"w\" refFor=\"ch\" refForName=\"a\"/><dgm:constr type=\"r\" for=\"ch\" forName=\"b\" refType=\"w\"/><dgm:constr type=\"userA\" val=\"3\"/></dgm:constrLst></dgm:if><dgm:if func=\"maxDepth\" axis=\"des\" op=\"lt\" val=\"3\"/><dgm:else/></dgm:choose>"
            + "<dgm:layoutNode name=\"a\">" + Text + "<dgm:presOf axis=\"ch\" ptType=\"node\" st=\"1\" cnt=\"1\"/></dgm:layoutNode><dgm:layoutNode name=\"b\" styleLbl=\"node1\"><dgm:alg type=\"tx\"><dgm:param type=\"stBulletLvl\" val=\"1\"/><dgm:param type=\"parTxLTRAlign\" val=\"r\"/></dgm:alg><dgm:shape type=\"ellipse\" zOrderOff=\"-1\" blipPhldr=\"1\"/><dgm:presOf axis=\"ch des\" ptType=\"node node\" st=\"2 1\" cnt=\"1 0\"/>" + Fonts + "</dgm:layoutNode>"),
    ];

    /// <summary>The tokens of a layout definition.</summary>
    public static readonly IReadOnlyList<string> LayoutTokens =
    [
        "<dgm:layoutNode name=\"n\">", "<dgm:forEach axis=\"ch\">", "<dgm:forEach ref=\"level\"/>", "<dgm:choose>", "<dgm:if func=\"cnt\" op=\"gt\" val=\"0\">", "<dgm:else>", "<dgm:presOf axis=\"desOrSelf\"/>", "<dgm:alg type=\"", "<dgm:param type=\"", "<dgm:shape type=\"conn\"/>",
        "<dgm:constr type=\"w\" refType=\"h\"/>", "<dgm:constr type=\"h\" refType=\"w\" fact=\"1E300\"/>", "<dgm:rule type=\"h\" val=\"INF\"/>", "<dgm:rule type=\"primFontSz\" val=\"5\"/>", "axis=\"root des\"", "axis=\"ancst\"", "axis=\"precedSib\"", "ptType=\"nonNorm\"", "ptType=\"norm\"",
        "func=\"revPos\"", "func=\"posEven\"", "func=\"var\" arg=\"orgChart\"", "hideLastTrans=\"0 1\"", "step=\"-1\"", "st=\"-1\"", "cnt=\"0\"", "fact=\"-1\"", "fact=\"NaN\"", "op=\"equ\"", "op=\"lte\"", "for=\"des\"", "refFor=\"ch\"",
        "\"composite\"", "\"conn\"", "\"cycle\"", "\"hierChild\"", "\"hierRoot\"", "\"pyra\"", "\"lin\"", "\"sp\"", "\"tx\"", "\"snake\"", "\"diam\"", "\"sibSp\"", "\"connDist\"", "\"wArH\"", "\"bkpt\"", "\"horzAlign\"", "\"fallback\"",
    ];

    public string Name => "smartart-engine";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => Layouts;

    public IReadOnlyList<string> Dictionary { get; } = [.. SmartArtFuzz.Tokens, .. LayoutTokens];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using Presentation presentation = SmartArtFuzz.Open(SmartArtFuzz.LayoutPart, input, scope);
        if (SmartArtFuzz.FrameOf(presentation) is not { } frame)
        {
            return new FuzzRunResult(0, SmartArtFuzz.Opaque);
        }

        SmartArtLayoutResult result = new SmartArtLayoutService(s_fonts).Layout(frame, new SmartArtLayoutRequest { Trace = true }, scope.Cancellation);
        foreach (SmartArtDrawingShape shape in result.Drawing.Shapes)
        {
            Check(shape.Transform);
            Check(shape.TextTransform);
        }

        var digest = new StringBuilder();
        foreach (Diagnostic diagnostic in result.Diagnostics)
        {
            _ = digest.Append(diagnostic.Code).Append(' ');
        }

        foreach (SmartArtTraceEntry entry in result.Trace!.Entries)
        {
            _ = digest.Append(entry.ElementPath).Append(entry.Detail).Append('\n');
        }

        _ = digest.Append(SmartArtFuzz.Write(scope, writer => DrawingPartWriter.Write(writer, result.Drawing, [], CanonicalNodeWriter.ImageHost.Instance, TextBodyWriter.CanonicalHyperlinkHost.Instance)));
        string outcome = result.Diagnostics.Count == 0 ? TextInput.Ok : string.Join('-', result.Diagnostics.Select(static diagnostic => diagnostic.Code.ToString()).Distinct().Order(StringComparer.Ordinal));
        return new FuzzRunResult(result.Drawing.Shapes.Count, outcome, ZipFuzz.HashOf(digest.ToString()));
    }

    private static void Check(DeclaredTransform? transform)
    {
        if (transform is null)
        {
            return;
        }

        foreach (Length value in (Length[])[transform.Offset?.X ?? default, transform.Offset?.Y ?? default, transform.Extent?.Width ?? default, transform.Extent?.Height ?? default])
        {
            if (Math.Abs(value.Emu) > LargestCoordinate)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"A shape is at {value.Emu} EMU, which no file can hold."));
            }
        }

        if (transform.Extent is { } size && (size.Width.Emu < 0 || size.Height.Emu < 0))
        {
            throw new InvalidOperationException("A shape has a negative size.");
        }
    }

    private static ReadOnlyMemory<byte> Layout(string content)
    {
        return SmartArtFuzz.Definition("layoutDef", "<dgm:layoutNode name=\"root\">" + content + "</dgm:layoutNode>");
    }
}
