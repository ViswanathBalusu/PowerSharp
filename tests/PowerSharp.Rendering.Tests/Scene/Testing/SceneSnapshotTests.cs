// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

[TestClass]
public sealed class SceneSnapshotTests
{
    private static SceneFixture Fixture => new("one-box", static scene =>
    {
        Slide slide = scene.AddSlide();
        _ = TestSceneEnvironment.AddBox(slide.Shapes.Shapes, "a", 10, 20);
        return slide;
    })
    {
        Builder = new SceneBuilder(TestPart.Boxes),
    };

    [TestMethod]
    public void Match_Mismatch_Missing_AndDiagnosticsInOrder()
    {
        using var scene = new TestSceneEnvironment { Builder = Fixture.Builder };
        ScenePage page = scene.Build(Fixture.Build(scene));
        string folder = Directory.CreateTempSubdirectory().FullName;
        try
        {
            string path = Path.Combine(folder, "group", "case.dl.txt");
            string received = Path.Combine(folder, "group", "case.received.dl.txt");

            AssertFailedException missing = Assert.ThrowsExactly<AssertFailedException>(() => SceneSnapshot.AssertAt(page, path, ["PS2410", "PS2405"], update: false));
            Assert.Contains("does not exist", missing.Message);
            Assert.IsTrue(File.ReadAllText(received).EndsWith("\ndiagnostic PS2410\ndiagnostic PS2405\n", StringComparison.Ordinal));

            SceneSnapshot.AssertAt(page, path, ["PS2410", "PS2405"], update: true);
            SceneSnapshot.AssertAt(page, path, ["PS2410", "PS2405"], update: false);
            Assert.IsFalse(File.Exists(received));

            AssertFailedException mismatch = Assert.ThrowsExactly<AssertFailedException>(() => SceneSnapshot.AssertAt(page, path, ["PS2405", "PS2410"], update: false));
            Assert.Contains("+diagnostic PS2410", mismatch.Message);
            Assert.IsTrue(File.Exists(received));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void SuiteRunner_RunsTheFixturesOfAGroup()
    {
        SuiteRunner.Run("runner", [Fixture]);
    }
}
