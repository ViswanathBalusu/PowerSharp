// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Animation;
using PowerSharp.Graphics;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Animation.Transitions;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Testing.Fonts;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Animation;
using PowerSharp.Transitions;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>
/// The states of animations and the frames of transitions are the same bits everywhere (T20.28.05, TR-ANI-013, NFR-ANI-007). The job "test" of <c>.github/workflows/ci.yml</c> runs these tests on every Tier 1 RID, and each
/// compares with the same committed hashes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-ANI-013")]
[Requirement("NFR-ANI-007")]
public sealed class DeterminismTests
{
    private static readonly double[] s_moments = [0, 0.25, 0.5, 0.75, 1];

    public static IEnumerable<string> Decks()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(Corpus.Default.RepositoryRoot, "corpus", "animation", "manifest.json")));
        return [.. manifest.RootElement.GetProperty("files").EnumerateArray().Select(static file => file.GetProperty("id").GetString()!.Split('/')[1])];
    }

    [TestMethod]
    public void StatesOfThePresets_HaveTheCommittedHashes()
    {
        var text = new StringBuilder();
        foreach ((string group, string name, EffectPresetKey key) in P0Presets.All)
        {
            using var scene = new TestSceneEnvironment(1);
            Slide slide = scene.Presentation.Slides[0];
            AutoShape shape = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "Box", 100, 70, 333, 211);
            EffectOptions? options = key is { Class: EffectClass.MotionPath, PresetId: 0 } ? new EffectOptions { Path = MotionPath.Parse("M 0 0 C 0.1 0.2 0.3 0.1 0.25 0.3") } : null;
            AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(shape, key, EffectTrigger.OnClick, options);
            effect.Timing.Accelerate = Primitives.Ratio.FromFraction(0.3);
            TimeSpan duration = effect.Timing.Duration ?? TimeSpan.FromSeconds(1);
            var timeline = SlideTimeline.Compile(slide);
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            foreach (double progress in s_moments)
            {
                StateSnapshotWriter.Append(hash, timeline.Evaluate(new TimelinePosition(1, duration * progress)));
            }

            _ = text.Append(CultureInfo.InvariantCulture, $"{group} {name}: {Text(hash)}\n");
        }

        Snapshot.Match(text.ToString());
    }

    [TestMethod]
    public void FramesOfTheTransitions_HaveTheCommittedHashes()
    {
        var text = new StringBuilder();
        foreach ((_, TransitionKind kind, TransitionOptions options) in TransitionCases.Ecma().Concat(TransitionCases.PowerPoint2010()).Concat(TransitionCases.PowerPoint2012()))
        {
            IEnumerable<string> hashes = s_moments[1..4].Select(progress => TransitionComposer.Compose(kind, options, progress, TransitionProbe.Outgoing, TransitionProbe.Incoming, new TransitionComposeOptions { Seed = 7 }).ContentHash.ToString("x32", CultureInfo.InvariantCulture));
            _ = text.Append(CultureInfo.InvariantCulture, $"{kind} {options}: {string.Join(' ', hashes)}\n");
        }

        Snapshot.Match(text.ToString());
    }

    [TestMethod]
    [DynamicData(nameof(Decks))]
    [Timeout(120_000)]
    public void StatesAndPagesOfTheCorpus_HaveTheCommittedHashes(string name)
    {
        using var presentation = Presentation.Load(ReferenceFrames.Read("team-authored/" + name));
        using var states = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        using var pages = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        int count = 0;
        for (int i = 0; i < presentation.Slides.Count; i++)
        {
            var timeline = SlideTimeline.Compile(presentation.Slides[i]);
            if (!timeline.HasAnimations)
            {
                continue;
            }

            count++;
            for (int step = 0; step <= timeline.ClickCount; step++)
            {
                TimeSpan duration = timeline.GetStepDuration(step).Time is { } time && time < TimeSpan.FromSeconds(10) ? time : TimeSpan.FromSeconds(10);
                foreach (double progress in s_moments)
                {
                    SlideAnimationState state = timeline.Evaluate(new TimelinePosition(step, duration * progress));
                    StateSnapshotWriter.Append(states, state);

                    // The first slides are drawn too, in the middle of their first click.
                    if (count <= 20 && step == Math.Min(1, timeline.ClickCount) && progress == 0.5)
                    {
                        using var session = RenderSession.Create(presentation, new RenderOptions { AnimationState = state }, TestFonts.Provider);
                        pages.AppendData(Encoding.UTF8.GetBytes(session.BuildPage(session.GetPages(PageSelection.AllSlides)[i]).DisplayList.ContentHash.ToString("x32", CultureInfo.InvariantCulture)));
                    }
                }
            }
        }

        Snapshot.Match($"slides {count}\nstates {Text(states)}\npages {Text(pages)}\n", name);
    }

    private static string Text(IncrementalHash hash)
    {
        return Convert.ToHexStringLower(hash.GetHashAndReset().AsSpan(0, 16));
    }
}
