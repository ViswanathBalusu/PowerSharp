// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Odf.Timing;

/// <summary>Tests of <see cref="SmilTargetResolver"/> (T23.12.04): targets, the build list, and what refers to nothing.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-295")]
[Requirement("FR-ODP-297")]
[Requirement("FR-ODP-298")]
public sealed class SmilTargetResolverTests
{
    private const string Fade = " presentation:preset-class=\"entrance\" presentation:preset-id=\"ooo-entrance-appear\"";

    private static string Paragraph(string id, string nodeType = "on-click")
    {
        return SmilRun.Effect(SmilRun.Appear(id), "presentation:node-type=\"" + nodeType + "\"" + Fade);
    }

    [TestMethod]
    [DataRow("a", "", "shape")]
    [DataRow("a", " anim:sub-item=\"whole\"", "shape")]
    [DataRow("a", " anim:sub-item=\"background\"", "background")]
    [DataRow("a", " anim:sub-item=\"text\"", "text")]
    [DataRow("p1", "", "1-1")]
    [DataRow("p2", "", "2-2")]
    [DataRow("page", "", "slide")]
    public void Resolve_Element_IsTheTarget(string id, string subItem, string expected)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear(id, subItem))));
        using (run)
        {
            AnimationTarget? target = SmilRun.EffectsOf(slide).Single().Children.OfType<SetBehavior>().Single().Target;
            string actual = target switch
            {
                SlideTarget => "slide",
                ShapeTarget { Sub: null } => "shape",
                ShapeTarget { Sub: BackgroundSubTarget } => "background",
                ShapeTarget { Sub: { } sub } when sub.Equals(TextTargets.WholeText) => "text",
                ShapeTarget { Sub: ParagraphRangeSubTarget range } => FormattableString.Invariant($"{range.Start}-{range.End}"),
                _ => "?",
            };
            Assert.AreEqual(expected, actual);
            Assert.IsEmpty(run.ShapeCodes);
        }
    }

    [TestMethod]
    public void Resolve_NothingWithTheId_DropsTheBehaviorAndItsEmptyContainers()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear("gone")) + SmilRun.Effect(SmilRun.Appear())));
        using (run)
        {
            Assert.HasCount(1, slide.Timing!.Root.Children[0].Children);
            Assert.HasCount(1, SmilRun.EffectsOf(slide));
            Assert.AreEqual("PS2321", string.Join(' ', run.ShapeCodes));
        }
    }

    [TestMethod]
    public void Resolve_OneOfTwoBehaviorsWithoutTarget_KeepsTheEffect()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear("gone") + SmilRun.Appear())));
        using (run)
        {
            Assert.HasCount(1, SmilRun.EffectsOf(slide).Single().Children);
        }
    }

    [TestMethod]
    public void DeriveBuilds_ParagraphByParagraph_IsOneBuildByParagraph()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(Paragraph("p0") + Paragraph("p1") + Paragraph("p2")));
        using (run)
        {
            var build = (ParagraphBuild)slide.Timing!.Builds.Single();
            Assert.AreEqual((slide.Shapes.Shapes[0].Id, ParagraphBuildKind.Paragraph, 0u), (build.ShapeId, build.Build, build.GroupId));
            Assert.IsNull(build.AnimateBackground);
            Assert.IsNull(build.Reverse);
            Assert.AreEqual("0 0 0", string.Join(' ', SmilRun.EffectsOf(slide).Select(static effect => effect.Timing.GroupId)));
        }
    }

    [TestMethod]
    public void DeriveBuilds_ParagraphsTogether_AreAllAtOnce()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(Paragraph("p0") + Paragraph("p1", "with-previous") + Paragraph("p2", "with-previous")));
        using (run)
        {
            Assert.AreEqual(ParagraphBuildKind.AllAtOnce, ((ParagraphBuild)slide.Timing!.Builds.Single()).Build);
        }
    }

    [TestMethod]
    public void DeriveBuilds_LastParagraphFirst_IsReversed()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(Paragraph("p2") + Paragraph("p1") + Paragraph("p0")));
        using (run)
        {
            Assert.IsTrue(((ParagraphBuild)slide.Timing!.Builds.Single()).Reverse);
        }
    }

    [TestMethod]
    public void DeriveBuilds_BackgroundAndParagraphs_AnimatesTheBackground()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(SmilRun.Effect(SmilRun.Appear("a", " anim:sub-item=\"background\"")) + Paragraph("p0") + Paragraph("p1")));
        using (run)
        {
            Assert.IsTrue(((ParagraphBuild)slide.Timing!.Builds.Single()).AnimateBackground);
        }
    }

    [TestMethod]
    public void DeriveBuilds_SameParagraphTwice_AreTwoGroups()
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(SmilRun.Main_(Paragraph("p0") + Paragraph("p1") + Paragraph("p0")));
        using (run)
        {
            Assert.AreEqual("0 0 1", string.Join(' ', SmilRun.EffectsOf(slide).Select(static effect => effect.Timing.GroupId)));
            Assert.HasCount(2, slide.Timing!.Builds);
        }
    }
}
