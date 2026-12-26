// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;

namespace PowerSharp.Fuzz.Diagrams;

/// <summary>
/// The readers and writers of the layout, colors and quick-style definitions (spec 18 sections 5.3 to 5.5) and the validator of layouts: the input is the whole part of any of the three kinds. What is read from a written part
/// writes the same part again.
/// </summary>
internal sealed class DefinitionFuzzTarget : IFuzzTarget
{
    private static readonly (string Kind, Func<byte[], OperationScope, string?> Rewrite)[] s_kinds =
    [
        ("layoutDef", static (part, scope) =>
        {
            if (Read(part, scope, LayoutDefinitionReader.Read) is not { } layout)
            {
                return null;
            }

            _ = layout.Validate();
            return SmartArtFuzz.Write(scope, writer => LayoutDefinitionWriter.Write(writer, layout));
        }),
        ("colorsDef", static (part, scope) => Read(part, scope, ColorsDefinitionReader.Read) is { } colors ? SmartArtFuzz.Write(scope, writer => ColorsDefinitionWriter.Write(writer, colors)) : null),
        ("styleDef", static (part, scope) => Read(part, scope, QuickStyleDefinitionReader.Read) is { } style ? SmartArtFuzz.Write(scope, writer => QuickStyleDefinitionWriter.Write(writer, style)) : null),
    ];

    public string Name => "smartart-definition";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Xml;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        .. EngineFuzzTarget.Layouts,
        SmartArtFuzz.Definition(
            "layoutDef",
            "<dgm:title lang=\"en-US\" val=\"T\"/><dgm:title lang=\"de-DE\" val=\"U\"/><dgm:desc val=\"D\"/><dgm:catLst><dgm:cat type=\"list\" pri=\"400\"/></dgm:catLst><dgm:sampData useDef=\"1\"><dgm:dataModel><dgm:ptLst/></dgm:dataModel></dgm:sampData>"
                + "<dgm:styleData><dgm:dataModel><dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"1\"/></dgm:ptLst><dgm:cxnLst><dgm:cxn modelId=\"2\" srcId=\"0\" destId=\"1\" srcOrd=\"0\" destOrd=\"0\"/></dgm:cxnLst></dgm:dataModel></dgm:styleData>"
                + "<dgm:layoutNode name=\"root\" chOrder=\"t\" moveWith=\"root\"><dgm:unknown x=\"1\"/><dgm:alg type=\"nothing\"><dgm:param type=\"nothing\" val=\"1\"/></dgm:alg></dgm:layoutNode><dgm:extLst><a:ext uri=\"urn:test:x\"><x xmlns=\"urn:test:x\"/></a:ext></dgm:extLst>",
            "uniqueId=\"urn:test:fuzz\" minVer=\"12.0\" defStyle=\"s\""),
        SmartArtFuzz.Definition(
            "colorsDef",
            "<dgm:title val=\"\"/><dgm:desc val=\"\"/><dgm:catLst><dgm:cat type=\"accent1\" pri=\"11200\"/></dgm:catLst><dgm:styleLbl name=\"node1\"><dgm:fillClrLst meth=\"repeat\" hueDir=\"ccw\"><a:schemeClr val=\"accent1\"><a:tint val=\"50000\"/></a:schemeClr><a:srgbClr val=\"FF0000\"/></dgm:fillClrLst>"
                + "<dgm:linClrLst meth=\"cycle\"><a:sysClr val=\"window\" lastClr=\"FFFFFF\"/></dgm:linClrLst><dgm:effectClrLst/><dgm:txLinClrLst/><dgm:txFillClrLst meth=\"span\"><a:prstClr val=\"black\"/></dgm:txFillClrLst><dgm:txEffectClrLst/></dgm:styleLbl><dgm:styleLbl name=\"sibTrans2D1\"/>"),
        SmartArtFuzz.Definition(
            "styleDef",
            "<dgm:title val=\"\"/><dgm:catLst><dgm:cat type=\"simple\" pri=\"10100\"/></dgm:catLst><dgm:scene3d><a:camera prst=\"orthographicFront\"/><a:lightRig rig=\"threePt\" dir=\"t\"/></dgm:scene3d><dgm:styleLbl name=\"node1\">"
                + "<dgm:scene3d><a:camera prst=\"perspectiveRelaxed\" fov=\"600000\"><a:rot lat=\"1\" lon=\"2\" rev=\"3\"/></a:camera><a:lightRig rig=\"flat\" dir=\"t\"/></dgm:scene3d><dgm:sp3d z=\"10\" extrusionH=\"20\" prstMaterial=\"plastic\"><a:bevelT w=\"1\" h=\"2\" prst=\"circle\"/></dgm:sp3d>"
                + "<dgm:txPr><a:flatTx z=\"5\"/></dgm:txPr><dgm:style><a:lnRef idx=\"2\"><a:schemeClr val=\"accent1\"/></a:lnRef><a:fillRef idx=\"1\"/><a:effectRef idx=\"0\"/><a:fontRef idx=\"minor\"><a:schemeClr val=\"lt1\"/></a:fontRef></dgm:style></dgm:styleLbl>"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. SmartArtFuzz.Tokens, .. EngineFuzzTarget.LayoutTokens,
        "<dgm:sampData useDef=\"1\"/>", "<dgm:clrData>", "<dgm:styleLbl name=\"node1\">", "<dgm:fillClrLst meth=\"span\">", "hueDir=\"cw\"", "<dgm:txPr>", "<dgm:sp3d>", "<dgm:title lang=\"\" val=\"\"/>", "pri=\"4294967295\"",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] part = input.ToArray();
        foreach ((string kind, Func<byte[], OperationScope, string?> rewrite) in s_kinds)
        {
            string? first;
            try
            {
                first = rewrite(part, scope);
            }
            catch (XmlException)
            {
                return new FuzzRunResult(0, "xml-error");
            }

            if (first is null)
            {
                continue;
            }

            string? difference = SmartArtFuzz.FindDifference(first, rewrite(Encoding.UTF8.GetBytes(first), scope));
            return difference is null
                ? new FuzzRunResult(first.Count(static character => character == '<'), kind, ZipFuzz.HashOf(first))
                : throw new InvalidOperationException("The written definition reads as another one" + difference);
        }

        return new FuzzRunResult(0, "unreadable");
    }

    private static T? Read<T>(byte[] part, OperationScope scope, Func<PptxReadContext, PptxPartReader, T?> read)
        where T : class
    {
        var context = new PptxReadContext(scope);
        using var stream = new MemoryStream(part, writable: false);
        using PptxPartReader reader = context.OpenStream(stream, "/ppt/diagrams/definition1.xml");
        return read(context, reader);
    }
}
