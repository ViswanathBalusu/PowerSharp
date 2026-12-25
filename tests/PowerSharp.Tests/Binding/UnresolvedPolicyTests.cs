// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Binding;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Binding.Fixtures;

namespace PowerSharp.Tests.Binding;

/// <summary>What happens to paths without a value (T40.07.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-050")]
public sealed class UnresolvedPolicyTests
{
    private static Presentation Deck()
    {
        Presentation deck = BindingDecks.Create();
        _ = BindingDecks.AddText(deck, "a {{x.y | upper}} {{here}} z");
        BindingDecks.AddText(deck, "old").Name = "Box bind:gone";
        return deck;
    }

    [TestMethod]
    public void Keep_LeavesTagsAndMarkersAsTheyAreWritten()
    {
        using Presentation deck = Deck();

        BindResult result = BindingDecks.Bind(deck, """{ "here": 1 }""");

        Assert.AreEqual(UnresolvedPolicy.Keep, BindOptions.Default.Unresolved);
        Assert.AreEqual("a {{x.y | upper}} 1 z,old", BindingDecks.SlidesOf(deck));
        Assert.AreEqual("Box bind:gone", deck.Slides[0].Shapes.Shapes[1].Name);
        CollectionAssert.AreEqual(
            (UnresolvedBinding[])[new("x.y", Ref(deck, 0)), new("gone", Ref(deck, 1))],
            result.UnresolvedPaths.ToArray());
    }

    [TestMethod]
    public void Blank_RemovesThem()
    {
        using Presentation deck = Deck();

        BindResult result = BindingDecks.Bind(deck, """{ "here": 1 }""", new BindOptions { Unresolved = UnresolvedPolicy.Blank });

        Assert.AreEqual("a  1 z,", BindingDecks.SlidesOf(deck));
        Assert.AreEqual("Box", deck.Slides[0].Shapes.Shapes[1].Name);
        Assert.HasCount(2, result.UnresolvedPaths);
    }

    [TestMethod]
    public void Error_NamesEveryPathWithItsRef()
    {
        using Presentation deck = Deck();

        IReadOnlyList<OpError> errors = BindingDecks.Fail(deck, """{ "here": 1 }""", new BindOptions { Unresolved = UnresolvedPolicy.Error });

        CollectionAssert.AreEqual((string[])["PSA4003 " + Ref(deck, 0), "PSA4003 " + Ref(deck, 1)], errors.Select(static error => error.Code + " " + error.Target).ToArray());
        Assert.Contains("'x.y'", errors[0].Message);
        Assert.Contains("'gone'", errors[1].Message);
    }

    [TestMethod]
    [DataRow(UnresolvedPolicy.Keep)]
    [DataRow(UnresolvedPolicy.Blank)]
    [DataRow(UnresolvedPolicy.Error)]
    public void ARequiredPathOfTheSchema_FailsUnderEveryPolicy(UnresolvedPolicy policy)
    {
        using Presentation deck = Deck();
        JsonElement schema = deck.ExtractBindingSchema();

        IReadOnlyList<OpError> errors = BindingDecks.Fail(deck, """{ "here": 1, "x": { "y": "v" } }""", new BindOptions { Unresolved = policy, Schema = schema });

        Assert.AreEqual("PSA4003", errors.Single().Code);
        Assert.Contains("gone", errors[0].Message);
        _ = BindingDecks.Bind(deck, """{ "here": 1, "x": { "y": "v" }, "gone": "g" }""", new BindOptions { Unresolved = policy, Schema = schema });
        Assert.AreEqual("a V 1 z,g", BindingDecks.SlidesOf(deck));
    }

    [TestMethod]
    public void ASchemaThatIsNone_IsAnError()
    {
        using Presentation deck = Deck();

        Assert.Contains("schema", BindingDecks.Fail(deck, "{}", new BindOptions { Schema = BindingDecks.Json("""{ "not": {} }""") }).Single().Message);
    }

    private static string Ref(Presentation deck, int shape)
    {
        return ElementRef.Of(deck.Slides[0].Shapes.Shapes[shape]).ToString();
    }
}
