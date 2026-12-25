// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.Agents.Stores.FileSystem;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Stores;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Agents.Tests.Scenarios;

/// <summary>
/// What a person and an agent do together, from the first message to the stored thread. Each scenario is a file in Scripts, says itself what it expects, and has its whole transcript
/// in a golden file, so that a change of any event shows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-002")]
[Requirement("TR-AGT-001")]
public sealed class ScenarioTests
{
    private const string Prefix = "Scenarios.";

    public static IEnumerable<string> Names => typeof(ScenarioTests).Assembly.GetManifestResourceNames()
        .Where(name => name.StartsWith(Prefix, StringComparison.Ordinal))
        .Select(name => Path.GetFileNameWithoutExtension(name[Prefix.Length..]))
        .Order(StringComparer.Ordinal);

    [TestMethod]
    [DynamicData(nameof(Names))]
    public async Task Scenario_HasItsTranscript(string name)
    {
        string first = await PlayAsync(name);
        Assert.AreEqual(first, await PlayAsync(name), "The same scenario gives the same transcript.");
        Snapshot.Match(first, name);
    }

    [TestMethod]
    public void Scenarios_CoverWhatTheSpecLists()
    {
        CollectionAssert.IsSubsetOf(
            (string[])
            [
                "approval-accepted", "approval-declined", "approval-expired", "approval-stale", "budget-exceeded", "cancel-in-a-batch", "deck-from-a-prompt",
                "edit-of-a-person-during-a-run", "edit-with-a-selection", "model-failure-and-retry", "outline-review-with-edits", "question-to-the-person", "restart", "undo-after-a-run",
            ],
            Names.ToArray());
    }

    [TestMethod]
    [Requirement("FR-AGT-026")]
    public async Task Restart_OnFiles_IsTheSameAsInMemory()
    {
        using var folder = new TestTempDirectory();
        using var stores = FileSystemStores.Open(folder.Path);
        await using var runner = new ScenarioRunner(Read("restart"), options => options.With(stores));
        Assert.AreEqual(await PlayAsync("restart"), await runner.RunAsync());
    }

    /// <summary>Ends the process at every step that writes something. A host that starts on what is left has a whole deck and a whole thread, and works on.</summary>
    [TestMethod]
    [TestCategory(TestCategories.Slow)]
    [Timeout(TestTimeouts.Slow)]
    [Requirement("FR-AGT-026")]
    public async Task Crash_AtEveryWriteStep_LeavesAWorkspaceThatOpens()
    {
        int steps;
        using (var folder = new TestTempDirectory())
        {
            var files = new StoppingFiles();
            using var stores = FileSystemStores.Open(folder.Path, files);
            int before = files.Steps;
            await using (var runner = new ScenarioRunner(Read("restart"), options => options.With(stores)))
            {
                _ = await runner.RunAsync();
            }

            steps = files.Steps - before;
        }

        Assert.IsGreaterThan(10, steps);
        var titles = new System.Collections.Concurrent.ConcurrentDictionary<string, bool>();
        await Parallel.ForEachAsync(Enumerable.Range(1, steps), new ParallelOptions { MaxDegreeOfParallelism = 4 }, async (stop, _) => titles[await CrashAsync(stop)] = true);
        CollectionAssert.AreEquivalent((string[])["", "One", "Kept", "Kept on"], titles.Keys.ToArray(), "Each state of the deck is there after one of the stops.");
    }

    // Returns the title of the only slide after the crash, or nothing when there is no workspace yet.
    private static async Task<string> CrashAsync(int stop)
    {
        using var folder = new TestTempDirectory();
        var files = new StoppingFiles();
        using (var stores = FileSystemStores.Open(folder.Path, files))
        {
            files.StopAt(stop);
            var runner = new ScenarioRunner(Read("restart"), options => options.With(stores));
            try
            {
                _ = await runner.RunAsync();
            }
            catch (Exception exception) when (exception is StopException or AgentHostException or AssertFailedException)
            {
                // What the person sees of it is not the point here.
            }

            try
            {
                await runner.DisposeAsync();
            }
            catch (Exception exception) when (exception is StopException or AgentHostException)
            {
            }
        }

        using var again = FileSystemStores.Open(folder.Path);
        await using var host = new AgentHost(TestHost.Options().With(again));
        IReadOnlyList<WorkspaceInfo> workspaces = await host.Workspaces.ListAsync(ScenarioRunner.Person);
        if (workspaces.Count == 0)
        {
            return string.Empty;
        }

        string workspace = Assert.ContainsSingle(workspaces).Id;
        string title = Assert.ContainsSingle(await host.TitlesAsync(ScenarioRunner.Person, workspace));
        foreach (ThreadInfo thread in await host.Threads.ListAsync(ScenarioRunner.Person, workspace))
        {
            Assert.HasCount(thread.MessageCount, (await host.Threads.GetAsync(ScenarioRunner.Person, workspace, thread.Id)).Messages);
        }

        _ = await host.ApplyAsync(ScenarioRunner.Person, workspace, Runs.RunTest.SetTitle("slide:256", "Works on"));
        _ = await host.LogAsync(ScenarioRunner.Person, workspace);
        return title;
    }

    private static async Task<string> PlayAsync(string name)
    {
        await using var runner = new ScenarioRunner(Read(name));
        return await runner.RunAsync();
    }

    private static string Read(string name)
    {
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(Prefix + name + ".json")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
