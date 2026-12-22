// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.RichText;
using PowerSharp.Tests.Formats.Pptx.Text;

namespace PowerSharp.Tests.RichText.Effective;

/// <summary>Reads and writes the content of a text body with the mappers of the format.</summary>
internal static class TextBodyXml
{
    public static TextBody Read(string content)
    {
        using TextReadHarness harness = new("<a:txBody>" + content + "</a:txBody>");
        TextBody body = TextBodyReader.Read(harness.Context, harness.Reader, NewHost(), out _, harness.Recorder);
        harness.Finish();
        harness.Sink.AssertNone();
        return body;
    }

    public static string Write(TextBody body)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, TextPropertiesWriteHarness.PartName);
        using (var writer = new PptxXmlWriter(stream, scope, TextPropertiesWriteHarness.PartName))
        {
            TextBodyWriter.Plan(emitter, body);
            var namespaces = new NamespaceOrder("a", TextPropertiesWriteHarness.A);
            TextBodyWriter.RegisterNamespaces(namespaces, body);
            emitter.StartRoot(writer, "root", namespaces);
            TextBodyWriter.Write(writer, scope, TextPropertiesWriteHarness.PartName, "a", body, NewHost(), emitter, null);
            writer.EndElement();
            writer.Complete();
        }

        return TextPropertiesWriteHarness.WithoutDeclarations(Encoding.UTF8.GetString(stream.ToArray())).Replace(" />", "/>", StringComparison.Ordinal);
    }

    private static RelationshipHyperlinkHost NewHost()
    {
        return new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(TextReadHarness.PartName)));
    }
}
