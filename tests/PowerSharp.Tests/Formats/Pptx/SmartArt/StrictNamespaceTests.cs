// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Diagrams with the namespaces and relationship types of the Strict conformance class (ISO/IEC 29500-1; SR-SMA-007).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("SR-SMA-007")]
public sealed class StrictNamespaceTests
{
    // Transitional and Strict names of ISO/IEC 29500 parts 1 and 4. The Microsoft names are the same in both classes.
    private static readonly (string Transitional, string Strict)[] s_names =
    [
        ("http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships"),
        ("http://schemas.openxmlformats.org/presentationml/2006/main", "http://purl.oclc.org/ooxml/presentationml/main"),
        ("http://schemas.openxmlformats.org/drawingml/2006/main", "http://purl.oclc.org/ooxml/drawingml/main"),
        ("http://schemas.openxmlformats.org/drawingml/2006/diagram", "http://purl.oclc.org/ooxml/drawingml/diagram"),
    ];

    [TestMethod]
    public void StrictDiagram_IsRead_WithItsDefinition()
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation presentation = PageRoundTrip.Load(ToStrict(new SmartArtDeck().Build()), new LoadOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        Assert.AreEqual(OoxmlConformance.Strict, presentation.SourceConformance);
        Assert.AreEqual("1", diagram.Nodes.Single().ModelId);
        Assert.AreEqual(SmartArtDrawingState.Fresh, diagram.DrawingState);
        Assert.HasCount(1, diagram.Drawing!.Shapes);
        Assert.IsNotNull(diagram.Definitions!.Layout);
        Assert.IsFalse(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.ToString().StartsWith("PS18", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void SharedStrictParts_AreCopied()
    {
        using Presentation presentation = PageRoundTrip.Load(ToStrict(new SmartArtDeck { MoreShapes = SmartArtDeck.Frame(SmartArtDeck.Ids, 8) }.Build()));

        using Presentation again = SmartArtDeck.Reload(presentation);

        Assert.IsTrue(again.Slides[0].Shapes.Shapes.Cast<SmartArtFrame>().All(static frame => frame.Diagram.Nodes.Count == 1 && frame.Diagram.DrawingState == SmartArtDrawingState.Fresh));
    }

    private static byte[] ToStrict(byte[] package)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package)))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                using Stream input = entry.Open();
                using Stream written = target.CreateEntry(entry.FullName).Open();
                if (!entry.Name.EndsWith(".xml", StringComparison.Ordinal) && !entry.Name.EndsWith(".rels", StringComparison.Ordinal))
                {
                    input.CopyTo(written);
                    continue;
                }

                using var reader = new StreamReader(input, Encoding.UTF8);
                string xml = s_names.Aggregate(reader.ReadToEnd(), static (text, name) => text.Replace(name.Transitional, name.Strict, StringComparison.Ordinal));
                written.Write(Encoding.UTF8.GetBytes(xml.Replace("<p:presentation ", "<p:presentation conformance=\"strict\" ", StringComparison.Ordinal)));
            }
        }

        return output.ToArray();
    }
}
