// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Agent;

/// <summary>The theme fields of the DeckView (T08.08.01, FR-THM-200).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-200")]
public sealed class DeckViewThemeTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void TheDefaultDeck_HasNoOutlineThemesAndItsMasterThemeAtStyle()
    {
        using var deck = Presentation.Create();

        Assert.IsFalse(View(deck, DetailLevel.Outline).TryGetProperty("themes", out _));
        Assert.IsFalse(Master(deck, DetailLevel.Layout).TryGetProperty("theme", out _));
        JsonElement theme = Master(deck, DetailLevel.Style).GetProperty("theme");

        Assert.AreEqual(deck.Masters[0].Theme.Name, theme.GetProperty("name").GetString());
        Assert.HasCount(12, theme.GetProperty("colors").EnumerateObject().ToArray());
        Assert.AreEqual("lt1", theme.GetProperty("mapped").GetProperty("bg1").GetString());
        Assert.AreEqual("dk1", theme.GetProperty("mapped").GetProperty("tx1").GetString());
        Assert.AreEqual(deck.Masters[0].Theme.Fonts.Major.Latin.Typeface, theme.GetProperty("fonts").GetProperty("major").GetProperty("latin").GetString());
        Assert.IsFalse(Master(deck, DetailLevel.Style).TryGetProperty("formatScheme", out _));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ARenamedTheme_IsNamedAtOutlineAndItsPartsAtFull()
    {
        using var deck = Presentation.Create();
        Theme theme = deck.Masters[0].Theme;
        theme.Name = "Kit";
        theme.Colors.Accent1 = ColorSpec.FromSrgb(0x12, 0xAB, 0xEF);
        theme.CustomColors.Add(new CustomColor("Brand", ColorSpec.FromSrgb(1, 2, 3)));
        string variant = theme.ExtraColorSchemes[0].Name;

        JsonElement named = View(deck, DetailLevel.Outline).GetProperty("themes")[0];
        JsonElement master = Master(deck, DetailLevel.Full);

        Assert.AreEqual("Kit", named.GetProperty("name").GetString());
        Assert.AreEqual("#12ABEF", master.GetProperty("theme").GetProperty("colors").GetProperty("accent1").GetString());
        JsonElement formats = master.GetProperty("formatScheme");
        Assert.AreEqual(theme.Formats.FillStyles.Count, formats.GetProperty("fills").GetArrayLength());
        Assert.AreEqual(theme.Formats.LineStyles.Count, formats.GetProperty("lines").GetArrayLength());
        Assert.AreEqual(variant, master.GetProperty("extraColorSchemes")[0].GetString());
        Assert.AreEqual("Brand", master.GetProperty("customColors")[0].GetProperty("name").GetString());
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AShapeStyleAndPageOverrides_AreGivenAtTheirLevels()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        _ = slide.Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, new Primitives.Geometry.Rect2D(default, new(Length.FromPoints(100), Length.FromPoints(50))));
        slide.ColorMapOverride = ColorMap.Inverted;

        string style = deck.Describe(new DescribeOptions(DetailLevel.Style)).ToJson();
        string full = deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();

        Assert.Contains("\"styleRef\":{\"line\":", style);
        Assert.DoesNotContain("\"colorMapOverride\"", style);
        Assert.Contains("\"colorMapOverride\":{\"bg1\":\"dk1\",\"tx1\":\"lt1\",\"bg2\":\"dk2\",\"tx2\":\"lt2\"}", full);
    }

    private static JsonElement View(Presentation deck, DetailLevel level)
    {
        using var document = JsonDocument.Parse(deck.Describe(new DescribeOptions(level)).ToJson());
        JsonElement root = document.RootElement;
        return (root.TryGetProperty("deck", out JsonElement inner) ? inner : root).Clone();
    }

    private static JsonElement Master(Presentation deck, DetailLevel level)
    {
        return View(deck, level).GetProperty("masters")[0];
    }
}
