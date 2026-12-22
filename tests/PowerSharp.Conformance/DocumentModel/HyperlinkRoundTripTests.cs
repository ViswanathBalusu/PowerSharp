// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Testing.Corpus;

namespace PowerSharp.Conformance.DocumentModel;

/// <summary>
/// The round trip of one fixture per hyperlink action, on a shape and on a text run, for both triggers (T07.07.06; TR-DOM-007, FR-DOM-222, FR-DOM-223). The generated fixtures cover
/// every action; the PowerPoint ones are made by corpus/fixtures/hyperlinks/New-HyperlinkDecks.ps1 and come from the corpus.
/// </summary>
[TestClass]
[TestCategory(TestCategories.RoundTrip)]
[Requirement("FR-DOM-222")]
[Requirement("FR-DOM-223")]
[Requirement("TR-DOM-007")]
public sealed class HyperlinkRoundTripTests
{
    private const string Odr = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/";
    private const string Url = "https://example.com/a?b=1#c";

    // Name, expected type, action attribute, relationship type and target.
    private static readonly (string Name, HyperlinkActionType Type, string? Action, string? RelationshipType, string? Target)[] s_actions =
    [
        ("no-action", HyperlinkActionType.NoAction, "ppaction://noaction", null, null),
        ("url", HyperlinkActionType.Url, null, "hyperlink", Url),
        ("mail", HyperlinkActionType.Url, null, "hyperlink", "mailto:team@example.com?subject=Hi"),
        ("invalid-url", HyperlinkActionType.Url, null, null, "http://exa mple.com/{x}"),
        ("first-slide", HyperlinkActionType.FirstSlide, "ppaction://hlinkshowjump?jump=firstslide", null, null),
        ("prev-slide", HyperlinkActionType.PreviousSlide, "ppaction://hlinkshowjump?jump=previousslide", null, null),
        ("next-slide", HyperlinkActionType.NextSlide, "ppaction://hlinkshowjump?jump=nextslide", null, null),
        ("last-slide", HyperlinkActionType.LastSlide, "ppaction://hlinkshowjump?jump=lastslide", null, null),
        ("end-show", HyperlinkActionType.EndShow, "ppaction://hlinkshowjump?jump=endshow", null, null),
        ("last-viewed", HyperlinkActionType.LastViewedSlide, "ppaction://hlinkshowjump?jump=lastslideviewed", null, null),
        ("slide", HyperlinkActionType.Slide, "ppaction://hlinksldjump", "slide", "slide1.xml"),
        ("custom-show", HyperlinkActionType.CustomShow, "ppaction://customshow?id=0&return=true", null, null),
        ("open-file", HyperlinkActionType.OpenFile, "ppaction://hlinkfile", "hyperlink", "notes.txt"),
        ("open-pres", HyperlinkActionType.OpenPresentation, "ppaction://hlinkpres?slideindex=1&slidetitle=", "hyperlink", "other.pptx"),
        ("media", HyperlinkActionType.StartStopMedia, "ppaction://media", null, null),
        ("macro", HyperlinkActionType.Macro, "ppaction://macro?name=Macro1", null, null),
        ("program", HyperlinkActionType.Program, "ppaction://program", "hyperlink", "notepad.exe"),
        ("ole-verb", HyperlinkActionType.OleVerb, "ppaction://ole?verb=1", null, null),
        ("unknown", HyperlinkActionType.Unknown, "ppaction://somethingnew?x=1", null, null),
    ];

    public static IEnumerable<object[]> Names => s_actions.Select(static a => new object[] { a.Name });

    [TestMethod]
    [DynamicData(nameof(Names))]
    public void GeneratedFixture_OfAnAction_LoadsAndRoundTrips(string name)
    {
        (string _, HyperlinkActionType Type, string? Action, string? RelationshipType, string? Target) action = s_actions.Single(a => a.Name == name);
        // PowerPoint keeps a string that is no URI in invalidUrl, without a relationship. A bare noaction link is not written back by the library (the element goes), so that one has a tooltip.
        string? extra = name switch
        {
            "invalid-url" => " invalidUrl=\"" + action.Target + "\"",
            "no-action" => " tooltip=\"Tip\"",
            _ => null,
        };
        byte[] package = Deck(action.Action, action.RelationshipType, action.Target, extra);

        using (Presentation presentation = FixtureRoundTrip.Load(package))
        {
            AssertUses(presentation, action.Type, expected: 4);
        }

        FixtureRoundTrip.AssertNoSemanticDiff(name, package);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)] // It reads every deck of the corpus, so it grows with it.
    public void PowerPointFixtures_LoadAndRoundTrip()
    {
        foreach (CorpusFile file in FixtureRoundTrip.PowerPointFixtures("feature:fixture-hyperlink"))
        {
            // The id ends in hyperlink-<action name of the table above>.
            string id = Path.GetFileNameWithoutExtension(file.Id);
            string name = id[(id.IndexOf("hyperlink-", StringComparison.Ordinal) + "hyperlink-".Length)..];
            byte[] package = file.ReadAllBytes();
            using (Presentation presentation = FixtureRoundTrip.Load(package))
            {
                // PowerPoint writes a link to a relative file, a presentation included, as a plain hyperlink without an action, which is a URL link.
                HyperlinkActionType type = name is "open-file" or "open-pres" ? HyperlinkActionType.Url : s_actions.Single(a => a.Name == name).Type;
                AssertUses(presentation, type, 4);
            }

            FixtureRoundTrip.AssertNoSemanticDiff(file.Id, package);
        }
    }

    private static void AssertUses(Presentation presentation, HyperlinkActionType type, int expected)
    {
        HyperlinkUse[] uses = [.. presentation.Hyperlinks];
        Assert.AreEqual(expected, uses.Length);
        Assert.AreEqual(expected / 2, uses.Count(static u => u.Trigger == HyperlinkTrigger.Click));
        foreach (HyperlinkUse use in uses)
        {
            Assert.AreEqual(type, use.Value.ActionType, use.ContainerRef);
        }
    }

    // One slide with a shape and a run, each with a click and a hover link of the same action.
    private static byte[] Deck(string? action, string? relationshipType, string? target, string? extra)
    {
        string id = relationshipType is null ? string.Empty : "rId50";
        string attributes = "r:id=\"" + id + "\"" + (action is null ? string.Empty : " action=\"" + SecurityElement.Escape(action) + "\"") + extra;
        string shapes =
            "<p:sp><p:nvSpPr><p:cNvPr id=\"10\" name=\"Button\"><a:hlinkClick " + attributes + "/><a:hlinkHover " + attributes + "/></p:cNvPr><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/></p:sp>"
            + "<p:sp><p:nvSpPr><p:cNvPr id=\"11\" name=\"Text\"/><p:cNvSpPr txBox=\"1\"/><p:nvPr/></p:nvSpPr><p:spPr/><p:txBody><a:bodyPr/><a:lstStyle/><a:p><a:r><a:rPr lang=\"en-US\">"
            + "<a:hlinkClick " + attributes + "/><a:hlinkMouseOver " + attributes + "/></a:rPr><a:t>Link</a:t></a:r></a:p></p:txBody></p:sp>";

        OpcBuilder builder = MinimalPptx.CreateBuilder();
        OpcPart slide = FixtureRoundTrip.Replace(builder, MinimalPptx.SlidePartName, "</p:spTree>", shapes + "</p:spTree>");
        if (relationshipType is not null)
        {
            _ = slide.AddRelationship(Odr + relationshipType, target!, id: id, targetMode: relationshipType == "hyperlink" ? OpcTargetMode.External : OpcTargetMode.Internal);
        }

        if (action is not null && action.StartsWith("ppaction://customshow", StringComparison.Ordinal))
        {
            OpcPart main = builder.Parts.Single(static part => part.PartName == MinimalPptx.PresentationPartName);
            string slideId = main.Relationships.Single(static r => r.Target.EndsWith("slides/slide1.xml", StringComparison.Ordinal)).Id!;
            string xml = main.Xml!;
            int notes = xml.IndexOf("<p:notesSz", StringComparison.Ordinal);
            string size = xml[notes..(xml.IndexOf("/>", notes, StringComparison.Ordinal) + 2)];
            _ = FixtureRoundTrip.Replace(
                builder, MinimalPptx.PresentationPartName, size, size + "<p:custShowLst><p:custShow name=\"Short\" id=\"0\"><p:sldLst><p:sld r:id=\"" + slideId + "\"/></p:sldLst></p:custShow></p:custShowLst>");
        }

        return builder.Build();
    }
}
