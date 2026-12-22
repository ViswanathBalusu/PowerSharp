// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Testing.Corpus;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Compares the composer with the colors that PowerPoint shows on slides under layout-level overrides (T08.02.06, FR-THM-104, FR-THM-122, TR-THM-006). The expected colors are
/// recorded in <c>corpus/fixtures/themes/inheritance/expected.json</c> by the script next to it; the test builds the same themes, overrides and maps in the model.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-104")]
[Requirement("FR-THM-122")]
[Requirement("TR-THM-006")]
public sealed class ThemeInheritanceTests
{
    [TestMethod]
    public void Slides_ShowTheColorsThatPowerPointShows()
    {
        string root = Corpus.Default.RepositoryRoot;
        using var record = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "corpus", "fixtures", "themes", "inheritance", "expected.json")));
        JsonElement master = record.RootElement.GetProperty("master");

        // The deck of the script: slide 1 and 3 have a theme override on their layout, slide 2 and 3 an inverted map; slide 3 has its own of both.
        var deck = new EffectiveThemeDeck();
        deck.Master.Theme.Colors.Dark1 = ColorSpec.FromHex(master.GetProperty("dk1").GetString()!);
        deck.Master.Theme.Colors.Light1 = ColorSpec.FromHex(master.GetProperty("lt1").GetString()!);
        deck.Master.Theme.Colors.Accent1 = ColorSpec.FromHex(master.GetProperty("accent1").GetString()!);
        (bool LayoutColors, bool LayoutInverted, bool OwnOfBoth)[] cases = [(true, false, false), (false, true, false), (true, true, true)];

        foreach (JsonElement expected in record.RootElement.GetProperty("slides").EnumerateArray())
        {
            (bool layoutColors, bool layoutInverted, bool own) = cases[expected.GetProperty("slide").GetInt32() - 1];
            deck.Layout.ThemeOverride = layoutColors ? Override("00FF00", "111111", "EEEEEE") : null;
            deck.Layout.ColorMapOverride = layoutInverted ? ColorMap.Inverted : null;
            deck.Slide.ThemeOverride = own ? Override("FF00FF", "333333", "CCCCCC") : null;
            deck.Slide.ColorMapOverride = own ? ColorMap.Default : null;
            EffectiveTheme theme = deck.Slide.GetEffectiveTheme();

            foreach ((string name, SchemeColor color) in new[] { ("accent1", SchemeColor.Accent1), ("bg1", SchemeColor.Background1), ("tx1", SchemeColor.Text1) })
            {
                Assert.AreEqual(
                    theme.Resolve(ColorSpec.FromHex(expected.GetProperty(name).GetString()!)),
                    theme.Resolve(ColorSpec.FromScheme(color)),
                    $"slide {expected.GetProperty("slide").GetInt32()} {name}");
            }
        }
    }

    private static ThemeOverride Override(string accent1, string dark1, string light1)
    {
        return new ThemeOverride
        {
            Colors = new ColorScheme { Accent1 = ColorSpec.FromHex(accent1), Dark1 = ColorSpec.FromHex(dark1), Light1 = ColorSpec.FromHex(light1) },
        };
    }
}
