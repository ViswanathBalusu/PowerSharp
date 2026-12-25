// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Testing;
using PowerSharp.Tests.DeckMerge;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>What the operations that make a deck answer (T40.35.02). <c>importMarkdown</c> is in the tests of its package.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-904")]
public sealed class NewDeckResultTests
{
    [TestMethod]
    public void Keep_GivesTheHandleTheReportAndTheSlides()
    {
        using Presentation deck = NewDeck();
        Presentation? kept = null;

        var result = NewDeckResult.Keep(deck, "{}", made =>
        {
            kept = made;
            return "deck-7";
        });

        Assert.AreSame(deck, kept);
        Assert.IsFalse(deck.IsDisposed);
        Assert.AreEqual(("deck-7", "{}", (string?)null), (result.Deck, result.Report, result.ErrorCode));
        CollectionAssert.AreEqual(deck.Slides.Select(static slide => ElementRef.Of(slide)).ToArray(), result.Created.ToArray());
    }

    [TestMethod]
    public void Keep_AHostThatDoesNotTakeTheDeck_LeavesNoneOpen()
    {
        Presentation deck = NewDeck();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => NewDeckResult.Keep(deck, null, static _ => throw new InvalidOperationException("Too many decks.")));

        Assert.IsTrue(deck.IsDisposed);
    }

    [TestMethod]
    public void Failed_HasTheErrorAndNoDeck()
    {
        var result = NewDeckResult.Failed("PSA4010", "/template", "It is not open.", "{}");

        Assert.IsNull(result.Deck);
        Assert.IsEmpty(result.Created);
        Assert.AreEqual("PSA4010|/template|It is not open.|{}", string.Join('|', result.ErrorCode, result.JsonPointer, result.ErrorMessage, result.Report));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => NewDeckResult.Failed(" ", "", "x"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => NewDeckResult.Failed("PSA4010", null!, "x"));
    }

    [TestMethod]
    [Requirement("FR-ENH-906")]
    public void OperationsThatMakeADeck_ChangeNoOpenDeck()
    {
        using Presentation deck = NewDeck();
        using Presentation ours = MergeDecks.Copy(deck);
        using Presentation theirs = MergeDecks.Copy(deck);
        ours.Properties.Core.Title = "Ours";
        theirs.Properties.Core.Subject = "Theirs";
        Presentation[] open = [deck, ours, theirs];
        long[] versions = [.. open.Select(static one => one.Version)];
        var made = new List<Presentation>();

        NewDeckResult merged = MergeDecksOperation.Run("0", "1", "2", null, handle => open[handle[0] - '0'], Keep);
        NewDeckResult imported = ImportDeckAsCodeOperation.Run(ExportDeckAsCodeTool.Run(deck).Deck!.Json, Keep);

        var operation = new BindTemplateOperation { Data = JsonElement.Parse("""{ "name": "Contoso" }""") };
        NewDeckResult bound = BindTemplateOperation.RunAsNewDeck("0", operation, handle => open[handle[0] - '0'], Keep);
        NewDeckResult tried = BindTemplateOperation.RunAsNewDeck("0", operation, handle => open[handle[0] - '0'], Keep, dryRun: true);

        Assert.AreEqual("new1|new2|new3|", string.Join('|', merged.Deck, imported.Deck, bound.Deck, tried.Deck), merged.ErrorMessage + imported.ErrorMessage + bound.ErrorMessage + tried.ErrorMessage);
        Assert.HasCount(2, merged.Created);
        Assert.HasCount(2, imported.Created);
        Assert.HasCount(2, bound.Created);
        Assert.IsEmpty(tried.Created);
        CollectionAssert.AreEqual(versions, open.Select(static one => one.Version).ToArray());
        made.ForEach(static one => one.Dispose());

        string Keep(Presentation one)
        {
            made.Add(one);
            return "new" + made.Count;
        }
    }

    private static Presentation NewDeck()
    {
        var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Masters[0].Layouts[0]);
        _ = deck.Slides.Add(deck.Masters[0].Layouts[1]);
        return deck;
    }
}
