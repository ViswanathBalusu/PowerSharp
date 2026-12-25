// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>The states of the P0 presets at five moments (T20.28.02, TR-ANI-007). Snapshots: <c>Snapshots/PresetStateSnapshotTests.*</c>; one file for each class.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ANI-007")]
public sealed class PresetStateSnapshotTests
{
    [TestMethod]
    [DataRow("Entrance")]
    [DataRow("Exit")]
    [DataRow("Emphasis")]
    [DataRow("MotionPath")]
    public void States(string group)
    {
        var text = new StringBuilder();
        foreach ((_, string name, EffectPresetKey key) in P0Presets.All.Where(preset => preset.Group == group))
        {
            using var scene = new TestSceneEnvironment(1);
            Slide slide = scene.Presentation.Slides[0];
            AutoShape shape = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "Box", 240, 120, 480, 240);
            EffectOptions? options = key is { Class: EffectClass.MotionPath, PresetId: 0 } ? new EffectOptions { Path = MotionPath.Parse("M 0 0 L 0.25 0.1 L 0.1 0.3") } : null;
            AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, key, EffectTrigger.OnClick, options);
            var timeline = SlideTimeline.Compile(slide);

            // An effect that sets a value for the rest of the slide has no end; one second of it is enough.
            TimeSpan duration = effect.Timing.Duration ?? TimeSpan.FromSeconds(1);
            string length = effect.Timing.Duration is null ? "no end" : duration.TotalSeconds.ToString("R", CultureInfo.InvariantCulture) + " s";
            _ = text.Append(CultureInfo.InvariantCulture, $"# {name} ({key.PresetId}/{key.Subtype}), {length}\n");
            foreach (double progress in new[] { 0, 0.25, 0.5, 0.75, 1 })
            {
                StateSnapshotWriter.Write(text, timeline.Evaluate(new TimelinePosition(1, duration * progress)));
            }
        }

        Snapshot.Match(text.ToString(), group);
    }

    [TestMethod]
    public void AText_HasOnlyWhatDiffersFromTheStaticSlide_InAnyCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;

        // The tests run without the data of cultures, so this one is made here.
        var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        (other.NumberFormat.NumberDecimalSeparator, other.NumberFormat.NegativeSign) = (",", "~");
        CultureInfo.CurrentCulture = other;
        try
        {
            var moved = new TargetAnimationState { Offset = new SlidePoint(-0.25, 1.0 / 3), Rotation = Angle.FromDegrees(30), Opacity = 0.5 };
            var hidden = new TargetAnimationState { IsVisible = false };
            var state = new SlideAnimationState(new TimelinePosition(2, TimeSpan.FromMilliseconds(1500)), new Dictionary<uint, TargetAnimationState> { [7] = hidden, [3] = moved }, []);

            Assert.AreEqual("step 2 at 1.5\n  shape 3 visible offset (-0.25, 0.333333) rotation 30 opacity 0.5\n  shape 7 hidden\n", StateSnapshotWriter.Write(state));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }
}
