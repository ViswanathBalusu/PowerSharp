// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Lint.ThemeRuleDecks;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rule PSL0804: literal colors that are theme colors (T08.09.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-202")]
public sealed class LiteralThemeColorRuleTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ALiteralThemeColor_IsReportedAndTheFixConvertsIt()
    {
        Verify("PSL0804", static () => Filled("3A7D44"), static () => Filled("FF00AA"), fixes: true);
    }

    private static Presentation Filled(string hex)
    {
        return Deck(deck =>
        {
            SetSlot(deck, ThemeColorSlot.Accent1, "3A7D44");
            _ = AddText(deck, "filled");
            ((AutoShape)deck.Slides[0].Shapes.Shapes[^1]).Format.Fill = new SolidFill(ColorSpec.FromHex(hex));
        });
    }
}
