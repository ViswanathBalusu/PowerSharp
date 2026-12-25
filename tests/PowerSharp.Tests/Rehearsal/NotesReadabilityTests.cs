// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rehearsal;
using PowerSharp.Reporting;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Rehearsal;

/// <summary>The findings on the notes (T40.31.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-281")]
public sealed class NotesReadabilityTests
{
    [TestMethod]
    [DataRow("One two three. Four five!", 5, 2, 3)]
    [DataRow("One two\nthree four five", 5, 2, 3)]
    [DataRow("It costs 3.14 dollars, e.g. in May. Good?", 8, 2, 7)]
    [DataRow("He said \"Go now.\" Then he left (at last).", 9, 2, 5)]
    [DataRow("Wait... what? Yes?!", 3, 2, 2)]
    [DataRow("你好世界。你好吗？", 3.5, 2, 2)]
    [DataRow("No mark at the end", 5, 1, 5)]
    [DataRow("...", 0, 0, 0)]
    public void Sentences_EndWhereASpeakerPauses(string notes, double words, int sentences, double longest)
    {
        using Presentation deck = Deck(notes);

        IReadOnlyList<Finding> findings = NotesReadability.Check(deck);

        if (sentences == 0)
        {
            Assert.IsEmpty(findings);
            return;
        }

        Finding finding = findings.Single();
        Assert.AreEqual((words, sentences, longest), (Value(finding, "words"), (int)Value(finding, "sentences"), Value(finding, "longestSentenceWords")));
        Assert.AreEqual(NotesReadability.RuleId, finding.RuleId);
        Assert.AreEqual(DiagnosticSeverity.Info, finding.Level);
        Assert.AreEqual(ElementRef.Of(deck.Slides[0].Notes!), finding.Refs.Single());
    }

    [TestMethod]
    [DataRow(25, 1, false, false)]
    [DataRow(26, 1, true, false)]
    [DataRow(20, 10, false, false)]
    [DataRow(20, 11, false, true)]
    public void TheMessage_SaysWhatIsOverALimit(int wordsPerSentence, int sentences, bool isLong, bool isMuch)
    {
        string sentence = string.Join(' ', Enumerable.Repeat("Word", wordsPerSentence)) + ".";
        using Presentation deck = Deck(string.Join(' ', Enumerable.Repeat(sentence, sentences)));

        Finding finding = NotesReadability.Check(deck).Single();

        Assert.AreEqual(wordsPerSentence, Value(finding, "averageSentenceWords"));
        Assert.AreEqual(isLong, finding.Message.Contains("hard to say", StringComparison.Ordinal));
        Assert.AreEqual(isMuch, finding.Message.Contains("long for one slide", StringComparison.Ordinal));
    }

    [TestMethod]
    public void OnlySlidesWithNotes_HaveAFinding_AndTheDeckStays()
    {
        using Presentation deck = Deck(null, "Say this.", " ");
        long version = deck.Version;

        Assert.AreEqual(ElementRef.Of(deck.Slides[1].Notes!), NotesReadability.Check(deck).Single().Refs.Single());
        Assert.AreEqual(version, deck.Version);
        _ = Assert.Throws<ArgumentNullException>(() => NotesReadability.Check(null!));
        _ = Assert.Throws<ArgumentException>(() => NotesReadability.Check(deck, new RehearsalOptions { CjkCharactersPerWord = 0 }));
    }

    private static double Value(Finding finding, string name)
    {
        return finding.Properties.Single(value => value.Name == name).Number!.Value;
    }

    private static Presentation Deck(params string?[] notes)
    {
        var deck = Presentation.Create();
        foreach (string? text in notes)
        {
            Slide slide = deck.Slides.Add(deck.Layouts[0]);
            if (text is not null)
            {
                slide.EnsureNotes().Text = text;
            }
        }

        return deck;
    }
}
