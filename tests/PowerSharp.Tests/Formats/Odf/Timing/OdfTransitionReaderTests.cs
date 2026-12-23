// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Tables;
using PowerSharp.Formats.Odf.Timing;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Odf.Media;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Odf.Timing;

/// <summary>Tests of <see cref="OdfTransitionReader"/> and <see cref="SlideTransitionTable"/> (T23.12.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-299")]
[Requirement("FR-ODP-300")]
[Requirement("FR-ODP-301")]
public sealed class OdfTransitionReaderTests
{
    private const string Wipe = "smil:type=\"barWipe\" smil:subtype=\"leftToRight\"";

    private static SlideTransition? Read(string properties, out string[] codes, string animations = "")
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(animations, properties);
        using (run)
        {
            codes = run.ShapeCodes;
            return slide.Transition;
        }
    }

    [TestMethod]
    public void Read_EveryRowOfTheTable_IsItsTransition()
    {
        foreach (SlideTransitionRow row in SlideTransitionTable.Rows)
        {
            string name = row.Type + "/" + row.Subtype;
            string properties = "smil:type=\"" + row.Type + "\"" + (row.Subtype is null ? "" : " smil:subtype=\"" + row.Subtype + "\"") + (row.IsReverse == true ? " smil:direction=\"reverse\"" : "")
                + (row.FadeColor is null ? "" : " smil:fadeColor=\"" + row.FadeColor + "\"");
            SlideTransition? transition = Read(properties, out string[] codes);
            Assert.AreEqual((row.Kind, row.Options), (transition?.Kind, transition?.Options), name);
            Assert.AreEqual(row.IsApproximated ? "PS2323" : "", string.Join(' ', codes), name);
        }
    }

    [TestMethod]
    public void Read_EveryLegacyStyle_IsItsTransition()
    {
        foreach (LegacyTransitionRow row in SlideTransitionTable.LegacyRows)
        {
            SlideTransition? transition = Read("presentation:transition-style=\"" + row.Style + "\"", out string[] codes);
            Assert.AreEqual((row.Kind, row.Options), (transition?.Kind, transition?.Options), row.Style);
            Assert.AreEqual(row.IsApproximated ? "PS2323" : "", string.Join(' ', codes), row.Style);
        }
    }

    // What LibreOffice writes for the transitions of a file of PowerPoint.
    [TestMethod]
    [DataRow("barWipe", "leftToRight", "reverse", TransitionKind.Wipe, SideDirection.Left)]
    [DataRow("barWipe", "topToBottom", "", TransitionKind.Wipe, SideDirection.Down)]
    [DataRow("pushWipe", "fromBottom", "", TransitionKind.Push, SideDirection.Up)]
    [DataRow("pushWipe", "fromTop", "", TransitionKind.Push, SideDirection.Down)]
    public void Read_SmilOfASide_MovesToTheOtherSide(string type, string subtype, string direction, TransitionKind kind, SideDirection side)
    {
        SlideTransition transition = Read("smil:type=\"" + type + "\" smil:subtype=\"" + subtype + "\" smil:direction=\"" + direction + "\"", out _)!;
        Assert.AreEqual((kind, new SideDirectionOptions(side)), (transition.Kind, transition.Options as SideDirectionOptions));
    }

    [TestMethod]
    [DataRow("#000000", TransitionKind.Fade, "")]
    [DataRow("#FFFFFF", TransitionKind.Flash, "")]
    [DataRow("#336699", TransitionKind.Fade, "PS2323")]
    public void Read_FadeOverColor_DependsOnTheColor(string color, TransitionKind kind, string expected)
    {
        SlideTransition transition = Read("smil:type=\"fade\" smil:subtype=\"fadeOverColor\" smil:fadeColor=\"" + color + "\"", out string[] codes)!;
        Assert.AreEqual(kind, transition.Kind);
        Assert.AreEqual(expected, string.Join(' ', codes));
    }

    [TestMethod]
    [DataRow("smil:type=\"starWipe\" smil:subtype=\"fivePoint\"", "type", "starWipe")]
    [DataRow("presentation:transition-style=\"explode\"", "transition-style", "explode")]
    public void Read_UnknownTransition_IsKeptAndReported(string properties, string name, string value)
    {
        (Slide slide, OdfReadRun run) = SmilRun.Read(string.Empty, properties);
        using (run)
        {
            Assert.IsNull(slide.Transition);
            Assert.AreEqual("PS2323", string.Join(' ', run.ShapeCodes));
            Assert.IsTrue(StyleNameMemory.TryGet(slide, name == "type" ? OdfNamespace.Smil : OdfNamespace.Presentation, name, out string kept));
            Assert.AreEqual(value, kept);
        }
    }

    [TestMethod]
    [DataRow("", TransitionSpeed.Medium, "")]
    [DataRow("slow", TransitionSpeed.Slow, "")]
    [DataRow("fast", TransitionSpeed.Fast, "")]
    public void Read_Speed_IsMediumWithoutOne(string speed, TransitionSpeed expected, string codes)
    {
        SlideTransition transition = Read(Wipe + (speed.Length == 0 ? "" : " presentation:transition-speed=\"" + speed + "\""), out string[] reported)!;
        Assert.AreEqual(expected, transition.Speed);
        Assert.IsNull(transition.Duration);
        Assert.AreEqual(codes, string.Join(' ', reported));
    }

    [TestMethod]
    [DataRow("presentation:transition-type=\"automatic\" presentation:duration=\"PT3.500000000S\"", 3500)]
    [DataRow("presentation:transition-type=\"automatic\" presentation:duration=\"PT00H00M04S\"", 4000)]
    [DataRow("presentation:transition-type=\"automatic\"", 0)]
    [DataRow("presentation:transition-type=\"manual\" presentation:duration=\"PT3S\"", null)]
    [DataRow("presentation:transition-type=\"semi-automatic\"", null)]
    public void Read_Advance_IsAfterTheTimeOfAnAutomaticPage(string properties, int? milliseconds)
    {
        SlideTransition? transition = Read(properties, out string[] codes);
        Assert.AreEqual(milliseconds, (int?)transition?.AdvanceAfter?.TotalMilliseconds);
        Assert.IsNull(transition?.AdvanceOnClick);
        Assert.IsEmpty(codes);
    }

    [TestMethod]
    public void Read_FilterOfThePage_HasTheExactDuration()
    {
        const string Page = "<anim:par presentation:node-type=\"timing-root\"><anim:par smil:begin=\"page.begin\"><anim:transitionFilter smil:dur=\"1.25s\" smil:type=\"pushWipe\" smil:subtype=\"fromTop\"/></anim:par></anim:par>";
        SlideTransition transition = Read(Wipe, out _, Page)!;
        Assert.AreEqual((TransitionKind.Wipe, 1.25), (transition.Kind, transition.Duration!.Value.TotalSeconds), "the style has the transition");
        (Slide slide, OdfReadRun run) = SmilRun.Read(Page);
        using (run)
        {
            Assert.AreEqual(TransitionKind.Push, slide.Transition!.Kind, "without one in the style it is the transition");
            Assert.IsNull(slide.Timing);
        }
    }

    [TestMethod]
    [DataRow("Media/bell.wav", "bell.wav", "")]
    [DataRow("Media/none.wav", null, "PS2323")]
    [DataRow("https://example.invalid/bell.wav", null, "PS2323")]
    public void Read_Sound_IsAFileOfThePackage(string href, string? name, string codes)
    {
        using var package = OdfPackageRun.Open(("Media/bell.wav", SmilRun.Wav(), "audio/wav"));
        (Slide slide, OdfReadRun run) = SmilRun.Read(string.Empty, Wipe, "<presentation:sound xlink:href=\"" + href + "\" xlink:type=\"simple\"/>", package.Read);
        var sound = slide.Transition!.Sound as StartTransitionSound;
        Assert.AreEqual(name, sound?.Name);
        Assert.AreEqual(codes, string.Join(' ', run.ShapeCodes));
    }

    [TestMethod]
    public void Read_PageWithoutTransition_HasNone()
    {
        Assert.IsNull(Read("presentation:transition-style=\"none\"", out string[] codes));
        Assert.IsEmpty(codes);
    }
}
