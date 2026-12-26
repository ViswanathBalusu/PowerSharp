// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Graphics;
using PowerSharp.Imaging;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Raster;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>The transitions of the player beside those of <see cref="TransitionComposer"/> (T30.16.02).</summary>
[TestClass]
[TestCategory(TestCategories.Slow)]
[Requirement("FR-WEB-168")]
[Requirement("RR-WEB-003")]
public sealed class PlayerTransitionTests
{
    internal const double MinSsim = 0.95;

    public required TestContext TestContext { get; set; }

    internal static IEnumerable<object[]> Kinds
    {
        get
        {
            TransitionOptions[] sides = [.. Enum.GetValues<SideDirection>().Select(static side => new SideDirectionOptions(side))];
            TransitionOptions[] eight = [.. Enum.GetValues<EightDirection>().Select(static side => new EightDirectionOptions(side))];
            TransitionOptions[] bars = [new OrientationOptions(TransitionOrientation.Horizontal), new OrientationOptions(TransitionOrientation.Vertical)];
            TransitionOptions[] inOut = [new InOutOptions(InOutDirection.In), new InOutOptions(InOutDirection.Out)];
            TransitionOptions[] black = [new ThroughBlackOptions(false), new ThroughBlackOptions(true)];
            TransitionOptions[] splits = [.. bars.Cast<OrientationOptions>().SelectMany(bar => inOut.Cast<InOutOptions>().Select(way => new SplitOptions(bar.Orientation, way.Direction)))];
            TransitionOptions[] reveals = [.. Enum.GetValues<LeftRightDirection>().SelectMany(static side => new[] { new RevealOptions(side, false), new RevealOptions(side, true) })];
            (TransitionKind Kind, TransitionOptions[] Options)[] all =
            [
                (TransitionKind.Cut, black), (TransitionKind.Fade, black), (TransitionKind.Push, sides), (TransitionKind.Wipe, sides), (TransitionKind.Cover, eight), (TransitionKind.Pull, eight), (TransitionKind.Split, splits),
                (TransitionKind.Reveal, reveals), (TransitionKind.Zoom, inOut), (TransitionKind.Circle, []), (TransitionKind.Diamond, []), (TransitionKind.Plus, []), (TransitionKind.RandomBar, bars), (TransitionKind.Wedge, []),
                (TransitionKind.Wheel, []), (TransitionKind.WheelReverse, []), (TransitionKind.Dissolve, []),
            ];
            return all.Select(static item => new object[] { item.Kind, item.Options });
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow, CooperativeCancellation = true)]
    [DynamicData(nameof(Kinds))]
    public async Task Frames_AreThoseOfTheComposer(TransitionKind kind, TransitionOptions[] options)
    {
        CancellationToken ct = TestContext.CancellationToken;
        var failures = new List<string>();
        foreach (TransitionOptions? option in options.Length == 0 ? new TransitionOptions?[1] : options)
        {
            using Presentation deck = CreateDeck();
            SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
            transition.Set(kind, option);
            transition.Duration = TimeSpan.FromSeconds(1);
            await using BrowserPage page = await BrowserPage.OpenAsync(Html5Deck.Export(deck, new Html5ExportOptions { Player = new Html5PlayerOptions { Controls = false } }), ct);
            await page.KeyAsync("ArrowRight", ct);
            foreach (double progress in (double[])[0.25, 0.5, 0.75])
            {
                await page.TickAsync(250, ct);
                RgbaImage shown = await page.CaptureAsync(ct);
                double ssim = Ssim.Compute(ExpectedFrame(deck, progress, ct), shown, background: 0);
                if (!(ssim >= MinSsim))
                {
                    failures.Add(FormattableString.Invariant($"{kind} {option} at {progress}: {ssim:0.0000}"));
                }
            }

            // The last quarter ends it, and nothing of it is left.
            await page.TickAsync(250, ct);
            Assert.AreEqual("0 none block", await page.EvalAsync("document.querySelector('.ps-stage').getAnimations({subtree:true}).length+' '+[...document.querySelectorAll('.ps-slide')].map(s=>getComputedStyle(s).display).join(' ')", ct));
        }

        Assert.IsEmpty(failures, string.Join("\n", failures));
    }

    /// <summary>Draws the frame of the composer for the transition to the second slide.</summary>
    internal static RgbaImage ExpectedFrame(Presentation deck, double progress, CancellationToken ct)
    {
        RenderOptions rendering = HtmlDeck.Hermetic();
        DisplayList from = deck.Slides[0].BuildDisplayList(rendering, ct);
        DisplayList to = deck.Slides[1].BuildDisplayList(rendering, ct);
        DisplayList frame = TransitionComposer.Compose(deck.Slides[1].GetEffectiveTransition(), progress, from, to);

        // A list that is the slide itself has no command for its background.
        if (ReferenceEquals(frame, to))
        {
            using Presentation fade = CreateDeck();
            fade.Slides[1].GetOrCreateTransition().Set(TransitionKind.Fade);
            frame = TransitionComposer.Compose(fade.Slides[1].GetEffectiveTransition(), 1 - 1e-9, from, to);
        }

        using RasterImage drawn = new ManagedRasterBackend().Rasterize(frame, new PixelSize(960, 540), ct);
        return Html5Deck.ToRgba(drawn);
    }

    // Two slides that differ everywhere, with edges that show where the front of a transition is.
    internal static Presentation CreateDeck()
    {
        Presentation deck = HtmlDeck.Create([], []);
        for (int i = 0; i < 2; i++)
        {
            Slide slide = deck.Slides[i];
            slide.Background.Properties = new BackgroundProperties(Fill.Solid(i == 0 ? ColorSpec.FromSrgb(30, 60, 110) : ColorSpec.FromSrgb(250, 235, 200)));
            for (int k = 0; k < 6; k++)
            {
                slide.Shapes.Shapes.AddAutoShape(i == 0 ? PresetShape.Rectangle : PresetShape.Ellipse, HtmlDeck.Box(40 + (150 * k), 60 + (60 * ((k + i) % 6)), 120, 100)).Format.Fill =
                    Fill.Solid(i == 0 ? ColorSpec.FromSrgb(240, (byte)(40 * k), 60) : ColorSpec.FromSrgb(20, 120, (byte)(40 * k)));
            }
        }

        return deck;
    }
}
