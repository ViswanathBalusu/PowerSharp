// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Lint.ThemeRuleDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL0805 (several themes) and PSL0806 (theme overrides) (T08.09.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-202")]
public sealed class ThemeStructureRulesTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SeveralThemes_AreReportedAndTheFixMakesThemOne()
    {
        Verify("PSL0805", static () => TwoMasters(change: true), static () => TwoMasters(change: false), fixes: true);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AnOverride_IsReportedAndTheFixClearsIt()
    {
        Verify(
            "PSL0806",
            static () => Deck(static deck =>
            {
                ColorScheme colors = deck.Masters[0].Theme.Colors.Clone();
                colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(1, 2, 3);
                deck.Slides[0].ThemeOverride = new ThemeOverride { Colors = colors };
            }),
            static () => Deck(),
            fixes: true);
    }

    private static Presentation TwoMasters(bool change)
    {
        return Deck(deck =>
        {
            SlideMaster second = deck.Masters.AddClone(deck.Masters[0]);
            if (change)
            {
                second.Theme.Colors[ThemeColorSlot.Accent1] = ColorSpec.FromSrgb(1, 2, 3);
                second.Theme.Fonts.Minor.Latin = new ThemeFont("Verdana");
            }

            _ = deck.Slides.Add(second.Layouts[6]);
            _ = deck.Slides.Add(deck.Masters[0].Layouts[6]);
        });
    }
}
