// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Transitions;

/// <summary>The transition model (T20.02.01, FR-ANI-300 to FR-ANI-304, FR-ANI-306, FR-ANI-312).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-300")]
[Requirement("FR-ANI-301")]
[Requirement("FR-ANI-302")]
[Requirement("FR-ANI-303")]
[Requirement("FR-ANI-304")]
[Requirement("FR-ANI-306")]
[Requirement("FR-ANI-312")]
public sealed class SlideTransitionModelTests
{
    private static readonly TransitionOptions[] s_families =
    [
        new NoTransitionOptions(), new OrientationOptions(TransitionOrientation.Vertical), new EightDirectionOptions(EightDirection.Up), new SideDirectionOptions(SideDirection.Up),
        new CornerDirectionOptions(CornerDirection.RightUp), new LeftRightOptions(LeftRightDirection.Right), new InOutOptions(InOutDirection.In), new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In),
        new ThroughBlackOptions(true), new WheelOptions(2), new RevealOptions(LeftRightDirection.Right, true), new RippleOptions(RippleOrigin.LeftUp), new GlitterOptions(SideDirection.Up, GlitterPattern.Hexagon),
        new ShredOptions(InOutDirection.Out, ShredPattern.Rectangle), new FlyThroughOptions(InOutDirection.Out, true), new PresetTransitionOptions(true, true), new MorphOptions(MorphGranularity.ByWord),
        new UnknownTransitionOptions("x", "y"),
    ];

    private static List<(string Xml, TransitionKind Kind, TransitionOptions Options)> AllCases()
    {
        return [.. TransitionCases.Ecma(), .. TransitionCases.PowerPoint2010(), .. TransitionCases.PowerPoint2012(), .. TransitionCases.Morph()];
    }

    [TestMethod]
    public void Kinds_AreFiftySevenAndUnknown()
    {
        Assert.HasCount(58, Enum.GetValues<TransitionKind>());
        Assert.HasCount(56, AllCases().Select(static c => c.Kind).Distinct());
    }

    [TestMethod]
    public void EveryKind_TakesTheOptionsOfItsFamilyOnly()
    {
        using Presentation presentation = AnimationDeck.Create();
        SlideTransition transition = presentation.Slides[0].GetOrCreateTransition();
        foreach (IGrouping<TransitionKind, (string Xml, TransitionKind Kind, TransitionOptions Options)> group in AllCases().GroupBy(static c => c.Kind))
        {
            Type family = group.First().Options.GetType();
            foreach (TransitionOptions options in s_families)
            {
                if (options.GetType() == family)
                {
                    transition.Set(group.Key, options);
                    Assert.AreEqual(options, transition.Options);
                }
                else
                {
                    Assert.ThrowsExactly<ArgumentException>(() => transition.Set(group.Key, options), group.Key + " " + options);
                }
            }
        }

        Assert.ThrowsExactly<ArgumentException>(() => transition.Set(TransitionKind.None, new WheelOptions(1)));
        Assert.ThrowsExactly<ArgumentException>(() => transition.Set(TransitionKind.Unknown));
        Assert.ThrowsExactly<ArgumentException>(() => transition.Set(TransitionKind.Push, new SideDirectionOptions((SideDirection)9)));
    }

    // The options that a file without attributes has: the case without " dir=" and so on, or the token that PowerPoint always writes.
    [TestMethod]
    [DataRow(TransitionKind.Blinds, 0)]
    [DataRow(TransitionKind.Zoom, 1)]
    [DataRow(TransitionKind.Warp, 1)]
    [DataRow(TransitionKind.Pan, 0)]
    [DataRow(TransitionKind.Doors, 0)]
    [DataRow(TransitionKind.Switch, 1)]
    [DataRow(TransitionKind.Ferris, 0)]
    public void Defaults_AreThoseOfPowerPoint(TransitionKind kind, int expected)
    {
        using Presentation presentation = AnimationDeck.Create();
        SlideTransition transition = presentation.Slides[0].GetOrCreateTransition();
        transition.Set(kind);
        int actual = transition.Options switch
        {
            OrientationOptions o => (int)o.Orientation,
            InOutOptions o => (int)o.Direction,
            SideDirectionOptions o => (int)o.Direction,
            LeftRightOptions o => (int)o.Direction,
            _ => -1,
        };
        Assert.AreEqual(expected, actual);
    }

    [TestMethod]
    public void Ranges_AreChecked()
    {
        using Presentation presentation = AnimationDeck.Create();
        SlideTransition transition = presentation.Slides[0].GetOrCreateTransition();
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new WheelOptions(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(static () => new WheelOptions(33));
        Assert.AreEqual(32, new WheelOptions(32).Spokes);
        transition.Duration = TimeSpan.FromMilliseconds(59_990);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => transition.Duration = TimeSpan.FromMilliseconds(59_991));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => transition.Duration = TimeSpan.FromMilliseconds(-1));
        transition.AdvanceAfter = TimeSpan.FromMilliseconds(86_399_990);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => transition.AdvanceAfter = TimeSpan.FromMilliseconds(86_399_991));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => transition.Speed = (TransitionSpeed)7);
        transition.Duration = TimeSpan.FromTicks(12_345_678);
        Assert.AreEqual(TimeSpan.FromMilliseconds(1235), transition.Duration);
    }

    [TestMethod]
    public void EveryChange_IsOneVersion_AndTheSameValueNone()
    {
        using Presentation presentation = AnimationDeck.Create();
        Slide slide = presentation.Slides[0];
        Assert.IsNull(slide.Transition);
        Check(() => slide.GetOrCreateTransition(), true);
        SlideTransition transition = slide.Transition!;
        Assert.AreSame(transition, slide.GetOrCreateTransition());
        Check(() => transition.Set(TransitionKind.Push), true);
        Check(() => transition.Set(TransitionKind.Push), false);
        Check(() => transition.Speed = TransitionSpeed.Slow, true);
        Check(() => transition.Duration = TimeSpan.FromSeconds(1), true);
        Check(() => transition.AdvanceOnClick = false, true);
        Check(() => transition.AdvanceAfter = TimeSpan.FromSeconds(1), true);
        Check(() => transition.Sound = new StopPreviousSound(), true);
        Check(() => transition.Sound = new StopPreviousSound(), false);

        void Check(Action change, bool counts)
        {
            long before = presentation.Version;
            change();
            Assert.AreEqual(counts ? before + 1 : before, presentation.Version);
        }
    }
}
