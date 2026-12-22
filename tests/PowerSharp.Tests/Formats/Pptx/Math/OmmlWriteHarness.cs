// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Omml;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Formats.Pptx.Text;

namespace PowerSharp.Tests.Formats.Pptx.Omml;

/// <summary>Writes math through <see cref="MathWriter"/> and gives the text back without namespace declarations, with empty elements in the short form of the fixtures.</summary>
internal static class OmmlWriteHarness
{
    /// <summary>Writes an equation.</summary>
    public static string Write(MathContent content)
    {
        return TextPropertiesWriteHarness.WithoutDeclarations(WriteRaw(content)).Replace(" />", "/>", StringComparison.Ordinal);
    }

    /// <summary>Writes a node on its own.</summary>
    public static string Write(MathNode node)
    {
        var zone = new MathZone();
        zone.Add(node);
        string text = Write(zone);
        return text["<m:oMath>".Length..^"</m:oMath>".Length];
    }

    /// <summary>Writes an equation with the declarations as they are written.</summary>
    public static string WriteRaw(MathContent content)
    {
        var sink = new RecordingDiagnosticsSink();
        var hyperlinks = new RelationshipHyperlinkHost(new RelationshipCollection(PartName.Parse(OmmlReadHarness.PartPath)));
        string text;
        using (var stream = new MemoryStream())
        {
            using var scope = new OperationScope(PowerSharp.Primitives.Limits.ResourceLimits.Server, new PowerSharp.Primitives.Diagnostics.DiagnosticsReporter(sink));
            var emitter = new PreservedXmlEmitter(scope, null, OmmlReadHarness.PartPath);
            using (var writer = new PptxXmlWriter(stream, scope, OmmlReadHarness.PartPath))
            {
                MathWriter.Plan(emitter, content);
                var namespaces = new NamespaceOrder("a", OmmlReadHarness.A);
                MathWriter.RegisterNamespaces(namespaces, content);
                emitter.StartRoot(writer, "p", namespaces);
                MathWriter.WriteContent(new MathWriteContext(writer, hyperlinks, emitter), content);
                writer.EndElement();
                writer.Complete();
            }

            text = System.Text.Encoding.UTF8.GetString(stream.ToArray());
        }

        sink.AssertNone();
        int start = text.IndexOf('>', text.IndexOf("<a:p", StringComparison.Ordinal)) + 1;
        return text[start..text.LastIndexOf("</a:p>", StringComparison.Ordinal)];
    }

    /// <summary>Reads nodes and writes them back.</summary>
    public static string RoundTrip(string nodes)
    {
        string text = Write(OmmlReadHarness.ReadZone(nodes, out _));
        return text["<m:oMath>".Length..^"</m:oMath>".Length];
    }
}
