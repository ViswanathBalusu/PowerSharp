// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Fonts;

namespace PowerSharp.Smoke.Scenarios.Steps;

/// <summary>The font of the steps that draw text: Noto Sans from the assets, and none of the system, which may have no fonts at all.</summary>
internal static class SmokeFont
{
    private const string Family = "Noto Sans";

    /// <summary>Loads a deck that uses only the embedded font.</summary>
    /// <param name="host">The host that has the font file.</param>
    /// <param name="deck">The PPTX file.</param>
    /// <returns>The deck.</returns>
    internal static Presentation Load(ISmokeHost host, byte[] deck)
    {
        return Presentation.Load(deck, new LoadOptions { Fonts = Options(host) });
    }

    /// <summary>Gets the font options with the embedded font as the only source.</summary>
    /// <param name="host">The host that has the font file.</param>
    /// <returns>The options.</returns>
    internal static FontOptions Options(ISmokeHost host)
    {
        using Stream asset = host.OpenAsset("NotoSans-Regular.ttf");
        using var bytes = new MemoryStream();
        asset.CopyTo(bytes);
        return new FontOptions
        {
            Sources = new FontSources { MemoryFonts = [bytes.ToArray()], IncludeSystemFonts = false },
            DefaultRegularFont = Family,
            DefaultEastAsianFont = Family,
            DefaultSymbolFont = Family,
        };
    }
}
