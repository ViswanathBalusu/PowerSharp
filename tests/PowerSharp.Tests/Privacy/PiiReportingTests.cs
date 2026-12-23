// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Privacy;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Privacy;

/// <summary>Reports without values, and detectors of other packages (T40.13.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-085")]
[Requirement("FR-ENH-901")]
public sealed class PiiReportingTests
{
    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Report_HoldsNoValue(bool redact)
    {
        var sink = new CollectingDiagnosticsSink();
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build(), sink);

        PiiReport report = redact ? Redactor.Redact(deck) : Redactor.Find(deck);

        string all = JsonSerializer.Serialize(report, s_json) + report + string.Join('\n', report.Findings) + string.Join('\n', report.NotCovered) + string.Join('\n', sink.Diagnostics);
        StringAssert.Contains(all, PiiCategories.EmailAddress);
        Assert.DoesNotContain("pii.example", all);
        Assert.DoesNotContain("4111", all);
        Assert.IsTrue(report.Findings.All(static finding => finding.Count > 0 && (finding.Refs.Count > 0 || finding.PartNames.Count > 0)));
    }

    [TestMethod]
    public void MatchedText_IsGivenByTheSearchOnly()
    {
        using Presentation deck = ObjectDecks.Load(PiiDeck.Build());

        string[] found = [.. Redactor.Find(deck).Findings.SelectMany(static finding => finding.GetMatchedText())];
        CollectionAssert.Contains(found, PiiDeck.At("split"));

        Assert.IsTrue(Redactor.Redact(deck).Findings.All(static finding => finding.GetMatchedText().Count == 0));
    }

    [TestMethod]
    public async Task ADetectorOfAnotherPackage_Contributes()
    {
        using var deck = Presentation.Create();
        deck.Slides.Add(deck.Layouts[0]).Shapes.Shapes.AddTextBox(default, "Ask Jane Doe today");
        var detector = new NameDetector();
        var options = new RedactionOptions { Kinds = [], Detectors = [detector] };

        PiiReport found = await Redactor.FindAsync(deck, options);
        PiiReport redacted = await Redactor.RedactAsync(deck, options);

        Assert.AreEqual(2, detector.Prepared);
        Assert.AreEqual("personName in SlideText: 1|other in SlideText: 1", string.Join('|', found.Findings.OrderByDescending(static finding => finding.Category, StringComparer.Ordinal)));
        Assert.AreEqual(2, redacted.Count);
        Assert.IsTrue(redacted.IsVerified);
        Assert.DoesNotContain("Jane", PowerSharp.Tests.Formats.Pptx.Objects.ObjectDecks.Text(ObjectDecks.Save(deck), ObjectDecks.Slide1));
        Assert.DoesNotContain("Jane", JsonSerializer.Serialize(found, s_json));
    }

    // Stands for a model. Its second category quotes the text, which must not come through.
    private sealed class NameDetector : IPiiDetector
    {
        public int Prepared { get; private set; }

        public ValueTask PrepareAsync(IReadOnlyList<string> texts, CancellationToken cancellationToken)
        {
            Assert.IsTrue(texts.Contains("Ask Jane Doe today"));
            Prepared++;
            return ValueTask.CompletedTask;
        }

        public IReadOnlyList<PiiMatch> Detect(string text, CancellationToken cancellationToken)
        {
            int at = text.IndexOf("Jane Doe", StringComparison.Ordinal);
            return at < 0 ? [] : [new PiiMatch("personName", at, 4), new PiiMatch("name Jane", at + 5, 3)];
        }
    }
}
