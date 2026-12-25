// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Ai.TestKit;
using PowerSharp.Ai.Tests.Features;
using PowerSharp.Ai.Tests.Generation;
using PowerSharp.Disclosure;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Disclosure;

/// <summary>Everything that a feature changes is told, to the hook and in the result, and nothing else (T39.15.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-207")]
public sealed class DisclosureCoverageTests
{
    public static IEnumerable<object[]> Calls => FeatureCalls.All.Select(static call => new object[] { call });

    [TestMethod]
    [DynamicData(nameof(Calls))]
    public async Task AChangeOfThePresentation_IsTold(string call)
    {
        using Presentation deck = FeatureCalls.CreateDeck(call);
        Dictionary<ElementRef, string> before = Contents(deck);
        var hook = new Hook();

        AiFeatureResult result = await FeatureCalls.RunAsync(call, deck, hook: hook);

        Check(before, Contents(deck), hook, result);
    }

    [TestMethod]
    public async Task ATranslatedCopy_IsTold()
    {
        using Presentation deck = FeatureCalls.CreateDeck(FeatureCalls.NotesOverwrite);
        var hook = new Hook();
        using ScriptedChatClient client = FakeModel.Translator(static text => text.ToUpperInvariant());

        TranslationResult result = await PresentationAssistant.TranslateAsync(deck, "de-DE", new TranslateOptions { Client = client, Disclosure = hook });
        using Presentation copy = result.Presentation;

        Check(Contents(deck), Contents(copy), hook, result);
        Assert.HasCount(2, result.Changes);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public async Task AGeneratedPresentation_IsTold_WithTheChangesOfItsReview(int rounds)
    {
        var hook = new Hook();
        using ScriptedChatClient client = new ChatScript()
            .Respond(GenerationScripts.Outline)
            .Respond("""{"fixes":[],"operations":[{"op":"replaceText","target":"slide:257","find":"Two goals","replace":"The two goals"},{"op":"setNotes","slide":"slide:256","text":"Welcome."}]}""")
            .CreateClient();

        GenerationResult result = await GenerationScripts.GenerateAsync(GenerationScripts.Options(client) with { MaxReviewRounds = rounds, Disclosure = hook });
        using Presentation deck = result.Presentation;

        Check([], Contents(deck), hook, result);
        foreach (Slide slide in deck.Slides)
        {
            Assert.IsTrue(result.Changes.Any(change => change.Ref == ElementRef.Of(slide)), "The slide is new.");
        }

        Assert.AreEqual(rounds == 1, result.Changes.Any(static change => change.Kind == AiChangeKind.Edited));
        Assert.AreEqual(rounds + 1, hook.Sets.Count);
    }

    [TestMethod]
    [Requirement("FR-AIS-202")]
    public async Task ADryRun_OfAFeatureThatMakesANewPresentation_IsARun_AndIsTold()
    {
        using Presentation original = FeatureCalls.CreateDeck(FeatureCalls.TranslateInPlace);
        var hook = new Hook();
        using ScriptedChatClient translator = FakeModel.Translator(static text => text.ToUpperInvariant());
        using ScriptedChatClient planner = new ChatScript().Respond(GenerationScripts.Outline).CreateClient();

        TranslationResult translation = await PresentationAssistant.TranslateAsync(original, "de-DE", new TranslateOptions { Client = translator, Disclosure = hook, DryRun = true });
        using Presentation translated = translation.Presentation;
        GenerationResult generation = await GenerationScripts.GenerateAsync(GenerationScripts.Options(planner) with { Disclosure = hook, DryRun = true });
        using Presentation generated = generation.Presentation;

        Assert.AreNotSame(original, translated);
        Assert.IsFalse(translation.IsDryRun);
        Assert.IsFalse(generation.IsDryRun);
        Assert.HasCount(2, hook.Sets);
    }

    private static void Check(Dictionary<ElementRef, string> before, Dictionary<ElementRef, string> after, Hook hook, AiFeatureResult result)
    {
        ElementRef[] told = [.. hook.Sets.SelectMany(static set => set.Changes).Select(static change => change.Ref).Distinct()];
        CollectionAssert.AreEquivalent(told, result.Changes.Select(static change => change.Ref).Distinct().ToArray(), "The hook and the result tell the same.");

        ElementRef[] changed = [.. after.Where(item => before.GetValueOrDefault(item.Key) != item.Value).Select(static item => item.Key)];
        Assert.IsNotEmpty(changed);
        foreach (ElementRef element in changed)
        {
            // A translation tells the shape on the notes page that has the text, and the other features the page.
            Assert.IsTrue(told.Any(reference => reference == element || reference.Parent == element), "The change of " + element + " was not told.");
        }

        foreach (ElementRef element in told.Where(after.ContainsKey))
        {
            Assert.Contains(element, changed, "The change of " + element + " was told, but it did not change.");
        }

        Assert.IsTrue(result.Changes.All(change => change.Feature == result.Changes[0].Feature && change.ModelId is not null && change.Time != default));
    }

    // The slides themselves are not here: a slide is told only when it is new.
    private static Dictionary<ElementRef, string> Contents(Presentation deck)
    {
        var contents = new Dictionary<ElementRef, string>();
        foreach (Slide slide in deck.Slides)
        {
            foreach (Shape shape in slide.Shapes.Shapes)
            {
                contents.Add(ElementRef.Of(shape), shape.AltText + "/" + FeatureCalls.TextOf(shape));
            }

            if (slide.Notes is { } notes)
            {
                contents.Add(ElementRef.Of(notes), notes.Text);
            }
        }

        return contents;
    }

    private sealed class Hook : IAiDisclosureHook
    {
        public List<AiChangeSet> Sets { get; } = [];

        public void OnChanged(Presentation presentation, AiChangeSet changeSet)
        {
            Sets.Add(changeSet);
        }
    }
}
