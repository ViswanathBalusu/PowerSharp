// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.Text;

/// <summary>
/// Runs a writer of a text property element inside a part <c>&lt;a:txBody&gt;...&lt;/a:txBody&gt;</c>, with the emitter of preserved content planned for the given nodes, and gives
/// back the XML between the start and the end tag of the root, which is what the writer wrote. The expected texts of the tests are written by hand; the framework writer gives
/// the short form <c>&lt;a:x /&gt;</c> for an empty element (spec 21 section 6.8).
/// </summary>
internal static class TextPropertiesWriteHarness
{
    public const string PartName = TextReadHarness.PartName;
    public const string A = TextReadHarness.A;
    public const string X = TextReadHarness.X;

    /// <summary>Runs the write callback and returns the content of the root element.</summary>
    /// <param name="write">The callback, with the writer, the emitter (whose root is written) and the scope.</param>
    /// <param name="sink">The sink that receives the diagnostics of the write.</param>
    /// <param name="planned">The nodes whose preserved payloads the emitter plans before the root is written.</param>
    /// <param name="conformance">The conformance class of the write.</param>
    public static string Run(
        Action<PptxXmlWriter, PreservedXmlEmitter, OperationScope> write,
        RecordingDiagnosticsSink sink,
        IEnumerable<ModelNode>? planned = null,
        OoxmlConformance conformance = OoxmlConformance.Transitional)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope, null, PartName);
        using (var writer = new PptxXmlWriter(stream, scope, PartName, conformance))
        {
            if (planned is not null)
            {
                foreach (ModelNode node in planned)
                {
                    _ = emitter.Plan(node);
                }
            }

            emitter.StartRoot(writer, "txBody", new NamespaceOrder("a", A));
            write(writer, emitter, scope);
            writer.EndElement();
            writer.Complete();
        }

        return Between(Encoding.UTF8.GetString(stream.ToArray()));
    }

    /// <summary>Removes the namespace declarations from a text, because the text of a preserved element carries the declarations that were in scope where it was read.</summary>
    public static string WithoutDeclarations(string xml)
    {
        return Regex.Replace(xml, " xmlns:[A-Za-z0-9]+=\"[^\"]*\"", string.Empty, RegexOptions.CultureInvariant);
    }

    private static string Between(string part)
    {
        int start = part.IndexOf("<a:txBody", StringComparison.Ordinal);
        Assert.IsTrue(start >= 0, "The part has no root: " + part);
        int close = part.IndexOf('>', start);
        if (part[close - 1] == '/')
        {
            return string.Empty;
        }

        start = close + 1;
        int end = part.LastIndexOf("</a:txBody>", StringComparison.Ordinal);
        Assert.IsTrue(end >= start, "The root of the part is empty: " + part);
        return part[start..end];
    }
}
