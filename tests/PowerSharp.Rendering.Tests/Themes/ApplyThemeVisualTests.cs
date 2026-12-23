// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.ThemeVisuals;

/// <summary>
/// <c>ApplyTheme</c> and <c>ApplyDesign</c> against the Design tab of PowerPoint (T08.12.04, TR-THM-008): PowerPoint applies the same theme
/// file and the same template to the same deck.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class ApplyThemeVisualTests
{
    private const double MinimumSsim = 0.97;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-THM-008")]
    public void ApplyTheme_LooksAsInPowerPoint()
    {
        using Presentation deck = ThemeDecks.ThemedContent();
        Theme theme = ThemeDecks.Applied();
        if (Output is { } folder)
        {
            deck.Save(Path.Combine(folder, "theme-apply-source.pptx"));
            using FileStream file = File.Create(Path.Combine(folder, "theme-apply.thmx"));
            theme.Save(file);
        }

        deck.ApplyTheme(theme);

        ThemePictures.AssertAsInPowerPoint(TestContext, deck, "theme-apply-theme", MinimumSsim);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-THM-008")]
    public void ApplyDesign_LooksAsInPowerPoint()
    {
        using Presentation deck = ThemeDecks.ThemedContent();
        using Presentation template = ThemeDecks.Template();
        if (Output is { } folder)
        {
            template.Save(Path.Combine(folder, "theme-apply-template.pptx"));
        }

        deck.ApplyDesign(template);

        ThemePictures.AssertAsInPowerPoint(TestContext, deck, "theme-apply-design", MinimumSsim);
    }

    private static string? Output => Environment.GetEnvironmentVariable("POWERSHARP_VISUAL_OUT") is { Length: > 0 } folder ? folder : null;
}
