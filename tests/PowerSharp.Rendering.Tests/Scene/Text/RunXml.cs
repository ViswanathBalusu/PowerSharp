// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>Declares run formatting from the XML that a file would have.</summary>
internal static class RunXml
{
    internal static void Declare(RunProperties properties, string children)
    {
        string xml = "<a:rPr xmlns:a=\"" + PptxNames.DrawingMl + "\">" + children + "</a:rPr>";
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), "run", ownsStream: true);
        Assert.IsTrue(reader.Read());
        _ = RunPropertiesReader.Read(context, reader, properties, HyperlinkTargets.None);
    }
}
