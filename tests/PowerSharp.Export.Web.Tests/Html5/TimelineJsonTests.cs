// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using PowerSharp.Export.Web.Html5;
using PowerSharp.Testing;
using PowerSharp.Transitions;

namespace PowerSharp.Export.Web.Tests.Html5;

/// <summary>The data of the player (T30.15.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-WEB-162")]
public sealed class TimelineJsonTests
{
    private static readonly TimelinePlayer s_player = new(true, true, false, false, true);

    [TestMethod]
    public void ADeck_GivesTheDocumentedJson()
    {
        using Presentation deck = Html5Deck.Create(1);
        deck.Slides[0].GetOrCreateTransition().Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Left));
        deck.Slides[0].GetOrCreateTransition().Duration = TimeSpan.FromMilliseconds(700);
        _ = Html5Deck.Add(deck, 0, 0, Html5Deck.s_fadeIn);
        string slide = deck.Slides[0].Id.ToString(CultureInfo.InvariantCulture);
        string layer = "a1-" + deck.Slides[0].Shapes.Shapes[0].Id.ToString(CultureInfo.InvariantCulture);

        string expected = """
            {"version":1,"player":{"keyboard":true,"hash":true,"autoPlay":false,"loop":false,"reducedMotion":true},"slides":[{"id":SLIDE,"number":1,"advance":{"onClick":true,"afterMs":null},
            "transition":{"type":"push","durationMs":700,"direction":"left","variant":null},
            "initial":[{"target":"LAYER","property":"visibility","v":"hidden"}],
            "steps":[{"effects":[]},{"effects":[{"target":"LAYER","class":"entrance","preset":"fade","delayMs":0,"durationMs":500,"repeat":1,"autoReverse":false,"restart":"always","fill":"hold","after":null,"tracks":[
            {"property":"visibility","keyframes":[{"t":0,"v":"visible","easing":"step-end"}]},
            {"property":"opacity","keyframes":[{"t":0,"v":"0","easing":"linear"},{"t":1,"v":"1","easing":"linear"}]}]}]}],
            "triggers":[]}]}
            """;
        expected = expected.Replace("\r", string.Empty, StringComparison.Ordinal).Replace("\n", string.Empty, StringComparison.Ordinal).Replace("SLIDE", slide, StringComparison.Ordinal).Replace("LAYER", layer, StringComparison.Ordinal);
        Assert.AreEqual(expected, Html5Deck.GetData(Html5Deck.Export(deck)).Trim());
    }

    // SR-WEB-040: no text of the data can end its element or start another one.
    [TestMethod]
    [Requirement("SR-WEB-040")]
    [DataRow("</script><script>alert(1)</script>")]
    [DataRow("<!--<script>")]
    [DataRow("]]>&amp;\u2028\u2029")]
    public void Text_CannotEndTheElement(string text)
    {
        var effect = new TimelineEffect(text, "entrance", text, 0, 0, 1, false, "never", "hold", text, []);
        var slide = new TimelineSlide(256, 1, new TimelineAdvance(true, null), null, [new TimelineInitial(text, "opacity", text)], [new TimelineStepData([effect])], []);
        string json = new TimelineDocument(1, s_player, [slide]).ToJson();

        foreach (char forbidden in "<>&\u2028\u2029")
        {
            Assert.DoesNotContain(forbidden.ToString(), json);
        }

        using var read = JsonDocument.Parse(json);
        Assert.AreEqual(text, read.RootElement.GetProperty("slides")[0].GetProperty("steps")[0].GetProperty("effects")[0].GetProperty("preset").GetString());
    }

    [TestMethod]
    public void Numbers_AreRoundedAndFinite()
    {
        Assert.AreEqual(0.333, TimelineDocument.Round(1 / 3.0));
        Assert.AreEqual(0.33333, TimelineDocument.Round(1 / 3.0, 5));
        Assert.AreEqual("0", TimelineDocument.Round(-0.0001).ToString(CultureInfo.InvariantCulture));
    }
}
