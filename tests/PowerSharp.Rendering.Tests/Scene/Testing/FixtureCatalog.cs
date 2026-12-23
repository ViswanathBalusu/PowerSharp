// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>A fixture of the catalog: how its page is made and the diagnostic codes that building it reports.</summary>
internal sealed record CatalogFixture(string Group, string Name, Func<TestSceneEnvironment, SlideBase> Build, params string[] Codes);

/// <summary>The synthetic fixtures by functional group (T24.25.02). A suite task of the scene adds its fixtures here.</summary>
internal static class FixtureCatalog
{
    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("layering", "SlideShows_LayoutShows", static scene => SceneDeckFactory.Layering(scene, true, true)),
        new("layering", "SlideShows_LayoutHides", static scene => SceneDeckFactory.Layering(scene, true, false)),
        new("layering", "SlideHides_LayoutShows", static scene => SceneDeckFactory.Layering(scene, false, true)),
        new("layering", "SlideHides_LayoutHides", static scene => SceneDeckFactory.Layering(scene, false, false)),
        new("placeholders", "Title_Empty", static scene => SceneDeckFactory.TitlePlaceholder(scene, null)),
        new("placeholders", "Title_Filled", static scene => SceneDeckFactory.TitlePlaceholder(scene, "Results")),
        new("visibility", "Hidden", SceneDeckFactory.Hidden),
        new("groups", "Nested", SceneDeckFactory.NestedGroups),
        new("transforms", "RotatedAndFlipped", SceneDeckFactory.RotatedAndFlipped),
        new("missing", "NoLayout", SceneDeckFactory.NoLayout, "PS2401"),
        new("missing", "NoMaster", SceneDeckFactory.NoMaster, "PS2401"),
    ];

    public static IEnumerable<CatalogFixture> InGroup(string group)
    {
        return All.Where(fixture => fixture.Group == group);
    }
}
