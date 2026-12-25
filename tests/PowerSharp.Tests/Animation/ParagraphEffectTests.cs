// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Animation;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.RichText;
using PowerSharp.Testing;
using static PowerSharp.Tests.Animation.BuildDeck;

namespace PowerSharp.Tests.Animation;

[TestClass]
public sealed class ParagraphEffectTests
{
    // The object model of PowerPoint 16.0 build 20625 leaves the kind of the build out, and PowerPoint then opens its own file with an effect of the whole text; with build="p" the paragraph stays.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-ANI-144")]
    [Requirement("SR-ANI-210")]
    public void AnEffectOfAParagraph_HasAGroupOfItsOwn()
    {
        Compare(2, static words => words switch
        {
            ["paragraph", { } number] => (slide, preset) => slide.Timing!.MainSequence.AddEffect(Shape(slide).TextBody!.Paragraphs[Number(number) - 1], preset, EffectTrigger.OnClick),
            ["paragraph", "1", "and", "3"] => static (slide, preset) =>
            {
                _ = slide.Timing!.MainSequence.AddEffect(Shape(slide).TextBody!.Paragraphs[0], preset, EffectTrigger.OnClick);
                _ = slide.Timing!.MainSequence.AddEffect(Shape(slide).TextBody!.Paragraphs[2], preset, EffectTrigger.AfterPrevious);
            }
            ,
            _ => null,
        }, static timing =>
        {
            foreach (XElement entry in timing.Descendants(TimingXml.P + "bldP"))
            {
                Assert.IsNull(entry.Attribute("build"));
                entry.SetAttributeValue("build", "p");
            }
        });
    }

    [TestMethod]
    [Requirement("FR-ANI-190")]
    public void TheBuildsOfAShape_AreReadFromTheirEntries()
    {
        using Presentation presentation = TargetDeck.Create();
        Slide slide = presentation.Slides[0];
        MainSequence sequence = slide.GetOrCreateTiming().MainSequence;
        AnimationEffect whole = sequence.AddEffect(slide.Shapes.FindById(2)!, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
        AnimationEffect one = sequence.AddEffect(TargetDeck.Text(presentation).Paragraphs[2], EffectPresets.Resolve(EffectType.Spin), EffectTrigger.OnClick);

        Assert.AreEqual((TextBuildKind.AsOneObject, (int?)null), (whole.TextBuild!.Kind, whole.TextBuild.Level));
        Assert.AreEqual(TextBuildKind.Custom, one.TextBuild!.Kind);
        Assert.HasCount(2, slide.Timing!.GetTextBuilds(slide.Shapes.FindById(2)!));
        Assert.AreEqual(whole.TextBuild, slide.Timing.TextBuilds[0]);
        Assert.AreSame(slide.Shapes.FindById(2), whole.TextBuild.Shape);
        Assert.AreEqual(one, one.TextBuild.Effects.Single());
        Assert.AreEqual(one, sequence.GetEffects(TargetDeck.Text(presentation).Paragraphs[2]).Single());

        whole.TextBuild.ShowAllParagraphsAtOnce();
        Assert.AreEqual((TextBuildKind.AllParagraphsAtOnce, 4), (whole.TextBuild.Kind, whole.TextBuild.Effects.Count));
        Assert.IsEmpty(slide.Timing.GetTextBuilds(slide.Shapes.FindById(7)!));
    }

    [TestMethod]
    public void AParagraphWithoutAPlaceOrText_IsRefused()
    {
        using Presentation presentation = TargetDeck.Create();
        MainSequence sequence = presentation.Slides[0].GetOrCreateTiming().MainSequence;
        TextBody body = TargetDeck.Text(presentation);
        Paragraph empty = body.InsertParagraph(4);
        long version = presentation.Version;

        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(new Paragraph(), EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick));
        _ = Assert.ThrowsExactly<ArgumentException>(() => sequence.AddEffect(empty, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick));
        Assert.AreEqual(version, presentation.Version);
    }
}
