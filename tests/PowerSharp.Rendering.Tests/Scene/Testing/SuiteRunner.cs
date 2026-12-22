// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>One case of a snapshot suite.</summary>
/// <param name="Name">The name of the case, which is the name of its snapshot file.</param>
/// <param name="Build">Fills the deck and returns the page to build.</param>
internal sealed record SceneFixture(string Name, Func<TestSceneEnvironment, SlideBase> Build)
{
    public RenderOptions? Options { get; init; }

    /// <summary>Gets the builder, or <see langword="null"/> for the one that sessions use.</summary>
    public ISceneBuilder? Builder { get; init; }
}

/// <summary>Runs the fixtures of a functional group, each in an environment of its own, against the snapshots of the group.</summary>
internal static class SuiteRunner
{
    public static void Run(string group, IReadOnlyCollection<SceneFixture> fixtures)
    {
        Assert.IsNotEmpty(fixtures, group);
        var failures = new List<string>();
        foreach (SceneFixture fixture in fixtures)
        {
            using var scene = new TestSceneEnvironment { Builder = fixture.Builder };
            SlideBase source = fixture.Build(scene);
            ScenePage page = scene.Build(source, fixture.Options);
            try
            {
                SceneSnapshot.Assert(page, $"{group}/{fixture.Name}", scene.Sink.Codes);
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
}
