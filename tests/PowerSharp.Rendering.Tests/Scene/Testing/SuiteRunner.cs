// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing.Fonts;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>One case of a snapshot suite.</summary>
/// <param name="Name">The name of the case, which is the name of its snapshot file.</param>
/// <param name="Build">Fills the deck and returns the page to build.</param>
internal sealed record SceneFixture(string Name, Func<TestSceneEnvironment, SlideBase> Build)
{
    public RenderOptions? Options { get; init; }

    /// <summary>Gets the builder, or <see langword="null"/> for the one that sessions use.</summary>
    public ISceneBuilder? Builder { get; init; }

    /// <summary>Gets a value indicating whether the page is built with the bundled test fonts and not without any fonts.</summary>
    public bool HasFonts { get; init; }
}

/// <summary>Runs the fixtures of a functional group, each in an environment of its own, against the snapshots of the group.</summary>
internal static class SuiteRunner
{
    /// <summary>Runs the fixtures that the catalog has for a group.</summary>
    /// <param name="group">The group.</param>
    /// <param name="withMetrics">Whether the snapshots also have the metrics of the pages.</param>
    public static void Run(string group, bool withMetrics = false)
    {
        Run(group, [.. FixtureCatalog.InGroup(group).Select(static fixture => fixture.Fixture)], withMetrics);
    }

    public static void Run(string group, IReadOnlyCollection<SceneFixture> fixtures, bool withMetrics = false)
    {
        Assert.IsNotEmpty(fixtures, group);
        var failures = new List<string>();
        foreach (SceneFixture fixture in fixtures)
        {
            using TestSceneEnvironment scene = NewEnvironment(fixture);
            SlideBase source = fixture.Build(scene);
            ScenePage page = scene.Build(source, fixture.Options);
            try
            {
                SceneSnapshot.Assert(page, $"{group}/{fixture.Name}", scene.Sink.Codes, withMetrics);
            }
            catch (AssertFailedException exception)
            {
                failures.Add(exception.Message);
            }
        }

        if (failures.Count > 0)
        {
            Assert.Fail(string.Join('\n', failures));
        }
    }

    /// <summary>Makes the environment of a fixture, with an empty deck.</summary>
    public static TestSceneEnvironment NewEnvironment(SceneFixture fixture)
    {
        return fixture.HasFonts
            ? new TestSceneEnvironment { Builder = fixture.Builder, Fonts = TestFonts.Provider }
            : new TestSceneEnvironment { Builder = fixture.Builder };
    }

    /// <summary>Builds the page of a fixture of the catalog, for the assertions that stand next to its snapshot.</summary>
    public static SuitePage Open(string group, string name)
    {
        return new SuitePage(FixtureCatalog.InGroup(group).Single(fixture => fixture.Name == name).Fixture);
    }
}

/// <summary>The page of a fixture together with the deck it was made from.</summary>
internal sealed class SuitePage : IDisposable
{
    private readonly TestSceneEnvironment _scene;
    private readonly SlideBase _source;

    public SuitePage(SceneFixture fixture)
    {
        _scene = SuiteRunner.NewEnvironment(fixture);
        _source = fixture.Build(_scene);
        Page = _scene.Build(_source, fixture.Options);
        Drawn = DrawnCommand.Of(Page);
    }

    public ScenePage Page { get; }

    /// <summary>Gets what the page draws, lists included, in drawing order.</summary>
    public IReadOnlyList<DrawnCommand> Drawn { get; }

    /// <summary>Gets the links in drawing order with the names of their shapes.</summary>
    public IReadOnlyList<(string Name, LinkRegion Region)> Links => [.. LinkRegions.Of(Page.DisplayList).Select(link => (NameOf(link.ElementRef?.Split("/text")[0]), link))];

    /// <summary>Gets the diagnostic codes in the order in which they were reported.</summary>
    public string Codes => string.Join(' ', _scene.Sink.Codes);

    /// <summary>Gets the names of the shapes whose markers are on the page, in drawing order.</summary>
    public string Names => string.Join(' ', Drawn.Select(command => NameOf(command.Element)).Distinct());

    /// <summary>Gets what is drawn for the shape of a name.</summary>
    public DrawnCommand[] Of(string name)
    {
        return [.. Drawn.Where(command => NameOf(command.Element) == name)];
    }

    /// <summary>Gets the metrics of the shape of a name.</summary>
    public ElementMetrics MetricsOf(string name)
    {
        return Page.Metrics.Elements.Single(element => NameOf(element.Ref.ToString()) == name);
    }

    public void Dispose()
    {
        _scene.Dispose();
    }

    private string NameOf(string? element)
    {
        SlideLayout? layout = _source as SlideLayout ?? (_source as Slide)?.Layout;
        return new SlideBase?[] { _source, layout, layout?.Master }
            .Where(static page => page?.Presentation is not null)
            .SelectMany(static page => page!.Shapes.Descendants())
            .FirstOrDefault(shape => ElementRef.Of(shape).ToString() == element)?.Name ?? element ?? "(none)";
    }
}
