// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

// Layout definitions written by hand for the tests.
internal static class DefinitionXml
{
    public static LayoutDefinition? Read(string content, string rootAttributes = "")
    {
        return ReadPart(
            "<dgm:layoutDef xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" "
            + "xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
            + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" " + rootAttributes + ">" + content + "</dgm:layoutDef>");
    }

    public static LayoutDefinition? ReadPart(string xml)
    {
        var context = new PptxReadContext(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using PptxPartReader reader = context.OpenStream(stream, "/ppt/diagrams/layout1.xml");
        return LayoutDefinitionReader.Read(context, reader);
    }

    // The children of the root layout node.
    public static LayoutNode ReadRoot(string children)
    {
        return Read("<dgm:layoutNode>" + children + "</dgm:layoutNode>")!.Root;
    }
}
