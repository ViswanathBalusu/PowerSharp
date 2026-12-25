// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.SmartArt;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene;

/// <summary>What is drawn without a fresh drawing (T18.23.02).</summary>
[TestClass]
public sealed class SmartArtFallbackTests
{
    [TestMethod]
    [Requirement("RR-SMA-003")]
    public void StaleDrawing_IsLaidOut()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        deck.Diagram.Nodes[0].Text.SetText("Edited");

        string text = TestSceneEnvironment.Text(deck.Build());

        // Once for the refresh and once for the page.
        Assert.AreEqual(2, deck.Service.Calls);
        Assert.Contains("Edited", text);
        Assert.DoesNotContain("Alpha", text);
        Assert.AreEqual(SmartArtDrawingState.Stale, deck.Diagram.DrawingState);
    }

    [TestMethod]
    [Requirement("RR-SMA-003")]
    public void FailedLayout_DrawsTheOldDrawing()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.RefreshDrawing(deck.Service);
        deck.Diagram.Nodes[0].Text.SetText("Edited");
        deck.Diagram.Definitions = null;

        string text = TestSceneEnvironment.Text(deck.Build());

        Assert.Contains("Alpha", text);
        deck.Sink.AssertCodes("PS1805");
    }

    [TestMethod]
    [Requirement("RR-SMA-003")]
    public void FailedLayoutWithoutADrawing_DrawsNothing()
    {
        using var deck = new SmartArtTestDeck();
        deck.Diagram.Definitions = null;

        ScenePage page = deck.Build();

        // Only the shapes of the layout.
        Assert.AreEqual("BeginArtifact DrawList EndArtifact", Frames.FrameScene.Order(page));
        deck.Sink.AssertCodes("PS1805");
    }

    [TestMethod]
    [Requirement("RR-SMA-016")]
    public void UnreadableDataModel_DrawsTheDrawing()
    {
        using var deck = new SmartArtTestDeck();
        string expected = Text(deck.Build());
        byte[] damaged = Replace(deck.Save().Package, "ppt/diagrams/data1.xml", "<damaged/>");
        using var loaded = Presentation.Load(new MemoryStream(damaged));

        ScenePage page = deck.Build(presentation: loaded);

        Assert.IsInstanceOfType<UnknownGraphicFrame>(loaded.Slides[0].Shapes.Shapes[0]);
        Assert.AreEqual(expected, Text(page));

        // The save keeps the frame with its parts.
        using var output = new MemoryStream();
        loaded.Save(output, DocumentFormat.Pptx);
        using var zip = new ZipArchive(new MemoryStream(output.ToArray()));
        Assert.IsNotNull(zip.GetEntry("ppt/diagrams/drawing1.xml"));

        static string Text(ScenePage page)
        {
            return string.Join(' ', page.DisplayList.Resources.GlyphRuns.AsSpan().ToArray().OfType<PowerSharp.Graphics.Text.GlyphRun>().Select(static run => run.SourceText));
        }
    }

    private static byte[] Replace(byte[] package, string part, string content)
    {
        using var stream = new MemoryStream();
        stream.Write(package);
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            zip.GetEntry(part)!.Delete();
            using Stream entry = zip.CreateEntry(part).Open();
            entry.Write(Encoding.UTF8.GetBytes(content));
        }

        return stream.ToArray();
    }
}
