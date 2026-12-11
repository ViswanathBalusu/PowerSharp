// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Fuzz.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>Tests of the finding store of T36.06.07: de-duplication by signature, the layout of SR-TST-006 and the metadata (FR-TST-214).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FindingStoreTests
{
    private static readonly DateTimeOffset s_t0 = new(2026, 12, 11, 8, 0, 0, TimeSpan.Zero);

    private static Finding Make(byte[] input, int minutes = 0, long seed = 1, string target = "planted-bug")
    {
        // The signature of a planted exception: the same for every input, because only the stack counts.
        var planted = new PlantedBugTarget();
        FuzzExecution execution = Engine.RunInput(planted, "BUG"u8);
        return Finding.Create(target, execution.Verdict.Primary!, input, seed, Engine.EngineName, Engine.EngineVersion, s_t0.AddMinutes(minutes));
    }

    private static Finding Other(byte[] input)
    {
        FuzzExecution execution = Engine.RunInput(new TwoBugTarget(), "BBB"u8);
        return Finding.Create("planted-bug", execution.Verdict.Primary!, input, 5, Engine.EngineName, Engine.EngineVersion, s_t0);
    }

    [TestMethod]
    [Requirement("SR-TST-006")]
    public void Add_NewSignature_WritesTheFolderOfSrTst006()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);
        Finding finding = Make("a BUG here"u8.ToArray(), minutes: 3, seed: 42);

        FindingStoreResult result = store.Add(finding);

        Assert.AreEqual(FindingStoreAction.Created, result.Action);
        Assert.AreEqual(Path.Combine(temp.Path, "planted-bug", finding.Signature.Hash), result.Directory);
        CollectionAssert.AreEqual("a BUG here"u8.ToArray(), File.ReadAllBytes(Path.Combine(result.Directory, "input.bin")));
        Assert.IsFalse(File.Exists(Path.Combine(result.Directory, "minimized.bin")));
        Assert.AreEqual(finding.Signature.Text, File.ReadAllText(Path.Combine(result.Directory, "stack.txt")));
        var metadata = FindingMetadata.Parse(File.ReadAllText(Path.Combine(result.Directory, "meta.json")));
        Assert.AreEqual(42, metadata.Seed);
        Assert.AreEqual(Engine.EngineName, metadata.Engine);
        Assert.AreEqual(Engine.EngineVersion, metadata.EngineVersion);
        Assert.AreEqual(s_t0.AddMinutes(3), metadata.FirstSeen);
        Assert.AreEqual(s_t0.AddMinutes(3), metadata.LastSeen);
        Assert.AreEqual(0, Directory.GetFiles(result.Directory, "*.tmp").Length);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Add_SameSignature_KeepsTheSmallestInputAndTheTimesSeen()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);
        _ = store.Add(Make("a longer input with BUG in it"u8.ToArray(), minutes: 10, seed: 1));

        FindingStoreResult smaller = store.Add(Make("BUG!"u8.ToArray(), minutes: 20, seed: 2));
        FindingStoreResult larger = store.Add(Make("BUG and some more"u8.ToArray(), minutes: 30, seed: 3));
        FindingStoreResult earlier = store.Add(Make("BUG and some more"u8.ToArray(), minutes: 0, seed: 4));

        Assert.AreEqual(FindingStoreAction.Updated, smaller.Action);
        Assert.AreEqual(FindingStoreAction.Updated, larger.Action, "A later sighting moves the last-seen time.");
        Assert.AreEqual(FindingStoreAction.Updated, earlier.Action, "An earlier sighting moves the first-seen time.");
        Assert.HasCount(1, Directory.GetDirectories(Path.Combine(temp.Path, "planted-bug")));
        StoredFinding stored = store.Load().Single();
        CollectionAssert.AreEqual("BUG!"u8.ToArray(), stored.Input.ToArray());
        Assert.AreEqual(2, stored.Metadata.Seed, "The seed goes with the input it found.");
        Assert.AreEqual(s_t0, stored.Metadata.FirstSeen);
        Assert.AreEqual(s_t0.AddMinutes(30), stored.Metadata.LastSeen);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Add_SameFindingAgain_ChangesNothing()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);
        Finding finding = Make("BUG"u8.ToArray(), minutes: 5);
        _ = store.Add(finding);
        string meta = Path.Combine(temp.Path, "planted-bug", finding.Signature.Hash, "meta.json");
        string before = File.ReadAllText(meta);

        FindingStoreResult again = store.Add(finding);

        Assert.AreEqual(FindingStoreAction.Unchanged, again.Action);
        Assert.AreEqual(before, File.ReadAllText(meta));
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Add_OrderOfArrival_DoesNotChangeWhatIsStored()
    {
        Finding[] findings = [Make("BUG and a lot more"u8.ToArray(), 1, 1), Make("BUG!"u8.ToArray(), 2, 2), Make("BUG?"u8.ToArray(), 3, 3)];
        string[] results = new string[2];
        for (int run = 0; run < 2; run++)
        {
            using var temp = new TestTempDirectory();
            var store = new FindingStore(temp.Path);
            foreach (Finding finding in run == 0 ? findings : findings.Reverse())
            {
                _ = store.Add(finding);
            }

            StoredFinding stored = store.Load().Single();
            results[run] = Encoding.UTF8.GetString(stored.Input.Span) + "|" + stored.Metadata.Seed + "|" + stored.Metadata.ToJson();
        }

        Assert.AreEqual(results[0], results[1]);
        Assert.StartsWith("BUG!|2|", results[0]);
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Add_OtherSignature_GetsAFolderOfItsOwn()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);

        _ = store.Add(Make("BUG"u8.ToArray()));
        _ = store.Add(Other("BBB"u8.ToArray()));

        Assert.HasCount(2, store.Load());
        Assert.HasCount(2, Directory.GetDirectories(Path.Combine(temp.Path, "planted-bug")));
        Assert.HasCount(2, store.Load("planted-bug"));
        Assert.HasCount(0, store.Load("other-target"));
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Deduplicate_GroupsBySignature_AndKeepsTheSmallestInput()
    {
        Finding[] merged = [.. FindingStore.Deduplicate([Make("BUG, long"u8.ToArray(), 0), Other("BBB"u8.ToArray()), Make("BUG"u8.ToArray(), 4), Make("BUG, longer"u8.ToArray(), 9)])];

        Assert.HasCount(2, merged);
        CollectionAssert.AreEqual("BUG"u8.ToArray(), merged[0].Input.ToArray());
        Assert.AreEqual(s_t0, merged[0].FirstSeen);
        Assert.AreEqual(s_t0.AddMinutes(9), merged[0].LastSeen);
        CollectionAssert.AreEqual("BBB"u8.ToArray(), merged[1].Input.ToArray());
    }

    [TestMethod]
    public void Merge_FindingsOfDifferentSignatures_IsRefused()
    {
        Assert.ThrowsExactly<ArgumentException>(() => FindingStore.Merge(Make("BUG"u8.ToArray()), Other("BBB"u8.ToArray())));
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void SetMinimized_WritesTheMinimizedInput_AndKeepsASmallerOneThatIsThere()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);
        _ = store.Add(Make("xx BUG xx"u8.ToArray()));
        StoredFinding stored = store.Load().Single();
        Assert.IsNull(stored.Minimized);

        StoredFinding first = store.SetMinimized(stored, "BUG"u8.ToArray());
        StoredFinding second = store.SetMinimized(first, "BUG!!"u8.ToArray());

        CollectionAssert.AreEqual("BUG"u8.ToArray(), first.Minimized!.Value.ToArray());
        CollectionAssert.AreEqual("BUG"u8.ToArray(), second.Minimized!.Value.ToArray());
        CollectionAssert.AreEqual("BUG"u8.ToArray(), File.ReadAllBytes(Path.Combine(stored.Directory, "minimized.bin")));
        CollectionAssert.AreEqual("xx BUG xx"u8.ToArray(), second.Input.ToArray());
    }

    [TestMethod]
    [Requirement("FR-TST-214")]
    public void Load_FolderThatIsNotAFinding_IsSkipped_AndAddWritesItAgain()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);
        Finding finding = Make("BUG"u8.ToArray());
        FindingStoreResult stored = store.Add(finding);
        File.WriteAllText(Path.Combine(stored.Directory, "meta.json"), "{ not json");
        _ = Directory.CreateDirectory(Path.Combine(temp.Path, "planted-bug", "not-a-hash"));
        _ = Directory.CreateDirectory(Path.Combine(temp.Path, "bad name!", "0123456789abcdef"));

        Assert.HasCount(0, store.Load());
        FindingStoreResult again = store.Add(finding);

        Assert.AreEqual(FindingStoreAction.Created, again.Action);
        Assert.HasCount(1, store.Load());
    }

    [TestMethod]
    public void Load_RootThatDoesNotExist_IsEmpty()
    {
        Assert.HasCount(0, new FindingStore(Path.Combine(Path.GetTempPath(), "powersharp-no-such-root-" + Guid.NewGuid().ToString("N"))).Load());
    }

    [TestMethod]
    public void Add_TargetNameThatIsAPath_IsRefused()
    {
        using var temp = new TestTempDirectory();
        var store = new FindingStore(temp.Path);

        Assert.ThrowsExactly<ArgumentException>(() => store.Add(Make("BUG"u8.ToArray(), target: "..")));
    }
}
