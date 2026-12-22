// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.SmartArt;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>Edits that a save cannot keep are reported (PS1816), never lost silently.</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("FR-SMA-204")]
public sealed class UnwrittenEditTests
{
    [TestMethod]
    public void EditedShapeOfAStaleDrawing_IsReportedOnce_WithItsSlideAndShape()
    {
        using Presentation presentation = new SmartArtDeck
        {
            Shapes = "<dsp:sp modelId=\"5\"><dsp:nvSpPr/><dsp:spPr/><dsp:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:t>Alpha</a:t></a:r></a:p></dsp:txBody></dsp:sp>",
        }.Load();
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;
        diagram.Drawing!.Shapes[0].Text!.SetText("Lost");
        diagram.Nodes[0].Text.SetText("Kept");

        var saved = SavedDeck.Save(presentation);

        Diagnostic reported = saved.Reported.Single(static diagnostic => diagnostic.Code.ToString() == "PS1816");
        Assert.HasCount(2, saved.Reported);
        Assert.AreEqual((DiagnosticSeverity.Warning, DiagnosticCategory.DataLoss), (reported.Severity, reported.Category));
        StringAssert.Contains(reported.Message, presentation.Slides[0].Id.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        StringAssert.Contains(reported.Message, "shape:7", StringComparison.Ordinal);
        using Presentation again = PageRoundTrip.Load(saved.Package);
        Assert.AreEqual("Kept", SmartArtDeck.FrameOf(again).Diagram.Nodes[0].Text.GetPlainText());
    }
}
