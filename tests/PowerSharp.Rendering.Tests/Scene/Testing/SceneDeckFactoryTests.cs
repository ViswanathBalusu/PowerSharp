// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>Every fixture builds with the expected diagnostics only, and the same way twice (T24.25.02, TR-SCN-001, TR-SCN-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SceneDeckFactoryTests
{
    public static IEnumerable<object[]> Fixtures => FixtureCatalog.All.Select(static fixture => new object[] { fixture.Group, fixture.Name });

    [TestMethod]
    [Requirement("TR-SCN-001")]
    [Requirement("TR-SCN-003")]
    [DynamicData(nameof(Fixtures))]
    public void AFixture_BuildsWithItsDiagnosticsOnly_AndTheSameWayTwice(string group, string name)
    {
        CatalogFixture fixture = FixtureCatalog.InGroup(group).Single(candidate => candidate.Name == name);

        string first = Build(fixture);
        string second = Build(fixture);

        Assert.AreEqual(first, second);
    }

    private static string Build(CatalogFixture fixture)
    {
        using TestSceneEnvironment scene = SuiteRunner.NewEnvironment(fixture.Fixture);
        ScenePage page = scene.Build(fixture.Build(scene), fixture.Options);
        Assert.AreEqual(string.Join(' ', fixture.Codes), string.Join(' ', scene.Sink.Codes));
        return TestSceneEnvironment.Text(page);
    }
}
