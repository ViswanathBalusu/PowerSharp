// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests;

/// <summary>The warnings of edits on a created presentation reach the sink of the caller (T07.29.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-263")]
public sealed class CreateDiagnosticsTests
{
    private static void RemoveAShowThatTheRangeRuns(Presentation presentation)
    {
        CustomShow show = presentation.CustomShows.Add("Run", []);
        presentation.SlideShow.Range = SlideShowRange.FromCustomShow(show);
        presentation.CustomShows.Remove(show);
    }

    [TestMethod]
    public void AWarningOfAnEdit_ReachesTheSink()
    {
        var sink = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Create(new CreateOptions { Diagnostics = new DiagnosticsOptions { Sink = sink } });

        RemoveAShowThatTheRangeRuns(presentation);

        Assert.AreEqual(1, sink.Diagnostics.Count);
        Assert.AreEqual("PS0706", sink.Diagnostics[0].Code.ToString());
    }

    [TestMethod]
    public void APresentationFromATemplate_ReportsToTheSinkToo()
    {
        using var template = new MemoryStream();
        using (var source = Presentation.Create())
        {
            source.Save(template, DocumentFormat.Pptx);
        }

        template.Position = 0;
        var sink = new CollectingDiagnosticsSink();
        using var presentation = Presentation.Create(new CreateOptions { Template = template, Diagnostics = new DiagnosticsOptions { Sink = sink } });

        RemoveAShowThatTheRangeRuns(presentation);

        Assert.AreEqual("PS0706", sink.Diagnostics[^1].Code.ToString());
    }

    [TestMethod]
    public void Validate_RefusesMissingDiagnostics()
    {
        var options = new CreateOptions { Diagnostics = null! };

        ArgumentException exception = Assert.Throws<ArgumentException>(options.Validate);

        Assert.AreEqual(nameof(CreateOptions.Diagnostics), exception.ParamName);
    }
}
