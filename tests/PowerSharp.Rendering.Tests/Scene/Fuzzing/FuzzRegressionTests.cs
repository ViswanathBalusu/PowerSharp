// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Fuzz.Scene;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Testing;
using PowerSharp.Testing.Suites;

namespace PowerSharp.Rendering.Tests.Scene.Fuzzing;

/// <summary>
/// The inputs of fixed findings, drawn as scenes (T24.28.04): those of the target <c>scene-build</c>, and those of <c>pptx-reader</c>, which reads the same packages. The suite of the
/// regressions runs each input with its own target; here every package that loads also becomes pages, on the frameworks and with the settings of the rendering tests.
/// </summary>
[TestClass]
[Requirement("TR-SCN-018")]
[Requirement("FR-SCN-511")]
public sealed class FuzzRegressionTests
{
    private static readonly string[] s_targets = ["scene-build", "pptx-reader"];

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void EveryRegressionSeed_IsRefusedOrBuildsItsPages()
    {
        string root = Path.Combine(ExternalSuites.FindRepositoryRoot(AppContext.BaseDirectory), "fuzz", "regressions");
        string[] files = [.. s_targets.Select(target => Path.Combine(root, target)).Where(Directory.Exists).SelectMany(static folder => Directory.GetFiles(folder, "*.bin")).Order(StringComparer.Ordinal)];

        foreach (string file in files)
        {
            _ = Replay(File.ReadAllBytes(file));
        }

        Assert.IsGreaterThanOrEqualTo(8, files.Length);
    }

    // The inputs so far are damaged packages without slides, so this shows that a replay draws the pages of one that has some.
    [TestMethod]
    public void AReplay_BuildsThePagesOfTheInput()
    {
        using var scene = new TestSceneEnvironment(2);
        using var file = new MemoryStream();
        scene.Presentation.Save(file, DocumentFormat.Pptx);

        Assert.AreEqual(2, Replay(file.ToArray()));
    }

    private static int Replay(byte[] input)
    {
        var sink = new CollectingDiagnosticsSink();
        PowerSharp.Presentation presentation;
        try
        {
            using var stream = new MemoryStream(input, writable: false);
            presentation = PowerSharp.Presentation.Load(stream, new LoadOptions { Limits = ResourceLimits.Untrusted, Diagnostics = new DiagnosticsOptions { Sink = sink } });
        }
        catch (PowerSharpException)
        {
            return 0;
        }

        using (presentation)
        {
            var options = new RenderOptions { Diagnostics = sink, Fonts = new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } } };
            using var session = RenderSession.Create(presentation, options);
            for (int i = 0; i < presentation.Slides.Count; i++)
            {
                ScenePage page = session.BuildPage(new PageRef(ScenePageKind.Slide, i, ElementRef.Of(presentation.Slides[i])));
                SceneInvariants.Check(page, options.Limits, presentation);
            }

            foreach (Diagnostic diagnostic in sink.Diagnostics)
            {
                SceneInvariants.CheckCode(diagnostic);
            }

            return presentation.Slides.Count;
        }
    }
}
