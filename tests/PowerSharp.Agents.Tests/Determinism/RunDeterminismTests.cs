// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Formats;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Determinism;

/// <summary>
/// With a script, IDs that count and a clock that stands still, a run gives the same bytes each time. The hashes are in a golden file, and the test matrix runs this test on
/// every Tier 1 RID, so the same file is compared on each of them (TR-AGT-018). The weekly job, whose legs also have other time zones, compares the hashes with each other
/// (T36.16.03): when <c>POWERSHARP_DETERMINISM_HASHES</c> names a file, they are added to it. The golden file has the parts of the deck unpacked, because what the Deflate encoder gives
/// can differ between runtimes (D-034), and the run lays out no text, because the fonts of a machine are its own.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-AGT-010")]
[Requirement("TR-AGT-018")]
[Requirement("TR-AGT-001")]
public sealed class RunDeterminismTests
{
    // Five whole runs, one after the other.
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    public async Task Run_WithToolCalls_GivesTheSameBytesEverywhere()
    {
        (string first, byte[] deck) = await RunAsync();
        for (int i = 0; i < 4; i++)
        {
            (string again, byte[] other) = await RunAsync();
            Assert.AreEqual(first, again);
            CollectionAssert.AreEqual(deck, other);
        }

        if (Environment.GetEnvironmentVariable("POWERSHARP_DETERMINISM_HASHES") is { Length: > 0 } file)
        {
            // The conformance tests write the file first; see .github/workflows/weekly.yml.
            await File.AppendAllLinesAsync(file, HashLines(first), CancellationToken.None);
        }

        Snapshot.Match(first);
    }

    // The comparison needs a different input for every line, and two files of the stores can have the same name.
    [TestMethod]
    public void HashLines_AreWhatTheComparisonReads()
    {
        CollectionAssert.AreEqual(
            (string[])["agent-run\t0 events\tab12", "agent-run\t1 thread.json\tcd34", "agent-run\t2 thread.json\tef56"],
            HashLines("events ab12\nthread.json cd34\nthread.json ef56\n").ToArray());
    }

    [TestMethod]
    [DataRow("InterNetwork:16:{31,144,127,0,0,1,0,0,0,0,0,0,0,0}", true)]
    [DataRow("InterNetwork:16:{1,187,192,0,2,1,0,0,0,0,0,0,0,0}", false)]
    [DataRow("InterNetworkV6:28:{31,144,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,0,1,0,0,0,0}", true)]
    [DataRow("InterNetworkV6:28:{31,144,0,0,0,0,0,0,0,0,0,0,0,0,0,0,255,255,127,0,0,1,0,0,0,0}", true)]
    [DataRow("InterNetworkV6:28:{1,187,0,0,0,0,32,1,13,184,0,0,0,0,0,0,0,0,0,0,0,1,0,0,0,0}", false)]
    [DataRow("localhost", true)]
    [DataRow("127.0.0.1", true)]
    [DataRow("models.example", false)]
    [DataRow("192.0.2.7", false)]
    public void Guard_Address_IsThisMachineOrNot(string address, bool isLoopback)
    {
        using var guard = new NetworkGuard();
        guard.Note(address);
        if (isLoopback)
        {
            guard.Verify();
        }
        else
        {
            Assert.Contains(address, Assert.ThrowsExactly<AssertFailedException>(guard.Verify).Message);
            guard.Verify();
        }
    }

    /// <summary>
    /// The guard gets the events of the runtime. This project has chat clients in it, so it may use no socket itself (TR-AIS-001); a name of this machine is enough to see it.
    /// </summary>
    [TestMethod]
    public async Task Guard_ListensToTheRuntime()
    {
        using var guard = new NetworkGuard();
        _ = await System.Net.Dns.GetHostAddressesAsync("localhost");
        Assert.IsGreaterThan(0, guard.Seen);
        guard.Verify();
    }

    private static IEnumerable<string> HashLines(string hashes)
    {
        return hashes.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static (line, index) => "agent-run\t" + index.ToString(CultureInfo.InvariantCulture) + " " + line.Replace(' ', '\t'));
    }

    private static async Task<(string Hashes, byte[] Deck)> RunAsync()
    {
        using var folder = new TestTempDirectory();
        var text = new StringBuilder();
        byte[] deck = [];
        using (var stores = FileSystemStores.Open(folder.Path))
        {
            var usage = new UsageContent(new UsageDetails { InputTokenCount = 1234, OutputTokenCount = 56 });
            await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(
                new ChatScript()
                    .Turn(turn => turn.RespondWithContents(
                        new TextContent("I look first."), RunTest.Call("a", "describe_presentation"), RunTest.Call("b", "lint_presentation"), RunTest.Call("c", "find_text", """{"query":"o"}"""), usage))
                    .Turn(turn => turn.RespondWithFunctionCalls(
                        RunTest.Apply("d", RunTest.SetTitle("slide:256", "Größe 😀"), """{"op":"addSlide","layout":{"type":"titleOnly"},"placeholders":{"title":"Three"}}"""),
                        RunTest.Call("e", "undo"),
                        RunTest.Apply("h", """{"op":"addComment","slide":"slide:256","text":"Check this.","author":{"name":"Reviewer"}}"""),
                        RunTest.Apply("f", RunTest.SetTitle("slide:257", "Second")),
                        RunTest.Call("g", "no_such_tool")))
                    .Turn(turn => turn.StreamText("Do", "ne.")),
                options => options.With(stores) with { Session = options.Session with { Layout = LayoutServices.None } }));
            List<AgentEvent> events = await test.RunAsync("Please change it.", new ClientState { CurrentSlide = ElementRef.Parse("slide:256") });
            RunTest.AssertCompleted(events);
            CollectionAssert.AreEqual((string[])["g"], events.OfType<ToolCallResult>().Where(item => item.IsError).Select(item => item.ToolCallId).ToArray());
            Add("events", Encoding.UTF8.GetBytes(string.Join('\n', events.Select(item => item.ToJson()))));
            Add("state", Encoding.UTF8.GetBytes((await test.StateAsync()).ToJson()));
        }

        foreach (string file in Directory.EnumerateFiles(folder.Path, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            // The names of the folders of principals are hashes; the lock file has nothing in it.
            string name = Path.GetFileName(file);
            if (name.EndsWith(".json", StringComparison.Ordinal))
            {
                Add(name, await File.ReadAllBytesAsync(file));
            }
            else if (name.EndsWith(".pptx", StringComparison.Ordinal))
            {
                deck = await File.ReadAllBytesAsync(file);
                Add(name, Unpack(deck));
            }
        }

        Assert.IsNotEmpty(deck);
        return (text.ToString(), deck);

        void Add(string name, byte[] data)
        {
            _ = text.Append(name).Append(' ').Append(Convert.ToHexStringLower(SHA256.HashData(data))).Append('\n');
        }
    }

    // The names and the contents of the parts, in the order of the file.
    private static byte[] Unpack(byte[] package)
    {
        using var archive = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var all = new MemoryStream();
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            all.Write(Encoding.UTF8.GetBytes(entry.FullName + "\n" + entry.Length.ToString(CultureInfo.InvariantCulture) + "\n"));
            using Stream part = entry.Open();
            part.CopyTo(all);
        }

        return all.ToArray();
    }
}
