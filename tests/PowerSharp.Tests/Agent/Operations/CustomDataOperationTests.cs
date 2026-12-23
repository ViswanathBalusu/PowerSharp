// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the tag and custom XML operations (T07.20.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class CustomDataOperationTests
{
    private const string Item = "6b1f3c1a-2a4e-4a57-9a1c-0d6f2f6b8d31";

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Tags_AreSetAndRemovedOnDeckAndSlide()
    {
        (Presentation deck, _) = PartOps.Apply("""
            { "op": "setTags", "target": "deck", "set": { "source": "crm", "gone": "x" } },
            { "op": "setTags", "target": "deck", "remove": [ "gone" ], "set": { "source": "erp" } },
            { "op": "setTags", "target": "@B", "set": { "kind": "cover" } }
            """);
        using (deck)
        {
            Assert.AreEqual("erp", deck.CustomData.Tags["source"]);
            Assert.HasCount(1, deck.CustomData.Tags);
            Assert.AreEqual("cover", deck.Slides[1].CustomData.Tags["kind"]);
        }

        _ = Error("""{ "op": "setTags", "target": "deck", "set": { "": "x" } }""", "PSA0709", "/set");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void CustomXml_IsAddedAttachedAndDeleted()
    {
        (Presentation deck, _) = PartOps.Apply($$"""{ "op": "addCustomXmlPart", "xml": "<r xmlns=\"urn:x\"/>", "itemId": "{{Item}}", "attachTo": [ "@B" ] }""");
        using (deck)
        {
            Assert.AreSame(deck.CustomXmlParts[1], deck.Slides[1].CustomData.Parts.Single());
            ApplyResult again = Engine.ApplyJson(deck, $$"""{ "ops": [ { "op": "addCustomXmlPart", "xml": "<r/>", "itemId": "{{Item}}" } ] }""");
            Assert.AreEqual("PSA0711", again.Errors.Single().Code);
            ApplyResult removed = Engine.ApplyJson(deck, $$"""{ "ops": [ { "op": "deleteCustomXmlPart", "itemId": "{{Item}}" } ] }""");
            Assert.AreEqual(ApplyStatus.Applied, removed.Status, ErrorText(removed));
            Assert.HasCount(1, deck.CustomXmlParts);
        }

        _ = Error("""{ "op": "addCustomXmlPart", "xml": "<a><b></a>" }""", "PSA0710", "/xml");
        _ = Error("""{ "op": "addCustomXmlPart", "xml": "<!DOCTYPE a [<!ENTITY e \"x\">]><a>&e;</a>" }""", "PSA0710", "/xml");
        _ = Error($$"""{ "op": "deleteCustomXmlPart", "itemId": "{{Item}}" }""", "PSA3803", "/itemId");
    }
}
