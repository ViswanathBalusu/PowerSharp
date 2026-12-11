// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Options;

/// <summary>
/// Tests that <see cref="LoadOptions"/> composes <see cref="FontOptions"/> as <c>Fonts</c> (T12.02.01, FR-LYT-401, spec 07 section 3.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontsCompositionTests
{
    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void Fonts_Default_IsFontOptionsDefault()
    {
        Assert.AreSame(FontOptions.Default, new LoadOptions().Fonts);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void With_Fonts_CopiesAndLeavesTheOriginalUnchanged()
    {
        FontOptions fonts = new() { Sources = new FontSources { IncludeSystemFonts = false, Folders = ["fonts"] } };
        LoadOptions original = new();

        LoadOptions changed = original with { Fonts = fonts };
        LoadOptions nested = changed with { Fonts = changed.Fonts with { DefaultRegularFont = "Arial" } };

        Assert.AreSame(fonts, changed.Fonts);
        Assert.AreSame(FontOptions.Default, original.Fonts);
        Assert.AreEqual("Calibri", changed.Fonts.DefaultRegularFont);
        Assert.AreEqual("Arial", nested.Fonts.DefaultRegularFont);
        Assert.AreNotEqual(original, changed);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void Validate_ValidFonts_DoesNotThrow()
    {
        new LoadOptions { Fonts = new FontOptions { FallbackRules = [new FontFallbackRule(0x41, 0x5A, ["Arial"])] } }.Validate();
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void Validate_NullFonts_ThrowsNamingTheProperty()
    {
        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Fonts = null! }.Validate);

        Assert.AreEqual("Fonts", thrown.ParamName);
    }

    [TestMethod]
    [Requirement("FR-LYT-401")]
    public void Validate_FontsWithReversedFallbackRange_ThrowsNamingFontsAndTheInnerMember()
    {
        FontFallbackRule reversed = new FontFallbackRule(0x41, 0x5A, ["Arial"]) with { FirstCodePoint = 0x100 };

        ArgumentException thrown = Assert.Throws<ArgumentException>(new LoadOptions { Fonts = new FontOptions { FallbackRules = [reversed] } }.Validate);

        Assert.AreEqual("Fonts", thrown.ParamName);
        StringAssert.Contains(thrown.Message, "code point", StringComparison.Ordinal);
    }
}
