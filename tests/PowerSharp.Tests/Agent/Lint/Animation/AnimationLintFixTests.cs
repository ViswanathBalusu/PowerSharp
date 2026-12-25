// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Agent.Lint.Animations;

/// <summary>The operations that a rule suggests, applied, leave the deck without its findings (FR-ANI-950).</summary>
[TestClass]
public sealed class AnimationLintFixTests
{
    [TestMethod]
    [DataRow("PSL2002")]
    [DataRow("PSL2003")]
    [DataRow("PSL2004")]
    [DataRow("PSL2005")]
    [DataRow("PSL2007")]
    [DataRow("PSL2008")]
    [DataRow("PSL2009")]
    [DataRow("PSL2010")]
    [DataRow("PSL2012")]
    [DataRow("PSL2013")]
    [DataRow("PSL2014")]
    public void TheSuggestedOperations_Fix(string rule)
    {
        using var deck = new AnimationViewDeck();
        Break(deck, rule);
        using Presentation presentation = rule == "PSL2005" ? Dangling(deck) : ObjectDecks.Load(ObjectDecks.Save(deck.Presentation));
        LintFinding[] findings = AnimationLints.Run(presentation, rule);
        Assert.IsNotEmpty(findings, "The deck does not break the rule.");

        foreach (LintFinding finding in findings)
        {
            Assert.IsNotEmpty(finding.SuggestedOps);
            ApplyResult result = presentation.Apply(finding.SuggestedOps, new ApplyOptions());
            Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("; ", result.Errors));
        }

        Assert.IsEmpty(AnimationLints.Run(presentation, rule));
    }

    // The typed API removes the effects of a shape with it, so the target is changed in the saved slide.
    private static Presentation Dangling(AnimationViewDeck deck)
    {
        using var stream = new MemoryStream();
        stream.Write(ObjectDecks.Save(deck.Presentation));
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
        {
            ZipArchiveEntry entry = zip.GetEntry("ppt/slides/slide1.xml")!;
            string xml;
            using (var reader = new StreamReader(entry.Open()))
            {
                xml = reader.ReadToEnd();
            }

            using Stream target = entry.Open();
            target.SetLength(0);
            target.Write(Encoding.UTF8.GetBytes(xml.Replace("spid=\"3\"", "spid=\"99\"", StringComparison.Ordinal)));
        }

        return ObjectDecks.Load(stream.ToArray());
    }

    private static void Break(AnimationViewDeck deck, string rule)
    {
        MainSequence main = deck.Slide.Timing!.MainSequence;
        switch (rule)
        {
            case "PSL2002":
                main.Effects[0].Timing.Duration = TimeSpan.FromSeconds(30);
                break;
            case "PSL2003":
                _ = deck.Presentation.Slides.Add(deck.Presentation.Masters[0].Layouts[6]);
                break;
            case "PSL2004":
                deck.First.TextBody!.Paragraphs[0].Text = string.Join(' ', Enumerable.Repeat("word", 40));
                break;
            case "PSL2005":
                break;
            case "PSL2007":
                deck.Slide.Transition!.Set(TransitionKind.Morph);
                break;
            case "PSL2008":
                _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("fade", EffectClass.Exit), EffectTrigger.OnClick);
                _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("fade"), EffectTrigger.OnClick);
                break;
            case "PSL2009":
                deck.Second.IsHidden = true;
                break;
            case "PSL2010":
                deck.Button.IsHidden = true;
                break;
            case "PSL2012":
                main.Effects[0].Timing.Duration = TimeSpan.FromSeconds(20);
                break;
            case "PSL2013":
                main.Effects[0].Timing.Repeat = EffectRepeat.UntilEndOfSlide;
                break;
            default:
                _ = main.AddEffect(deck.Button, AnimationViewDeck.Named("appear"), EffectTrigger.OnClick);
                _ = main.AddEffect(deck.Second, AnimationViewDeck.Named("appear"), EffectTrigger.OnClick);
                break;
        }
    }
}
