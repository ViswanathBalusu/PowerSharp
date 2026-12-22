// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Export.Svg.Tests.ShapeExport;

/// <summary>Every kind of shape exports alone, with its identity and callbacks (FR-SVG-102, FR-SVG-103).</summary>
[TestClass]
public sealed class ShapeKindExportTests
{
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";

    public required TestContext TestContext { get; set; }

    [TestMethod]
    [Requirement("FR-SVG-103")]
    public void TheRootGroup_CarriesTheRef_AndTheCallbackRuns()
    {
        using Presentation presentation = ExportDecks.Shapes(1);
        Shape shape = presentation.Slides[0].Shapes.Shapes[0];
        int calls = 0;
        SvgExportOptions options = SvgExportOptions.Default with { Callbacks = new SvgCallbacks(OnShape: context => { calls++; context.Id = "mine"; }) };
        using var output = new MemoryStream();

        _ = shape.SaveAsSvg(output, options);

        output.Position = 0;
        XElement root = XDocument.Load(output).Root!;
        XElement group = root.Elements(s_svg + "g").First();
        Assert.AreEqual(1, calls);
        Assert.AreEqual("mine", group.Attribute("id")!.Value);
        Assert.AreEqual(ElementRef.Of(shape).ToString(), group.Attribute("data-ref")!.Value);
        Assert.AreEqual("shape", root.Attribute("aria-roledescription")!.Value);
    }

    // The shapes of the corpus, up to a few of each kind: auto shapes, groups, pictures, tables, charts, SmartArt, OLE objects and media among them.
    [TestMethod]
    [Requirement("FR-SVG-102")]
    [Timeout(300_000, CooperativeCancellation = true)]
    public void ShapesOfEveryKindInTheCorpus_ExportAlone()
    {
        CorpusFile[] files = [.. Corpus.Default.Files.Where(static f => f.Format == "pptx" && f.IsCached)];
        if (files.Length == 0)
        {
            Assert.Inconclusive("The corpus cache is empty. Run: " + Corpus.FetchCommand);
        }

        var kinds = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (CorpusFile file in files)
        {
            TestContext.CancellationToken.ThrowIfCancellationRequested();
            Presentation presentation;
            try
            {
                presentation = Presentation.Load(file.CachePath);
            }
            catch (PowerSharp.Primitives.Diagnostics.PowerSharpException)
            {
                continue;
            }

            using (presentation)
            {
                foreach (Shape shape in presentation.Slides.SelectMany(static slide => slide.Shapes.Shapes))
                {
                    string kind = shape.GetType().Name;
                    if (kinds.GetValueOrDefault(kind) >= 5)
                    {
                        continue;
                    }

                    kinds[kind] = kinds.GetValueOrDefault(kind) + 1;
                    using var output = new MemoryStream();
                    _ = shape.SaveAsSvg(output);
                    output.Position = 0;
                    Assert.IsTrue(
                        XDocument.Load(output).Descendants().Any(e => e.Attribute("data-ref")?.Value == ElementRef.Of(shape).ToString()),
                        $"{file.Id}: {kind} {ElementRef.Of(shape)}");
                }
            }
        }

        TestContext.WriteLine(string.Join(", ", kinds.Select(static k => $"{k.Key} {k.Value}")));
        Assert.IsGreaterThan(3, kinds.Count);
    }
}