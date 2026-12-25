// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Testing;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The tool <c>estimateRehearsal</c> (T40.31.04). The decks with known times are in <c>RehearsalFixtureTests</c>.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-280")]
[Requirement("FR-ENH-281")]
public sealed class EstimateRehearsalToolTests
{
    [TestMethod]
    [DataRow(null, 60.0)]
    [DataRow(65.0, 120.0)]
    [DataRow(1000.0, 7.8)]
    public void TheRate_IsAnArgument(double? wordsPerMinute, double seconds)
    {
        using Presentation deck = Deck();

        EstimateRehearsalResult result = EstimateRehearsalTool.Run(deck, wordsPerMinute);

        Assert.IsNull(result.ErrorCode, result.ErrorMessage);
        var report = JsonElement.Parse(result.Report!);
        Assert.AreEqual(wordsPerMinute ?? 130, report.GetProperty("wordsPerMinute").GetDouble());
        Assert.AreEqual(seconds, report.GetProperty("totalSeconds").GetDouble());
        Assert.AreEqual(result.Report, EstimateRehearsalTool.Run(deck, wordsPerMinute).Report);
    }

    [TestMethod]
    [DataRow(0.0)]
    [DataRow(-5.0)]
    [DataRow(1000.5)]
    [DataRow(double.NaN)]
    [DataRow(double.PositiveInfinity)]
    public void ARateOutsideTheRange_IsAnError(double wordsPerMinute)
    {
        using Presentation deck = Deck();

        EstimateRehearsalResult result = EstimateRehearsalTool.Run(deck, wordsPerMinute);

        Assert.IsNull(result.Report);
        Assert.AreEqual(("PSA3806", "/wordsPerMinute"), (result.ErrorCode, result.JsonPointer));
        Assert.Contains("1000", result.ErrorMessage!);
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => EstimateRehearsalTool.Run(null!));
    }

    [TestMethod]
    public void TheReport_ReadsNoNotesOut_AndChangesNothing()
    {
        using Presentation deck = Deck();
        long version = deck.Version;
        CultureInfo culture = CultureInfo.CurrentCulture;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        string report;
        try
        {
            CultureInfo.CurrentCulture = comma;
            report = EstimateRehearsalTool.Run(deck).Report!;
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.AreEqual(EstimateRehearsalTool.Run(deck).Report, report);
        Assert.DoesNotContain("secret", report);
        Assert.AreEqual(version, deck.Version);
        JsonElement finding = JsonElement.Parse(report).GetProperty("findings").EnumerateArray().Single();
        Assert.AreEqual(ElementRef.Of(deck.Slides[0].Notes!).ToString(), finding.GetProperty("ref").GetString());
        Assert.AreEqual((130.0, 1.0), (finding.GetProperty("words").GetDouble(), finding.GetProperty("sentences").GetDouble()));
        Assert.AreEqual("notesReadability|info", finding.GetProperty("rule").GetString() + "|" + finding.GetProperty("severity").GetString());
    }

    [TestMethod]
    public void AnEmptyDeck_TakesNoTime()
    {
        using var deck = Presentation.Create();

        Assert.AreEqual(
            """{"wordsPerMinute":130,"hiddenSlides":0,"unknownMedia":0,"slides":[],"findings":[],"totalSeconds":0,"speakingSeconds":0,"transitionSeconds":0,"animationSeconds":0,"mediaSeconds":0}""",
            EstimateRehearsalTool.Run(deck).Report);
    }

    // 130 words, a minute at the usual rate.
    private static Presentation Deck()
    {
        var deck = Presentation.Create();
        deck.Slides.Add(deck.Layouts[^1]).EnsureNotes().Text = string.Join(' ', Enumerable.Repeat("secret", 130));
        return deck;
    }
}
