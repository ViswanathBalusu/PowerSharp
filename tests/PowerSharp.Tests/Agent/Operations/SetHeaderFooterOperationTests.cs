// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of setHeaderFooter (T07.20.02).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class SetHeaderFooterOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SlidesScope_IsAsTheTypedCall()
    {
        _ = Same(
            """{ "op": "setHeaderFooter", "scope": "slides", "footer": { "text": "Contoso" }, "slideNumber": { "visible": true } }""",
            static deck => deck.HeaderFooter.Apply(new HeaderFooterSettings(FooterText: "Contoso", SlideNumberVisible: true)));
        _ = Same(
            """{ "op": "setHeaderFooter", "scope": "slides", "dateTime": { "auto": { "format": "datetime2", "language": "en-US" } }, "excludeTitleSlides": true }""",
            static deck => deck.HeaderFooter.Apply(new HeaderFooterSettings(DateTime: DateTimeItem.Auto(PowerSharp.RichText.FieldType.DateTimeFormat(2), "en-US"), ExcludeTitleSlides: true)));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SlideList_ChangesThoseSlidesOnly()
    {
        (Presentation deck, _) = PartOps.Apply("""{ "op": "setHeaderFooter", "scope": "slides", "slides": [ "@B" ], "footer": { "text": "Only here" } }""");
        using (deck)
        {
            Assert.AreEqual("Only here", deck.Slides[1].HeaderFooter.FooterText);
            Assert.IsFalse(deck.Slides[2].HeaderFooter.IsFooterVisible);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void HeaderOnSlides_And_BadDates_AreRefused()
    {
        _ = Error("""{ "op": "setHeaderFooter", "scope": "slides", "header": { "text": "x" } }""", "PSA0705", "/header");
        _ = Error("""{ "op": "setHeaderFooter", "scope": "slides", "dateTime": { "fixedText": "May", "auto": {} } }""", "PSA3805", "/dateTime");
        _ = Error("""{ "op": "setHeaderFooter", "scope": "slides", "dateTime": { "auto": { "format": "datetime14" } } }""", "PSA3806", "/format");
    }
}
