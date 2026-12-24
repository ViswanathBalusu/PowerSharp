// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-207")]
public sealed class AiChangeRecordTests
{
    [TestMethod]
    public void ARecord_NamesTheElement_TheFeature_TheModelAndTheTime()
    {
        AiChangeSet set = AiChangeRecords.CreateSet(
            "notes", "model-2", new DisclosureOptionsOfTests(), [new AiChange(ElementRef.Deck, AiChangeKind.Edited), new AiChange(ElementRef.Deck, AiChangeKind.Generated), new AiChange(ElementRef.Deck, AiChangeKind.Edited)]);

        IReadOnlyList<AiChangeRecord> records = AiChangeRecords.ToRecords(set);

        Assert.HasCount(2, records, "The same change counts once.");
        Assert.AreEqual(new AiChangeRecord(ElementRef.Deck, AiChangeKind.Edited, "notes", "model-2", DisclosureDecks.Time), records[0]);
    }

    [TestMethod]
    [DataRow("answered", "asked", "chat", "answered")]
    [DataRow(null, "asked", "chat", "asked")]
    [DataRow(" ", null, "chat", "chat")]
    [DataRow(null, null, null, "unknown")]
    [DataRow("a\u0000b\n", null, null, "ab")]
    public void TheModel_IsTheOneThatAnswered(string? reported, string? asked, string? chat, string expected)
    {
        var options = new DisclosureOptionsOfTests { ModelId = asked, ChatOptions = new ChatOptions { ModelId = chat } };

        Assert.AreEqual(expected, AiChangeRecords.CreateSet("notes", reported, options, []).ModelId);
    }

    [TestMethod]
    public void ALongModelId_IsCutBetweenCharacters()
    {
        string id = AiChangeRecords.CreateSet("notes", new string('a', 255) + "\U0001F600", new DisclosureOptionsOfTests(), []).ModelId;

        Assert.AreEqual(new string('a', 255), id);
    }
}
