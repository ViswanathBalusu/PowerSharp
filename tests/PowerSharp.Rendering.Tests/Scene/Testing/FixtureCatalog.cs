// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Scene;

namespace PowerSharp.Rendering.Tests.Scene.Testing;

/// <summary>A fixture of the catalog: how its page is made and the diagnostic codes that building it reports.</summary>
internal sealed record CatalogFixture(string Group, string Name, Func<TestSceneEnvironment, SlideBase> Build, params string[] Codes)
{
    public RenderOptions? Options { get; init; }

    /// <summary>Gets a value indicating whether the page has text, which is drawn with the bundled test fonts.</summary>
    public bool HasFonts { get; init; }

    /// <summary>Gets the case for <see cref="SuiteRunner"/>.</summary>
    public SceneFixture Fixture => new(Name, Build) { Options = Options, HasFonts = HasFonts };
}

/// <summary>The synthetic fixtures by functional group (T24.25.02). A suite task of the scene adds its fixtures here.</summary>
internal static class FixtureCatalog
{
    private static readonly RenderOptions s_emptyPlaceholders = new() { RenderEmptyPlaceholders = true };
    private static readonly RenderOptions s_prompts = new() { ShowPlaceholderPrompts = true };

    public static IReadOnlyList<CatalogFixture> All { get; } =
    [
        new("layering", "SlideShows_LayoutShows", static scene => SceneDeckFactory.Layering(scene, true, true)),
        new("layering", "SlideShows_LayoutHides", static scene => SceneDeckFactory.Layering(scene, true, false)),
        new("layering", "SlideHides_LayoutShows", static scene => SceneDeckFactory.Layering(scene, false, true)),
        new("layering", "SlideHides_LayoutHides", static scene => SceneDeckFactory.Layering(scene, false, false)),
        new("layering", "LayoutPage_Shows", static scene => SceneDeckFactory.LayoutPage(scene, true)) { HasFonts = true },
        new("layering", "LayoutPage_Hides", static scene => SceneDeckFactory.LayoutPage(scene, false)) { HasFonts = true },
        new("layering", "LayoutPage_Prompts", static scene => SceneDeckFactory.LayoutPage(scene, true)) { HasFonts = true, Options = s_prompts },
        new("layering", "MasterPage", SceneDeckFactory.MasterPage) { HasFonts = true },
        new("layering", "MasterPage_Prompts", SceneDeckFactory.MasterPage) { HasFonts = true, Options = s_prompts },
        new("placeholders", "Title_Empty", static scene => SceneDeckFactory.TitlePlaceholder(scene, null)) { HasFonts = true },
        new("placeholders", "Title_Empty_Rendered", static scene => SceneDeckFactory.TitlePlaceholder(scene, null)) { HasFonts = true, Options = s_emptyPlaceholders },
        new("placeholders", "Title_Filled", static scene => SceneDeckFactory.TitlePlaceholder(scene, "Results")) { HasFonts = true },
        new("placeholders", "FooterOfTheLayout", static scene => SceneDeckFactory.Footer(scene, isOnSlide: false)) { HasFonts = true },
        new("placeholders", "FooterOfTheSlide", static scene => SceneDeckFactory.Footer(scene, isOnSlide: true)) { HasFonts = true },
        new("visibility", "Hidden", SceneDeckFactory.Hidden),
        new("visibility", "Hidden_Rendered", SceneDeckFactory.Hidden) { Options = new RenderOptions { RenderHiddenShapes = true } },
        new("groups", "Nested", SceneDeckFactory.NestedGroups),
        new("groups", "ChildOffset", SceneDeckFactory.GroupWithChildOffset),
        new("groups", "TurnedChildren", SceneDeckFactory.GroupWithTurnedChildren),
        new("groups", "TurnedGroups", SceneDeckFactory.TurnedGroups),
        new("transforms", "RotatedAndFlipped", SceneDeckFactory.RotatedAndFlipped),
        new("transforms", "Rotations", SceneDeckFactory.Rotations),
        new("transforms", "Flips", SceneDeckFactory.Flips),
        new("missing", "NoLayout", SceneDeckFactory.NoLayout, "PS2401"),
        new("missing", "NoMaster", SceneDeckFactory.NoMaster, "PS2401"),
        .. FillLineFixtures.All,
        .. TextFixtures.All,
        .. PictureFixtures.All,
        .. FrameFixtures.All,
        .. LinkFixtures.All,
        .. MetricsFixtures.All,
    ];

    public static IEnumerable<CatalogFixture> InGroup(string group)
    {
        return All.Where(fixture => fixture.Group == group);
    }
}
