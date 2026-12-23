// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Ids;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-008")]
public sealed class IdSourceTests
{
    [TestMethod]
    public void New_EveryKind_HasItsLetterAnd32Digits()
    {
        foreach ((EntityKind kind, char letter) in new[]
        {
            (EntityKind.Workspace, 'w'), (EntityKind.Thread, 't'), (EntityKind.Message, 'm'), (EntityKind.Run, 'r'),
            (EntityKind.Interaction, 'i'), (EntityKind.Artifact, 'a'), (EntityKind.Upload, 'u'),
        })
        {
            string id = EntityId.New(RandomIdSource.Instance, kind);

            StringAssert.Matches(id, new($"^{letter}_[0-9a-f]{{32}}$"));
            Assert.IsTrue(EntityId.Is(id, kind));
            Assert.AreEqual(1, Enum.GetValues<EntityKind>().Count(other => EntityId.Is(id, other)));
        }
    }

    [TestMethod]
    public void NextValue_ManyValues_UsesAll128Bits()
    {
        const int Count = 4096;
        var values = new HashSet<UInt128>();
        int[] ones = new int[128];
        for (int i = 0; i < Count; i++)
        {
            UInt128 value = RandomIdSource.Instance.NextValue(EntityKind.Workspace);
            Assert.IsTrue(values.Add(value));
            for (int bit = 0; bit < 128; bit++)
            {
                ones[bit] += (int)((value >> bit) & 1);
            }
        }

        // Each bit is set in half of the values. Ten standard deviations (32 each) are never reached by chance.
        Assert.IsTrue(ones.All(count => Math.Abs(count - (Count / 2)) < 320), string.Join(' ', ones));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("w_")]
    [DataRow("w_0000000000000000000000000000000")]
    [DataRow("w_000000000000000000000000000000000")]
    [DataRow("w_0000000000000000000000000000000A")]
    [DataRow("W_00000000000000000000000000000001")]
    [DataRow("w-00000000000000000000000000000001")]
    [DataRow("w_../0000000000000000000000000001")]
    [DataRow("w_0000000000000000000000000000000\u0661")]
    public void Is_OtherText_IsRefused(string? text)
    {
        Assert.IsFalse(EntityId.Is(text, EntityKind.Workspace));
    }

    [TestMethod]
    public void FixedIdSource_TwoSources_GiveTheSameIds()
    {
        var first = new FixedIdSource();
        var second = new FixedIdSource();

        Assert.AreEqual("w_00000000000000000000000000000001", EntityId.New(first, EntityKind.Workspace));
        Assert.AreEqual("r_00000000000000000000000000000002", EntityId.New(first, EntityKind.Run));
        _ = second.NextValue(EntityKind.Workspace);
        Assert.AreEqual((UInt128)2, second.NextValue(EntityKind.Run));
    }
}
