// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Media;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Transitions;

namespace PowerSharp.Conformance.Animation;

/// <summary>What PowerSharp reads from the transition decks of PowerPoint against the observations in <c>corpus/animation/transitions/README.md</c> (T20.02.08).</summary>
[TestClass]
[TestCategory(TestCategories.Parity)]
[Requirement("FR-ANI-305")]
[Requirement("FR-ANI-308")]
[Requirement("FR-ANI-590")]
[Requirement("SR-ANI-160")]
[Requirement("SR-ANI-180")]
public sealed class TransitionObservationTests
{
    // Slow, medium and fast, and the duration that was set.
    private static readonly double[] s_durations = [1.0, 0.75, 0.5, 3.25];

    [TestMethod]
    [DataRow("transitions-all", 145)]
    [DataRow("transitions-more", 8)]
    public void EveryEffect_IsReadAsObserved_AndMadeAgainWithTheSameElement(string deck, int slides)
    {
        List<(int Slide, string Xml, TransitionKind Kind)> rows = ReadRows(deck);
        Assert.HasCount(slides, rows);
        using Presentation presentation = Load(deck);
        Assert.HasCount(slides, presentation.Slides);
        using var made = Presentation.Create();
        foreach ((int slide, string xml, TransitionKind kind) in rows)
        {
            SlideTransition transition = presentation.Slides[slide - 1].Transition!;
            Assert.AreEqual(kind, transition.Kind, xml);
            Assert.AreEqual(TransitionSpeed.Slow, transition.Speed, xml);
            Assert.AreEqual(TimeSpan.FromSeconds(2), transition.Duration, xml);
            Slide added = made.Slides.Add(made.Masters[0].Layouts[0]);
            added.GetOrCreateTransition().Set(transition.Kind, transition.Options);
        }

        using var output = new MemoryStream();
        made.Save(output, DocumentFormat.Pptx);
        using var zip = new ZipArchive(output);
        string[] effects = [.. made.Slides.Select((_, i) => EffectOf(zip, i + 1))];
        CollectionAssert.AreEqual(rows.Select(static row => row.Xml).ToArray(), effects);
    }

    [TestMethod]
    public void Settings_AreReadAsObserved()
    {
        using Presentation presentation = Load("transition-settings");
        EffectiveTransition[] effective = [.. presentation.Slides.Select(static slide => slide.GetEffectiveTransition())];
        CollectionAssert.AreEqual(s_durations, effective.Take(4).Select(static e => e.Duration.TotalSeconds).ToArray());
        Assert.IsFalse(effective[4].AdvanceOnClick);
        Assert.AreEqual(TimeSpan.FromSeconds(7.5), effective[4].AdvanceAfter);
        var looped = (StartTransitionSound)presentation.Slides[5].Transition!.Sound!;
        var once = (StartTransitionSound)presentation.Slides[6].Transition!.Sound!;
        Assert.AreEqual(("tone-a.wav", true), (looped.Name, looped.Loop));
        Assert.AreEqual(("tone-a.wav", false), (once.Name, once.Loop));
        Assert.AreEqual(looped.Audio, once.Audio);
        Assert.IsInstanceOfType<StopPreviousSound>(presentation.Slides[7].Transition!.Sound);
        Assert.AreEqual((TransitionKind.None, TimeSpan.FromSeconds(5)), (effective[8].Kind, effective[8].AdvanceAfter));
    }

    [TestMethod]
    public void Inheritance_IsAsObserved()
    {
        using Presentation presentation = Load("transition-master");
        Slide inheriting = presentation.Slides[0];
        Assert.IsNull(inheriting.Transition);
        Assert.AreEqual((SourceLevel.Layout, TransitionKind.Push), (inheriting.GetEffectiveTransition().Source, inheriting.GetEffectiveTransition().Kind));
        Assert.AreEqual(TransitionKind.Push, presentation.Slides[1].Transition!.Kind);
        Assert.AreEqual(TransitionKind.Wipe, inheriting.Layout!.Master!.Transition!.Kind);
    }

    private static List<(int Slide, string Xml, TransitionKind Kind)> ReadRows(string deck)
    {
        string path = Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "animation", "transitions", "README.md");
        return
        [
            .. File.ReadLines(path)
                .Where(line => line.StartsWith("| " + deck + " |", StringComparison.Ordinal))
                .Select(static line => line.Split('|', StringSplitOptions.TrimEntries))
                .Select(static cells => (int.Parse(cells[2], System.Globalization.CultureInfo.InvariantCulture), cells[4].Trim('`'), Enum.Parse<TransitionKind>(cells[5]))),
        ];
    }

    private static Presentation Load(string name)
    {
        CorpusFile? file = Corpus.Query("format:pptx and not malformed").FirstOrDefault(candidate => candidate.Id == "team-authored/" + name);
        if (file is null || !file.IsCached)
        {
            Assert.Inconclusive("The deck team-authored/" + name + " is not in corpus/.cache. Fill it with: " + Corpus.FetchCommand);
        }

        return Presentation.Load(file.ReadAllBytes(), new LoadOptions { Format = DocumentFormat.Pptx });
    }

    // The effect element of the first transition of a slide part, in the short form of the table.
    private static string EffectOf(ZipArchive zip, int slide)
    {
        using Stream part = zip.GetEntry("ppt/slides/slide" + slide.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".xml")!.Open();
        XNamespace p = "http://schemas.openxmlformats.org/presentationml/2006/main";
        XElement effect = XDocument.Load(part).Descendants(p + "transition").First().Elements().First();
        return "<" + effect.GetPrefixOfNamespace(effect.Name.Namespace) + ":" + effect.Name.LocalName
            + string.Concat(effect.Attributes().Where(static a => !a.IsNamespaceDeclaration).Select(static a => " " + a.Name.LocalName + "=\"" + a.Value + "\"")) + "/>";
    }
}
