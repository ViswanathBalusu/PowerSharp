// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Localization;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.AgentInterface;

/// <summary>The operation <c>pseudoLocalize</c> (T40.20.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-142")]
[Requirement("FR-ENH-904")]
public sealed class PseudoLocalizeOperationTests
{
    [TestMethod]
    public void ANewDeck_IsKeptAndTheInputIsNotChanged()
    {
        using Presentation deck = Deck("One", "Two");
        long version = deck.Version;
        Presentation? kept = null;

        NewDeckResult result = new PseudoLocalizeOperation().Run(deck, copy =>
        {
            kept = copy;
            return "deck-2";
        });

        Assert.IsNull(result.ErrorCode, result.ErrorMessage);
        Assert.AreEqual("deck-2", result.Deck);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual("One|Two", Texts(deck));
        using Presentation copy = kept!;
        Assert.AreNotSame(deck, copy);
        Assert.IsTrue(Texts(copy).Split('|').All(static text => text.StartsWith('[') && text.EndsWith(']')), Texts(copy));
    }

    [TestMethod]
    public void ADryRunForANewDeck_KeepsNone()
    {
        using Presentation deck = Deck("One");

        NewDeckResult result = new PseudoLocalizeOperation().Run(deck, static _ => throw new InvalidOperationException(), dryRun: true);

        Assert.IsNull(result.ErrorCode);
        Assert.AreEqual("One", Texts(deck));
    }

    [TestMethod]
    public void AnErrorForANewDeck_HasTheMemberAndKeepsNone()
    {
        using Presentation deck = Deck("One");

        NewDeckResult result = new PseudoLocalizeOperation { Factor = 5 }.Run(deck, static _ => throw new InvalidOperationException());

        Assert.AreEqual("PSA3806", result.ErrorCode);
        Assert.AreEqual("/factor", result.JsonPointer);
    }

    [TestMethod]
    public void InPlace_ChangesTheDeckAndReportsTheShapes()
    {
        using Presentation deck = Deck("One", "42");

        ApplyResult result = deck.Apply([new PseudoLocalizeOperation { AsNewDeck = false }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual(ElementRef.Of(Shapes(deck)[0]).ToString(), Assert.ContainsSingle(result.Operations[0].Changed).ToString());
        Assert.AreEqual("""{"paragraphs":1}""", result.Operations[0].Data!.Value.GetRawText());
        Assert.AreEqual("42", Texts(deck).Split('|')[1]);
        Assert.AreNotEqual("One", Texts(deck).Split('|')[0]);
    }

    [TestMethod]
    public void Targets_LimitTheChange()
    {
        using Presentation deck = Deck("One", "Two");

        ApplyResult result = deck.Apply([new PseudoLocalizeOperation { AsNewDeck = false, Targets = [ElementRef.Of(Shapes(deck)[1]).ToString()] }]);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join(" | ", result.Errors));
        Assert.AreEqual("One", Texts(deck).Split('|')[0]);
        Assert.AreNotEqual("Two", Texts(deck).Split('|')[1]);
    }

    [TestMethod]
    [DataRow(0.9)]
    [DataRow(3.1)]
    public void AFactorOutOfRange_FailsWithPsa3806(double factor)
    {
        using Presentation deck = Deck("One");

        ApplyResult result = deck.Apply([new PseudoLocalizeOperation { AsNewDeck = false, Factor = factor }]);

        OpError error = Assert.ContainsSingle(result.Errors);
        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("/ops/0/factor", error.JsonPointer);
        Assert.AreEqual("One", Texts(deck));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow(true)]
    public void ABatch_CannotMakeANewDeck(bool? asNewDeck)
    {
        using Presentation deck = Deck("One");

        OpError error = Assert.ContainsSingle(deck.Apply([new PseudoLocalizeOperation { AsNewDeck = asNewDeck }]).Errors);

        Assert.AreEqual("PSA3806", error.Code);
        Assert.AreEqual("/ops/0/asNewDeck", error.JsonPointer);
    }

    [TestMethod]
    public void ADryRun_ReportsTheRealRun()
    {
        var kit = new OperationTestKit(new OperationEngine(OperationRegistry.Core));
        using Presentation deck = Deck("One");

        _ = kit.DryRunThenRealRun(deck, new PseudoLocalizeOperation { AsNewDeck = false, Factor = 2 });

        Assert.AreNotEqual("One", Texts(deck));
    }

    private static AutoShape[] Shapes(Presentation deck)
    {
        return [.. deck.Slides[0].Shapes.Shapes.Cast<AutoShape>()];
    }

    private static string Texts(Presentation deck)
    {
        return string.Join('|', Shapes(deck).Select(static shape => shape.TextBody!.Paragraphs[0].Text));
    }

    private static Presentation Deck(params string[] texts)
    {
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        slide.Shapes.Shapes.Clear();
        foreach (string text in texts)
        {
            _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromPoints(10), Length.FromPoints(10), Length.FromPoints(200), Length.FromPoints(50)), text);
        }

        return presentation;
    }
}
