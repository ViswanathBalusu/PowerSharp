// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;
using PowerSharp.Formats;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Operations.SmartArt;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>
/// Diagram parts of the first edition of ECMA-376 and of programs from before the drawing part (T18.04.07, spec 18 SR-SMA-008): a data model that has no
/// <c>dsp:dataModelExt</c> and a package that has no drawing part. The fixtures are made here from a diagram of PowerSharp by taking both away.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-008")]
public sealed partial class EarlierEditionTests
{
    private static byte[] WithoutDrawing(byte[] package)
    {
        using var output = new MemoryStream();
        using (var source = new ZipArchive(new MemoryStream(package)))
        using (var target = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (ZipArchiveEntry entry in source.Entries)
            {
                if (entry.FullName.StartsWith("ppt/diagrams/drawing", StringComparison.Ordinal))
                {
                    continue;
                }

                using var content = new StreamReader(entry.Open());
                using var writer = new StreamWriter(target.CreateEntry(entry.FullName).Open());
                if (entry.FullName.EndsWith(".xml", StringComparison.Ordinal) || entry.FullName.EndsWith(".rels", StringComparison.Ordinal))
                {
                    string text = content.ReadToEnd();
                    text = DrawingRelationship().Replace(text, string.Empty);
                    text = DrawingOverride().Replace(text, string.Empty);
                    text = entry.FullName.StartsWith("ppt/diagrams/data", StringComparison.Ordinal) ? ExtensionList().Replace(text, string.Empty) : text;
                    writer.Write(text);
                }
                else
                {
                    throw new InvalidOperationException("The deck of this test has XML parts only: " + entry.FullName);
                }
            }
        }

        return output.ToArray();
    }

    private static string Part(byte[] package, string start)
    {
        using var archive = new ZipArchive(new MemoryStream(package));
        ZipArchiveEntry entry = archive.Entries.Single(entry => entry.FullName.StartsWith(start, StringComparison.Ordinal));
        using var content = new StreamReader(entry.Open());
        return content.ReadToEnd();
    }

    private static byte[] Earlier()
    {
        using Presentation deck = SmartArtOps.Deck(SmartArtLayout.BasicProcess);
        byte[] package = ObjectDecks.Save(deck);
        byte[] earlier = WithoutDrawing(package);
        Assert.DoesNotContain("dataModelExt", Part(earlier, "ppt/diagrams/data"));
        return earlier;
    }

    [TestMethod]
    public void ADiagramWithoutADrawing_IsReadInFull()
    {
        using var presentation = Presentation.Load(new MemoryStream(Earlier()));

        SmartArtDiagram diagram = SmartArtOps.Frame(presentation).Diagram;

        Assert.AreEqual("Plan,-Scope,Build", SmartArtOps.Tree(presentation));
        Assert.AreEqual(SmartArtLayout.BasicProcess, diagram.Layout);
        Assert.AreEqual(SmartArtDrawingState.Absent, diagram.DrawingState);
    }

    [TestMethod]
    public void ASave_KeepsEveryPointAndConnection()
    {
        byte[] earlier = Earlier();
        using var presentation = Presentation.Load(new MemoryStream(earlier));
        SmartArtOps.Node(presentation, "Build").SetText("Ship");

        byte[] saved = ObjectDecks.Save(presentation);

        string before = Part(earlier, "ppt/diagrams/data");
        string after = Part(saved, "ppt/diagrams/data");
        Assert.AreEqual(Count(before, "<dgm:pt "), Count(after, "<dgm:pt "));
        Assert.AreEqual(Count(before, "<dgm:cxn "), Count(after, "<dgm:cxn "));
        using var reloaded = Presentation.Load(new MemoryStream(saved));
        Assert.AreEqual("Plan,-Scope,Ship", SmartArtOps.Tree(reloaded));
    }

    private static int Count(string text, string part)
    {
        return text.Split(part).Length - 1;
    }

    [GeneratedRegex("<Relationship [^>]*diagramDrawing[^>]*/>")]
    private static partial Regex DrawingRelationship();

    [GeneratedRegex("<Override [^>]*/ppt/diagrams/drawing[^>]*/>")]
    private static partial Regex DrawingOverride();

    [GeneratedRegex("<dgm:extLst>.*?</dgm:extLst>", RegexOptions.Singleline)]
    private static partial Regex ExtensionList();
}
