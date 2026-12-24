// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Tests.Formats.Ppt.Writer;

/// <summary>Transitions and what later ones become (T22.21.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TransitionWriterTests
{
    private static readonly TransitionKind[] s_oriented = [TransitionKind.Blinds, TransitionKind.Checker, TransitionKind.Comb, TransitionKind.RandomBar];
    private static readonly int[] s_spokes = [1, 2, 3, 4, 8];

    public static IEnumerable<object[]> Kinds()
    {
        return Enum.GetValues<TransitionKind>().Where(static kind => kind is not (TransitionKind.None or TransitionKind.Unknown)).Select(static kind => new object[] { kind });
    }

    [TestMethod]
    [Requirement("FR-PPT-361")]
    [DynamicData(nameof(Kinds))]
    public void EveryKind_IsWritten_AndOnlyLaterOnesAreReported(TransitionKind kind)
    {
        var presentation = Presentation.Create();
        SlideTransition transition = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).GetOrCreateTransition();
        transition.Set(kind);
        LegacyTransition row = TransitionDowngradeTable.Find(kind, transition.Options);

        var written = WrittenPpt.Write(presentation);
        ConversionReport report = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt).Report;

        SlideTransition again = written.Presentation.Slides[0].Transition!;
        bool isOld = TransitionFallbacks.IsEcma(kind);
        Assert.AreEqual(isOld, row.IsExact);
        Assert.IsNotEmpty(row.Evidence);
        Assert.AreEqual(!isOld, report.Losses.Any(static loss => loss.Code == "PS2247" && loss.Feature == "transition.kind"));
        if (isOld)
        {
            Assert.AreEqual((kind, transition.Options), (again.Kind, again.Options));
        }
        else
        {
            Assert.IsTrue(TransitionFallbacks.IsEcma(again.Kind) && again.Kind != TransitionKind.None);
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-361")]
    public void EveryDirection_IsReadBack()
    {
        var presentation = Presentation.Create();
        (TransitionKind Kind, TransitionOptions Options)[] items =
        [
            .. Enum.GetValues<EightDirection>().Select(static d => (TransitionKind.Cover, (TransitionOptions)new EightDirectionOptions(d))),
            .. Enum.GetValues<EightDirection>().Select(static d => (TransitionKind.Pull, (TransitionOptions)new EightDirectionOptions(d))),
            .. Enum.GetValues<SideDirection>().Select(static d => (TransitionKind.Push, (TransitionOptions)new SideDirectionOptions(d))),
            .. Enum.GetValues<SideDirection>().Select(static d => (TransitionKind.Wipe, (TransitionOptions)new SideDirectionOptions(d))),
            .. Enum.GetValues<CornerDirection>().Select(static d => (TransitionKind.Strips, (TransitionOptions)new CornerDirectionOptions(d))),
            .. s_oriented.Select(static k => (k, (TransitionOptions)new OrientationOptions(TransitionOrientation.Vertical))),
            .. s_spokes.Select(static n => (TransitionKind.Wheel, (TransitionOptions)new WheelOptions(n))),
            (TransitionKind.Zoom, new InOutOptions(InOutDirection.In)),
            (TransitionKind.Cut, new ThroughBlackOptions(true)),
            (TransitionKind.Fade, new ThroughBlackOptions(true)),
            (TransitionKind.Split, new SplitOptions(TransitionOrientation.Horizontal, InOutDirection.In)),
            (TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.In)),
            (TransitionKind.Split, new SplitOptions(TransitionOrientation.Vertical, InOutDirection.Out)),
        ];
        foreach ((TransitionKind kind, TransitionOptions options) in items)
        {
            presentation.Slides.Add(presentation.Masters[0].Layouts[0]).GetOrCreateTransition().Set(kind, options);
        }

        Presentation again = WrittenPpt.Write(presentation).Presentation;

        for (int i = 0; i < items.Length; i++)
        {
            SlideTransition transition = again.Slides[i].Transition!;
            Assert.AreEqual(items[i], (transition.Kind, transition.Options));
        }
    }

    [TestMethod]
    [Requirement("FR-PPT-201")]
    public void SpeedAndTimes_AreReadBack()
    {
        var presentation = Presentation.Create();
        SlideTransition transition = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).GetOrCreateTransition();
        transition.Set(TransitionKind.Wipe);
        transition.Speed = TransitionSpeed.Medium;
        transition.AdvanceOnClick = false;
        transition.AdvanceAfter = TimeSpan.FromSeconds(7);
        transition.Sound = new StopPreviousSound();

        SlideTransition again = WrittenPpt.Write(presentation).Presentation.Slides[0].Transition!;

        Assert.AreEqual((TransitionSpeed.Medium, false, TimeSpan.FromSeconds(7)), (again.Speed, again.AdvanceOnClick, again.AdvanceAfter));
        _ = Assert.IsInstanceOfType<StopPreviousSound>(again.Sound);
    }

    [TestMethod]
    [Requirement("FR-PPT-361")]
    public void DurationBesideTheSpeeds_IsReported()
    {
        var presentation = Presentation.Create();
        SlideTransition transition = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).GetOrCreateTransition();
        transition.Set(TransitionKind.Wipe);
        transition.Duration = TimeSpan.FromSeconds(4);

        ConversionReport report = PptConversionPlanner.Default.Plan(presentation, new PptSaveOptions(), DocumentFormat.Ppt).Report;

        Assert.AreEqual("transition.duration", report.Losses.Single(static loss => loss.Code == "PS2247").Feature);
        Assert.AreEqual(TransitionSpeed.Slow, WrittenPpt.Write(presentation).Presentation.Slides[0].Transition!.GetEffective().Speed);
    }
}
