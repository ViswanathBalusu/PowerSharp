// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the show settings and custom show operations (T07.20.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class SlideShowOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Settings_AreAsTheTypedCalls()
    {
        _ = Same(
            """{ "op": "setSlideShowSettings", "mode": "kiosk", "kioskRestartSeconds": 90, "loop": true, "range": { "from": 2, "to": 3 } }""",
            static deck =>
            {
                deck.SlideShow.Mode = SlideShowMode.Kiosk;
                deck.SlideShow.KioskRestart = TimeSpan.FromSeconds(90);
                deck.SlideShow.Loop = true;
                deck.SlideShow.Range = SlideShowRange.FromSlides(2, 3);
            });
        _ = Error("""{ "op": "setSlideShowSettings", "mode": "present", "range": { "from": 1, "to": 9 } }""", "PSA0706", "/range");
        _ = Error("""{ "op": "setSlideShowSettings", "mode": "present", "range": { "customShow": 7 } }""", "PSA0706", "/customShow");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CustomShows_AreAddedChangedAndDeleted()
    {
        (Presentation deck, _) = PartOps.Apply("""
            { "op": "addCustomShow", "name": "Short", "slides": [ "@A", "@C", "@A" ] },
            { "op": "addCustomShow", "name": "Other", "slides": [ "@B" ] }
            """);
        using (deck)
        {
            CustomShow show = deck.CustomShows[0];
            CollectionAssert.AreEqual((Slide[])[deck.Slides[0], deck.Slides[2], deck.Slides[0]], show.Slides.ToArray());
            ApplyResult changed = Engine.ApplyJson(deck, Json("{ \"ops\": [ { \"op\": \"updateCustomShow\", \"showId\": " + show.Id + ", \"name\": \"Long\", \"slides\": [ \"@B\" ] }, { \"op\": \"setSlideShowSettings\", \"mode\": \"present\", \"range\": { \"customShow\": " + show.Id + " } }, { \"op\": \"deleteCustomShow\", \"showId\": " + deck.CustomShows[1].Id + " } ] }"));
            Assert.AreEqual(ApplyStatus.Applied, changed.Status, ErrorText(changed));
            Assert.AreEqual("Long", deck.CustomShows.Single().Name);
            Assert.AreSame(show, deck.SlideShow.Range.Show);
        }

        _ = Error("""{ "op": "deleteCustomShow", "showId": 9 }""", "PSA0707", "/showId");
        _ = Error("""{ "op": "updateCustomShow", "showId": 9 }""", "PSA0707", "/showId");
        using Presentation twice = Deck();
        _ = twice.CustomShows.Add("Short", [twice.Slides[0]]);
        ApplyResult refused = Engine.ApplyJson(twice, Json("""{ "ops": [ { "op": "addCustomShow", "name": "SHORT", "slides": [ "@A" ] } ] }"""));
        Assert.AreEqual("PSA0708", refused.Errors.Single().Code);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ViewProperties_SetGridAndGuides()
    {
        (Presentation deck, _) = PartOps.Apply("""{ "op": "setViewProperties", "showComments": false, "gridSpacing": { "x": 76200, "y": 76200 }, "guides": { "view": "slide", "add": [ { "orientation": "vertical", "position": "3in" } ] } }""");
        using (deck)
        {
            Assert.IsFalse(deck.ViewProperties.EffectiveShowComments);
            Assert.AreEqual(Length.FromInches(3), deck.ViewProperties.Slide!.Guides.Single().Position);
        }

        _ = Error("""{ "op": "setViewProperties", "guides": { "view": "slide", "add": [ { "orientation": "horizontal", "position": "99in" } ] } }""", "PSA3806", "/position");
    }
}
