// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Conformance;
using PowerSharp.Transitions;

namespace PowerSharp.Integration.Tests.Animation;

/// <summary>
/// Makes the decks that a person or a script opens in PowerPoint before a release (T20.27.04, docs/testing/animation-powerpoint-check.md), and checks what can be checked without PowerPoint: they are valid, and come back
/// with the same effects. With the environment variable <c>POWERSHARP_CHECK_DECKS</c> the decks and the list of what PowerPoint has to show are written to that folder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-ANI-003")]
[Requirement("TR-ANI-004")]
public sealed class GenerateCheckDecks
{
    private const string FolderVariable = "POWERSHARP_CHECK_DECKS";

    [TestMethod]
    public void Presets()
    {
        using Presentation deck = CheckDecks.Presets();

        int subtypes = EffectPresets.All.Where(static preset => preset.Template is not null && preset.Key.Class != EffectClass.OleVerb).Sum(static preset => preset.Subtypes.Count(static subtype => subtype.HasTemplate));
        Assert.HasCount(subtypes, deck.Slides);
        Assert.IsGreaterThan(290, subtypes);
        Check(deck, "check-presets");
    }

    [TestMethod]
    public void Transitions()
    {
        using Presentation deck = CheckDecks.Transitions();

        Assert.HasCount(Enum.GetValues<TransitionKind>().Length - 2, deck.Slides.Select(static slide => slide.Transition!.Kind).Distinct());
        Check(deck, "check-transitions");
    }

    [TestMethod]
    public void Builds()
    {
        using Presentation deck = CheckDecks.Builds();

        Check(deck, "check-builds");
    }

    private static void Check(Presentation deck, string name)
    {
        string expected = Describe(deck);
        using var stream = new MemoryStream();
        deck.Save(stream, DocumentFormat.Pptx);
        byte[] package = stream.ToArray();
        using (var again = Presentation.Load(package))
        {
            Assert.AreEqual(expected, Describe(again));
        }

        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder)
        {
            _ = Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, name + ".pptx"), package);
            File.WriteAllText(Path.Combine(folder, name + ".tsv"), expected);
        }

        CheckDecks.AssertValid(package);
    }

    // A line for each slide and for each entry of the animation pane, in its order.
    private static string Describe(Presentation deck)
    {
        var text = new StringBuilder();
        for (int i = 0; i < deck.Slides.Count; i++)
        {
            Slide slide = deck.Slides[i];
            _ = text.Append(CultureInfo.InvariantCulture, $"slide\t{i + 1}\t{slide.Name}\t{slide.Transition?.Kind}\n");
            foreach (AnimationEffect effect in slide.Timing?.MainSequence.Effects ?? [])
            {
                Append(text, slide, i + 1, "main", effect);
            }

            foreach (InteractiveSequence sequence in slide.Timing?.InteractiveSequences ?? [])
            {
                foreach (AnimationEffect effect in sequence.Effects)
                {
                    Append(text, slide, i + 1, sequence.TriggerBookmark ?? sequence.TriggerShape!.Name!, effect);
                }
            }
        }

        return text.ToString();
    }

    private static void Append(StringBuilder text, Slide slide, int number, string sequence, AnimationEffect effect)
    {
        uint id = effect.Target switch
        {
            ShapeTarget shape => shape.ShapeId,
            _ => 0,
        };
        Shape? target = slide.Shapes.FindById(id);
        _ = text.Append(CultureInfo.InvariantCulture, $"effect\t{number}\t{sequence}\t{target?.Name}\t{effect.Preset.Class}\t{effect.PresetInfo?.DisplayName}\t{effect.Trigger}\n");
    }
}
