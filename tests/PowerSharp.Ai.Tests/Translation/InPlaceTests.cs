// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Disclosure;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Security;

namespace PowerSharp.Ai.Tests.Translation;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-182")]
public sealed class InPlaceTests
{
    [TestMethod]
    public async Task Default_MakesANewDeck_AndLeavesTheOriginal()
    {
        using Presentation deck = Deck();
        long version = deck.Version;
        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client });
        using Presentation copy = result.Presentation;
        Assert.IsTrue(result.IsCopy);
        Assert.AreNotSame(deck, copy);
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual("Hello", TextOf(deck));
        Assert.AreEqual("HELLO", TextOf(copy));
    }

    [TestMethod]
    [DataRow(DeckProtection.Password, false)]
    [DataRow(DeckProtection.Password, true)]
    [DataRow(DeckProtection.OpenPgp, false)]
    [DataRow(DeckProtection.OpenPgp, true)]
    [Requirement("FR-SEC-058")]
    [Requirement("FR-ODP-349")]
    public async Task ADeckWithEncryption_IsTranslated_AndTheResultIsAsProtected(DeckProtection protection, bool inPlace)
    {
        using Presentation plain = Deck();
        using Presentation deck = ProtectedDecks.Open(plain, protection);
        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());

        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, InPlace = inPlace });

        using Presentation translated = result.Presentation;
        Assert.AreEqual("HELLO", TextOf(translated));
        Assert.IsTrue(ProtectedDecks.IsProtected(translated, protection));
        Assert.IsTrue(ProtectedDecks.IsProtected(deck, protection));
    }

    [TestMethod]
    public async Task InPlace_ChangesTheDeckItself_AndTellsTheHook()
    {
        using Presentation deck = Deck();
        var hook = new Hook();
        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());
        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, InPlace = true, Disclosure = hook });
        Assert.AreSame(deck, result.Presentation);
        Assert.IsFalse(result.IsCopy);
        Assert.AreEqual("HELLO", TextOf(deck));
        Assert.AreEqual(1, hook.Calls, "The trial on a copy is not told.");
    }

    [TestMethod]
    public async Task InPlace_ThatFails_ChangesNothing()
    {
        using Presentation deck = Deck();
        long version = deck.Version;
        using ScriptedChatClient client = new ChatScript().Turn(static turn => turn.Throw(new HttpRequestException("gone"))).CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, InPlace = true }));
        Assert.IsNull(failure.PartialResult);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public async Task InPlace_DeckChangedInTheMeantime_IsNotOverwritten()
    {
        using Presentation deck = Deck();
        using ScriptedChatClient client = new ChatScript().Turn(turn => turn.Respond(request =>
        {
            ((AutoShape)deck.Slides[0].Shapes.Shapes[^1]).TextBody!.SetText("Changed");
            return new(new Microsoft.Extensions.AI.ChatMessage(Microsoft.Extensions.AI.ChatRole.Assistant, FakeModel.Translate(request, static text => text.ToUpperInvariant())));
        })).CreateClient();
        PowerSharpAiException failure = await Assert.ThrowsExactlyAsync<PowerSharpAiException>(
            () => PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, InPlace = true }));
        Assert.AreEqual(AiFailureCause.Feature, failure.Cause);
        Assert.AreEqual("Changed", TextOf(deck));
    }

    private static Presentation Deck()
    {
        Presentation deck = FakeModel.Deck();
        _ = deck.Slides[0].AddText("Hello");
        return deck;
    }

    private static string TextOf(Presentation deck)
    {
        return ((AutoShape)deck.Slides[0].Shapes.Shapes[^1]).TextBody!.Paragraphs[0].Text;
    }

    private sealed class Hook : IAiDisclosureHook
    {
        public int Calls { get; private set; }

        public void OnChanged(Presentation presentation, AiChangeSet changeSet)
        {
            Calls++;
        }
    }
}
