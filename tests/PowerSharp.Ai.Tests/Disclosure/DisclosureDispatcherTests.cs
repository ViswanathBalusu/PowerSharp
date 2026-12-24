// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-207")]
public sealed class DisclosureDispatcherTests
{
    [TestMethod]
    public void TheHook_GetsEachChangeSet_InTheTransactionOfTheChange()
    {
        using Presentation deck = DisclosureDecks.Create();
        long version = deck.Version;
        var hook = new RecordingHook();

        IReadOnlyList<AiChangeRecord> records = DisclosureDispatcher.Run(deck, "rename", "model-2", new DisclosureOptionsOfTests { Disclosure = hook }, DisclosureDecks.Rename);

        AiChangeSet set = hook.Sets.Single();
        Assert.AreEqual("rename", set.Feature);
        Assert.AreEqual("model-2", set.ModelId);
        Assert.AreEqual(DisclosureDecks.Time, set.Time);
        CollectionAssert.AreEqual(set.Changes.Select(static change => change.Ref).ToArray(), records.Select(static record => record.Ref).ToArray());
        Assert.AreNotEqual(version, deck.Version);
    }

    [TestMethod]
    public void AHookThatFails_UndoesTheChange()
    {
        using Presentation deck = DisclosureDecks.Create();
        var hook = new RecordingHook { Called = static () => throw new InvalidOperationException("No.") };

        _ = Assert.ThrowsExactly<InvalidOperationException>(
            () => DisclosureDispatcher.Run(deck, "rename", null, new DisclosureOptionsOfTests { Disclosure = hook }, DisclosureDecks.Rename));

        Assert.IsNull(deck.Properties.Core.Title);
        Assert.AreEqual(DisclosureDecks.ShapeName, DisclosureDecks.ShapeOf(deck).Name);
    }

    [TestMethod]
    public void WithoutAHook_TheRecordsAreMade()
    {
        using Presentation deck = DisclosureDecks.Create();

        Assert.HasCount(1, DisclosureDispatcher.Run(deck, "rename", null, new DisclosureOptionsOfTests(), DisclosureDecks.Rename));
    }

    [TestMethod]
    public void WithoutAChange_TheHookIsNotCalled()
    {
        using Presentation deck = DisclosureDecks.Create();
        var hook = new RecordingHook();

        Assert.IsEmpty(DisclosureDispatcher.Run(deck, "rename", null, new DisclosureOptionsOfTests { Disclosure = hook }, static _ => []));
        Assert.IsEmpty(hook.Sets);
    }

    private sealed class RecordingHook : IAiDisclosureHook
    {
        public List<AiChangeSet> Sets { get; } = [];

        public Action? Called { get; set; }

        public void OnChanged(Presentation presentation, AiChangeSet changeSet)
        {
            Sets.Add(changeSet);
            Called?.Invoke();
        }
    }
}
