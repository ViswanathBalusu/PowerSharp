// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Themes;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of setColorMap (T08.08.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
[Requirement("FR-THM-201")]
public sealed class ColorMapOperationTests
{
    private const string Swapped = """{ "bg1": "dark1", "tx1": "light1", "bg2": "dark2", "tx2": "light2", "accent1": "accent2", "accent2": "accent1", "accent3": "accent3", "accent4": "accent4", "accent5": "accent5", "accent6": "accent6", "hlink": "hyperlink", "folHlink": "followedHyperlink" }""";

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Map_IsSetOnMastersAndAsAnOverride()
    {
        (Presentation deck, _) = PartOps.Apply($$"""
            { "op": "setColorMap", "target": "@M", "map": {{Swapped}} },
            { "op": "setColorMap", "target": "@B", "map": "inverted" },
            { "op": "setColorMap", "target": "@C", "map": "inverted" },
            { "op": "setColorMap", "target": "@C", "map": "master" }
            """);
        using (deck)
        {
            Assert.AreEqual(ThemeColorSlot.Dark1, deck.Masters[0].ColorMap.Background1);
            Assert.AreEqual(ThemeColorSlot.Accent2, deck.Masters[0].ColorMap.Accent1);
            Assert.AreEqual(ColorMap.Inverted.Background1, deck.Slides[1].ColorMapOverride!.Background1);
            Assert.IsNull(deck.Slides[2].ColorMapOverride);
        }

        _ = Error("""{ "op": "setColorMap", "target": "@M", "map": "master" }""", "PSA0807", "/map");
        _ = Error("""{ "op": "setColorMap", "target": "@A", "map": { "bg1": "dark1" } }""", "PSA0807", "/map");
    }
}
