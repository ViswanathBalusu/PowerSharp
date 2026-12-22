// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;

namespace PowerSharp.Tests.SmartArt;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-025")]
[Requirement("FR-SMA-026")]
[Requirement("FR-SMA-027")]
public sealed class NodeKeyTests
{
    private const string Id = "{8A3C0000-0000-0000-0000-00000000000B}";

    [TestMethod]
    [DataRow("0", 0L)]
    [DataRow("17", 17L)]
    [DataRow("2147483647", 2_147_483_647L)]
    public void IntegerId_IsItsOwnKey(string modelId, long expected)
    {
        Assert.AreEqual(expected, SmartArtNodeKey.FromModelId(modelId).Value);
        Assert.AreEqual(modelId, new SmartArtNodeKey(expected).ToString());
    }

    // The specification of XXH32 gives 0x02CC5D05 for no input with seed 0.
    [TestMethod]
    public void OtherId_IsHashed()
    {
        Assert.AreEqual(1_000_000_000L + (0x02CC5D05L % 1_000_000_000L), SmartArtNodeKey.FromModelId(string.Empty).Value);
        Assert.AreEqual(SmartArtNodeKey.FromModelId(Id), SmartArtNodeKey.FromModelId(Id.ToLowerInvariant()));
        foreach (string id in (string[])[Id, "-1", "+1", " 1", "2147483648"])
        {
            Assert.IsInRange(1_000_000_000L, 1_999_999_999L, SmartArtNodeKey.FromModelId(id).Value);
        }
    }

    [TestMethod]
    public void Collision_TakesTheNextFreeKey_InTheOrderOfThePoints()
    {
        // 007 and 7 are different IDs with the key 7. 007 moves to 8, so 8 moves to 9 and 9 to 10.
        SmartArtDiagram diagram = Create("7", "007", "8", "9");

        Assert.AreEqual("7,8,9,10", string.Join(',', diagram.Nodes.Select(static node => node.Key)));
        Assert.AreEqual("007", diagram.FindNode(new SmartArtNodeKey(8))!.ModelId);
    }

    [TestMethod]
    public void Lookups_FindTheNode_OrNull()
    {
        SmartArtDiagram diagram = Create("7", Id);
        SmartArtNode node = diagram.Nodes[1];

        Assert.AreSame(node, diagram.FindNode(node.Key));
        Assert.AreSame(node, diagram.FindNodeByModelId(Id.ToLowerInvariant()));
        Assert.AreSame(diagram.Document, diagram.FindNodeByModelId("0"));
        Assert.IsNull(diagram.FindNode(new SmartArtNodeKey(0)), "The document node has no key.");
        Assert.IsNull(diagram.FindNode(new SmartArtNodeKey(-1)));
        Assert.IsNull(diagram.FindNodeByModelId("5"));
        Assert.ThrowsExactly<InvalidOperationException>(() => diagram.Document.Key);
    }

    [TestMethod]
    public void RemovedNode_IsNotFound_AndHasNoKey()
    {
        SmartArtDiagram diagram = Create("7", "8");
        SmartArtNode node = diagram.Nodes[0];

        _ = diagram.Data.PointList.Items.DetachItem(node.Point);

        Assert.IsNull(diagram.FindNode(new SmartArtNodeKey(7)));
        Assert.IsNull(diagram.FindNodeByModelId("7"));
        Assert.ThrowsExactly<InvalidOperationException>(() => node.Key);
    }

    [TestMethod]
    [TestCategory(TestCategories.RoundTrip)]
    public void Keys_AreTheSame_AfterSaveAndReload()
    {
        var deck = new SmartArtDeck
        {
            Data = "<dgm:ptLst><dgm:pt modelId=\"0\" type=\"doc\"/><dgm:pt modelId=\"" + Id + "\"/><dgm:pt modelId=\"4\"/></dgm:ptLst><dgm:cxnLst>"
                + "<dgm:cxn modelId=\"5\" srcId=\"0\" destId=\"" + Id + "\" srcOrd=\"0\" destOrd=\"0\"/><dgm:cxn modelId=\"6\" srcId=\"0\" destId=\"4\" srcOrd=\"1\" destOrd=\"0\"/></dgm:cxnLst>",
        };
        using Presentation presentation = deck.Load();
        using Presentation again = SmartArtDeck.Reload(presentation);

        long[] before = Keys(presentation);
        Assert.HasCount(2, before);
        Assert.AreEqual(4, before[1]);
        CollectionAssert.AreEqual(before, Keys(again));

        static long[] Keys(Presentation presentation)
        {
            return [.. SmartArtDeck.FrameOf(presentation).Diagram.Nodes.Select(static node => node.Key.Value)];
        }
    }

    [TestMethod]
    public void NewModelIds_AreBracedGuids_ThatTheSeedDetermines()
    {
        string[] first = Allocate(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11));

        CollectionAssert.AreEqual(first, Allocate(new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)));
        CollectionAssert.AreNotEqual(first, Allocate(new Guid(2, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11)));
        Assert.AreNotEqual(first[0], first[1]);
        foreach (string id in first)
        {
            Assert.AreEqual(Guid.ParseExact(id, "B").ToString("B").ToUpperInvariant(), id);
        }

        static string[] Allocate(Guid seed)
        {
            var ids = new DeterministicIds(seed);
            SmartArtDiagram diagram = Create("7");
            return [ModelIdAllocator.Allocate(ids, diagram.Data), ModelIdAllocator.Allocate(ids, diagram.Data)];
        }
    }

    [TestMethod]
    public void NewModelId_SkipsTheIdsOfTheDiagram()
    {
        var seed = new Guid(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11);
        SmartArtDiagram diagram = Create("7");
        string taken = ModelIdAllocator.Allocate(new DeterministicIds(seed), diagram.Data);
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint(taken));

        Assert.AreNotEqual(taken, ModelIdAllocator.Allocate(new DeterministicIds(seed), diagram.Data));
    }

    // A document point 0 with the nodes under it.
    private static SmartArtDiagram Create(params string[] nodes)
    {
        SmartArtDiagram diagram = new SmartArtFrame().Diagram;
        diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("0", PointType.Document));
        for (int i = 0; i < nodes.Length; i++)
        {
            diagram.Data.PointList.Items.AttachLast(new SmartArtPoint(nodes[i]));
            diagram.Data.ConnectionList.Items.AttachLast(new SmartArtConnection("c" + i, ConnectionType.ParentOf, "0", nodes[i], (uint)i));
        }

        return diagram;
    }
}
