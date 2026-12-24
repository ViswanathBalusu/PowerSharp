// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Rehearsal;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Rehearsal;

/// <summary>The speaking time of notes (T40.31.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-280")]
public sealed class SpeakingTimeModelTests
{
    [TestMethod]
    [DataRow("", 0)]
    [DataRow(" \r\n\t", 0)]
    [DataRow("One, two - three.", 3)]
    [DataRow("don't re-use 3.14 v2", 4)]
    [DataRow("\u4f60\u597d\u4e16\u754c\u3002", 2)]
    [DataRow("\u4f60\u597d\u5417\uff1f", 1.5)]
    [DataRow("Hello \u4f60\u597d world", 3)]
    [DataRow("abc\u3042\u3044def", 3)]
    [DataRow("\ud840\udc00\ud840\udc01", 1)]
    public void CountWords_CountsWordsAndHalfOfTheCjkCharacters(string text, double expected)
    {
        Assert.AreEqual(expected, SpeakingTimeModel.CountWords(text));
    }

    [TestMethod]
    public void Estimate_DividesTheWordsByTheRate()
    {
        string notes = string.Join(' ', Enumerable.Repeat("word", 260));

        Assert.AreEqual(TimeSpan.FromMinutes(2), SpeakingTimeModel.Estimate(notes));
        Assert.AreEqual(TimeSpan.FromMinutes(1), SpeakingTimeModel.Estimate(notes, new RehearsalOptions { WordsPerMinute = 260 }));
        Assert.AreEqual(TimeSpan.FromMinutes(1), SpeakingTimeModel.Estimate(new string('\u5b57', 520), new RehearsalOptions { CjkCharactersPerWord = 4 }));
    }

    [TestMethod]
    public void EstimateSlide_ReadsTheNotesAndUsesTheMinimumWithoutThem()
    {
        using var presentation = Presentation.Create();
        Slide silent = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        Slide spoken = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        spoken.EnsureNotes().Text = string.Join('\n', Enumerable.Repeat("thirteen", 13));
        var options = new RehearsalOptions { TimeWithoutNotes = TimeSpan.FromSeconds(20) };

        Assert.AreEqual(TimeSpan.Zero, SpeakingTimeModel.EstimateSlide(silent));
        Assert.AreEqual(TimeSpan.FromSeconds(20), SpeakingTimeModel.EstimateSlide(silent, options));
        Assert.AreEqual(TimeSpan.FromSeconds(6), SpeakingTimeModel.EstimateSlide(spoken, options));
    }

    [TestMethod]
    public void Options_OutOfRange_AreRefused()
    {
        RehearsalOptions[] invalid =
        [
            new() { WordsPerMinute = 0 }, new() { WordsPerMinute = double.NaN }, new() { WordsPerMinute = 1_001 }, new() { CjkCharactersPerWord = 0 },
            new() { CjkCharactersPerWord = double.PositiveInfinity }, new() { TimeWithoutNotes = TimeSpan.FromTicks(-1) }, new() { TimeWithoutNotes = TimeSpan.FromDays(2) },
        ];
        foreach (RehearsalOptions options in invalid)
        {
            _ = Assert.Throws<ArgumentException>(() => SpeakingTimeModel.Estimate("a", options));
        }
    }
}
