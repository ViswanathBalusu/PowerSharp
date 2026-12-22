// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.SmartArt;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

// Definitions written by hand for the tests.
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

    private const string Namespaces = "xmlns:dgm=\"http://schemas.openxmlformats.org/drawingml/2006/diagram\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\" "
        + "xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\" xmlns:x=\"urn:test:x\"";

    public static string Root(string localName, string content, string attributes = "")
    {
        return "<dgm:" + localName + " " + Namespaces + " " + attributes + ">" + content + "</dgm:" + localName + ">";
    }

    public static ColorsDefinition? ReadColors(string xml)
    {
        return Read(xml, ColorsDefinitionReader.Read);
    }

    public static QuickStyleDefinition? ReadQuickStyle(string xml)
    {
        return Read(xml, QuickStyleDefinitionReader.Read);
    }

    public static XElement Write<T>(T definition, Action<PptxXmlWriter, T> write)
    {
        using var output = new MemoryStream();
        using (var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null)))
        using (var writer = new PptxXmlWriter(output, scope, "/ppt/diagrams/definition1.xml"))
        {
            write(writer, definition);
            writer.Complete();
        }

        output.Position = 0;
        return XElement.Load(output);
    }

    // Reads a part of any of the three kinds and writes it again.
    public static XElement RoundTrip(string xml)
    {
        return XElement.Parse(xml).Name.LocalName switch
        {
            "layoutDef" => Write(ReadPart(xml)!, LayoutDefinitionWriter.Write),
            "colorsDef" => Write(ReadColors(xml)!, ColorsDefinitionWriter.Write),
            _ => Write(ReadQuickStyle(xml)!, QuickStyleDefinitionWriter.Write),
        };
    }

    private static T? Read<T>(string xml, Func<PptxReadContext, PptxPartReader, T?> read)
    {
        var context = new PptxReadContext(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using PptxPartReader reader = context.OpenStream(stream, "/ppt/diagrams/definition1.xml");
        return read(context, reader);
    }

    // The children of the root layout node.
    public static LayoutNode ReadRoot(string children)
    {
        return Read("<dgm:layoutNode>" + children + "</dgm:layoutNode>")!.Root;
    }
}
