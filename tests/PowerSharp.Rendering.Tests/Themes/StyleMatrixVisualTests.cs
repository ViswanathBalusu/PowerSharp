// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.ThemeVisuals;

/// <summary>The style matrix of the theme against PowerPoint (T08.12.02, TR-THM-004).</summary>
[TestClass]
[TestCategory(TestCategories.Visual)]
public sealed class StyleMatrixVisualTests
{
    private const double MinimumSsim = 0.98;

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("TR-THM-004")]
    public void StyleMatrix_LooksAsInPowerPoint()
    {
        using Presentation deck = ThemeDecks.StyleMatrix();
        ThemePictures.AssertAsInPowerPoint(TestContext, deck, "theme-style-matrix", MinimumSsim);
    }
}
