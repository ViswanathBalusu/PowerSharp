// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using PowerSharp.Animation;
using PowerSharp.Export.Svg.Tests.Visual;
using PowerSharp.Export.Web.Tests.Html5;
using PowerSharp.Testing;
using PowerSharp.Testing.Imaging;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Visual;

/// <summary>
/// The show of the HTML5 export at sampled times in Chromium, Firefox and WebKit, beside the timeline engine and the composer of transitions (T30.27.02). The clock of the page is that of the
/// tests of the player: it stands still until the test moves it, so that the speed of the computer has no part in the results.
/// </summary>
[TestClass]
[DoNotParallelize]
[TestCategory(TestCategories.Visual)]
[Requirement("TR-WEB-006")]
public sealed class Html5TimingTests
{
    private const double Frame = 1000 / 60.0;
    private const int Samples = 24;

    // Where the middle of the shape is, how it is turned and sized, and how much of it shows. A transform of a layer is about the origin that its style names.
    private const string Look = """
        (() => {
          const layer = document.querySelector('[data-layer="TARGET"]');
          const style = getComputedStyle(layer);
          const matrix = new DOMMatrix(style.transform === 'none' ? '' : style.transform);
          const [x, y] = style.transformOrigin.split(' ').map(parseFloat);
          const place = matrix.transformPoint(new DOMPoint(150 - x, 130 - y));
          return JSON.stringify([place.x + x - 150, place.y + y - 130, Math.atan2(matrix.b, matrix.a) * 180 / Math.PI, Math.hypot(matrix.a, matrix.b), Math.hypot(matrix.c, matrix.d), Number(style.opacity), style.visibility === 'visible' ? 1 : 0]);
        })()
        """;

    private static readonly string[] s_names = ["x", "y", "turn", "width", "height", "opacity", "visibility"];

    // Section 6.14: 0.5 px, 0.5 degrees, 1 percent. A size is compared as a factor.
    private static readonly double[] s_tolerances = [0.5, 0.5, 0.5, 0.01, 0.01, 0.01, 0];

    public required TestContext TestContext { get; set; }

    private static (EffectType Type, EffectClass Class)[] Effects =>
    [
        (EffectType.Appear, EffectClass.Entrance), (EffectType.Fade, EffectClass.Entrance), (EffectType.Fly, EffectClass.Entrance), (EffectType.Bounce, EffectClass.Entrance), (EffectType.Boomerang, EffectClass.Entrance),
        (EffectType.Spin, EffectClass.Emphasis), (EffectType.Teeter, EffectClass.Emphasis), (EffectType.GrowShrink, EffectClass.Emphasis), (EffectType.PathHeart, EffectClass.MotionPath),
        (EffectType.Fade, EffectClass.Exit), (EffectType.Fly, EffectClass.Exit),
    ];

    [TestMethod]
    [Timeout(300_000, CooperativeCancellation = true)]
    [Requirement("RR-WEB-002")]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Layers_HaveTheStateOfTheEngine(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        await browser.PreloadAsync(BrowserPage.Clock, ct);
        var failures = new List<string>();
        var report = new StringBuilder("# Animated layers in " + engine + " against the timeline engine\n\n| Effect | Largest difference | Of |\n|---|---|---|\n");
        foreach ((EffectType type, EffectClass effectClass) in Effects)
        {
            using Presentation deck = Html5Deck.Create(1);
            _ = Html5Deck.Add(deck, 0, 0, EffectPresets.Resolve(type, effectClass: effectClass), ms: 1000);
            string page = Html5Deck.Export(deck, Plain);
            JsonNode effect = Html5Deck.EffectOf(Html5Deck.ReadData(page), 0, 1);
            string look = Look.Replace("TARGET", effect["target"]!.GetValue<string>(), StringComparison.Ordinal);
            double length = effect["durationMs"]!.GetValue<double>();
            var timeline = SlideTimeline.Compile(deck.Slides[0]);
            uint shape = deck.Slides[0].Shapes.Shapes[0].Id;
            using var export = OpenedExport.Write(new Dictionary<string, byte[]> { ["page.html"] = Encoding.UTF8.GetBytes(page) });
            await browser.GoAsync("about:blank", 960, 540, ct);
            await browser.GoAsync(export.AddressOf("page.html"), 960, 540, ct);
            await PressAsync(browser, "ArrowRight", ct);
            (double Difference, string What) worst = (0, "-");
            double now = 0;
            for (int i = 1; i < Samples; i++)
            {
                double time = length * i / Samples;
                await TickAsync(browser, time - now, ct);
                now = time;
                double[] shown = JsonSerializer.Deserialize<double[]>(await browser.AskAsync(look, ct))!;
                double[][] states = [.. new[] { time - Frame, time, time + Frame }.Select(at => StateAt(timeline, shape, Math.Clamp(at, 0, length)))];
                for (int k = 0; k < shown.Length; k++)
                {
                    // Within one frame: between the values that the engine has a frame before and after.
                    double least = states.Min(state => state[k]);
                    double most = states.Max(state => state[k]);
                    double value = k == 2 ? Unwind(shown[k], states[1][k]) : shown[k];
                    double difference = Math.Max(0, Math.Max(least - value, value - most));

                    // What nobody sees has no place and no size.
                    if (states[1][6] == 0 && shown[6] == 0)
                    {
                        difference = 0;
                    }

                    if (difference > worst.Difference)
                    {
                        worst = (difference, s_names[k]);
                    }

                    if (difference > s_tolerances[k])
                    {
                        failures.Add(FormattableString.Invariant($"{engine} {type} {effectClass} at {time:F0} ms: {s_names[k]} is {value:F3}, the engine has {states[1][k]:F3}"));
                    }
                }
            }

            _ = report.Append(CultureInfo.InvariantCulture, $"| {type} {effectClass} | {worst.Difference:F4} | {worst.What} |\n");
        }

        await FinishAsync(engine, report, failures, ct);
    }

    [TestMethod]
    [Timeout(600_000, CooperativeCancellation = true)]
    [Requirement("RR-WEB-003")]
    [DataRow(BrowserEngine.Chromium)]
    [DataRow(BrowserEngine.Firefox)]
    [DataRow(BrowserEngine.WebKit)]
    public async Task Transitions_HaveTheFramesOfTheComposer(BrowserEngine engine)
    {
        CancellationToken ct = TestContext.CancellationToken;
        await using BrowserRenderer browser = await OpenedExport.StartAsync(engine, ct);
        await browser.PreloadAsync(BrowserPage.Clock, ct);
        var failures = new List<string>();
        var report = new StringBuilder("# Transitions in " + engine + " against the composer\n\n| Transition | Progress | SSIM |\n|---|---|---|\n");
        foreach (object[] item in PlayerTransitionTests.Kinds)
        {
            var options = (TransitionOptions[])item[1];
            foreach (TransitionOptions? option in options.Length == 0 ? new TransitionOptions?[1] : options)
            {
                using Presentation deck = PlayerTransitionTests.CreateDeck();
                SlideTransition transition = deck.Slides[1].GetOrCreateTransition();
                transition.Set((TransitionKind)item[0], option);
                transition.Duration = TimeSpan.FromSeconds(1);
                using var export = OpenedExport.Write(new Dictionary<string, byte[]> { ["page.html"] = Encoding.UTF8.GetBytes(Html5Deck.Export(deck, Plain)) });
                await browser.GoAsync("about:blank", 960, 540, ct);
                await browser.GoAsync(export.AddressOf("page.html"), 960, 540, ct);
                await PressAsync(browser, "ArrowRight", ct);
                foreach (double progress in (double[])[0.25, 0.5, 0.75])
                {
                    await TickAsync(browser, 250, ct);
                    RgbaImage shown = await browser.ShootAsync(960, 540, ct);
                    RgbaImage expected = PlayerTransitionTests.ExpectedFrame(deck, progress, ct);
                    double ssim = Ssim.Compute(expected, shown, background: 0);
                    _ = report.Append(CultureInfo.InvariantCulture, $"| {item[0]} {option} | {progress} | {ssim:F4} |\n");
                    if (!(ssim >= PlayerTransitionTests.MinSsim))
                    {
                        string name = FormattableString.Invariant($"{item[0]}-{failures.Count}.png");
                        await File.WriteAllBytesAsync(Path.Combine(Output(engine), name), TestPng.Write(SideBySide.Compose(expected, shown, Heatmap.Draw(expected, shown))), ct);
                        failures.Add(FormattableString.Invariant($"{engine} {item[0]} {option} at {progress}: {ssim:0.0000} ({name})"));
                    }
                }
            }
        }

        await FinishAsync(engine, report, failures, ct);
    }

    private static Html5ExportOptions Plain => new() { Player = new Html5PlayerOptions { Controls = false } };

    private static double[] StateAt(SlideTimeline timeline, uint shape, double ms)
    {
        AnimatedState state = timeline.Evaluate(new TimelinePosition(1, TimeSpan.FromMilliseconds(ms))).Shapes[shape];

        // A fade is a filter of the engine.
        double opacity = state.Opacity * (state.Filter is { Kind: FilterKind.Fade } fade ? fade.Progress : 1);
        return [state.Offset.X * 960, state.Offset.Y * 540, state.Rotation.Degrees, state.ScaleX, state.ScaleY, opacity, state.IsVisible ? 1 : 0];
    }

    // A matrix has no turns, only the angle that they end at.
    private static double Unwind(double angle, double near)
    {
        return angle + (360 * Math.Round((near - angle) / 360));
    }

    private static async Task PressAsync(BrowserRenderer browser, string key, CancellationToken ct)
    {
        _ = await browser.AskAsync("(async () => { document.activeElement.dispatchEvent(new KeyboardEvent('keydown', { key: '" + key + "', bubbles: true, cancelable: true })); await null; return ''; })()", ct);
    }

    private static async Task TickAsync(BrowserRenderer browser, double ms, CancellationToken ct)
    {
        _ = await browser.AskAsync("tick(" + ms.ToString("R", CultureInfo.InvariantCulture) + ").then(() => '')", ct);
    }

    private async Task FinishAsync(BrowserEngine engine, StringBuilder report, List<string> failures, CancellationToken ct)
    {
        await File.WriteAllTextAsync(Path.Combine(Output(engine), "report.md"), report.ToString(), ct);
        TestContext.WriteLine(report.ToString());
        Assert.IsEmpty(failures, string.Join('\n', failures.Take(60)));
    }

    private string Output(BrowserEngine engine)
    {
        return Directory.CreateDirectory(Path.Combine(TestContext.TestRunResultsDirectory ?? Path.GetTempPath(), "visual-web", TestContext.TestName + "-" + engine)).FullName;
    }
}
