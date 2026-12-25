// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentServer.Cli;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests.Cli;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-369")]
public sealed class PrincipalDataCommandTests
{
    [TestMethod]
    public async Task List_NamesEveryFileOfThePrincipal_AndDeletesNothing()
    {
        using var root = new TestTempDirectory();
        (string ann, string bob) = await FillAsync(root);
        string[] before = Files(root);
        (int code, string output, _) = Run(root, "--principal-data", ann);
        Assert.AreEqual(0, code, output);
        string[] expected = [.. before.Where(file => file.StartsWith(DirectoryOf(ann), StringComparison.Ordinal))];
        Assert.IsGreaterThan(4, expected.Length);
        foreach (string file in expected)
        {
            Assert.Contains(file, output);
        }

        Assert.DoesNotContain(DirectoryOf(bob), output);
        Assert.Contains("Nothing was deleted.", output);
        CollectionAssert.AreEqual(before, Files(root));
    }

    [TestMethod]
    public async Task Deletion_WithTheFlag_RemovesAllOfOnePrincipalAndNothingOfAnother()
    {
        using var root = new TestTempDirectory();
        (string ann, string bob) = await FillAsync(root);
        string[] ofOthers = [.. Files(root).Where(file => !file.StartsWith(DirectoryOf(ann), StringComparison.Ordinal))];
        Assert.IsTrue(ofOthers.Any(file => file.StartsWith(DirectoryOf(bob), StringComparison.Ordinal)));
        (int code, string output, _) = Run(root, "--principal-data=" + ann, "--delete-all-of-it");
        Assert.AreEqual(0, code, output);
        Assert.Contains(" deleted.", output);
        CollectionAssert.AreEqual(ofOthers, Files(root));
        Assert.IsFalse(Directory.Exists(root.GetPath("data/" + DirectoryOf(ann))));
        Assert.Contains("Nothing is stored", Run(root, "--principal-data", ann).Output);

        // The server starts on what is left, and the other principal has all of it.
        await using TestServer server = await TestServer.StartAsync(dataRoot: root.GetPath("data"));
        Assert.AreEqual(0, (await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces")).GetProperty("workspaces").GetArrayLength());
        Assert.AreEqual(1, (await server.CallAsync(HttpMethod.Get, "/api/v1/workspaces", token: TestServer.Bob)).GetProperty("workspaces").GetArrayLength());
    }

    [TestMethod]
    public async Task Command_WhileAServerUsesTheDataRoot_IsRefused()
    {
        using var root = new TestTempDirectory();
        (string ann, _) = await FillAsync(root);
        await using (await TestServer.StartAsync(dataRoot: root.GetPath("data")))
        {
            string[] before = Files(root);
            foreach (string[] flags in (string[][])[[], ["--delete-all-of-it"]])
            {
                (int code, string output, string error) = Run(root, ["--principal-data", ann, .. flags]);
                Assert.AreEqual(2, code);
                Assert.AreEqual(string.Empty, output);
                Assert.Contains("Another host uses the data root", error);
            }

            CollectionAssert.AreEqual(before, Files(root));
        }
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task Links_AreRemovedAndNotFollowed()
    {
        using var root = new TestTempDirectory();
        (string ann, _) = await FillAsync(root);
        string outside = root.GetPath("outside");
        _ = Directory.CreateDirectory(outside);
        await File.WriteAllTextAsync(Path.Combine(outside, "kept.txt"), "This is not hers.");
        string directory = root.GetPath("data/" + DirectoryOf(ann));
        _ = Directory.CreateSymbolicLink(Path.Combine(directory, "workspaces", "more"), outside);
        _ = File.CreateSymbolicLink(Path.Combine(directory, "one"), Path.Combine(outside, "kept.txt"));

        string output = Run(root, "--principal-data", ann).Output;
        Assert.Contains("link  " + DirectoryOf(ann) + "workspaces/more", output);
        Assert.Contains("link  " + DirectoryOf(ann) + "one", output);
        Assert.DoesNotContain("kept.txt", output);
        Assert.AreEqual(0, Run(root, "--principal-data", ann, "--delete-all-of-it").Code);
        Assert.IsFalse(Directory.Exists(directory));
        Assert.AreEqual("This is not hers.", await File.ReadAllTextAsync(Path.Combine(outside, "kept.txt")));
    }

    [TestMethod]
    [OSCondition(ConditionMode.Exclude, OperatingSystems.Windows)]
    public async Task Directory_ThatIsALink_IsRefused()
    {
        using var root = new TestTempDirectory();
        (string ann, string bob) = await FillAsync(root);
        string own = root.GetPath("data/" + DirectoryOf(ann)).TrimEnd('/');
        Directory.Delete(own, recursive: true);
        _ = Directory.CreateSymbolicLink(own, root.GetPath("data/" + DirectoryOf(bob)).TrimEnd('/'));
        string[] before = Files(root);
        Assert.AreEqual(2, Run(root, "--principal-data", ann, "--delete-all-of-it").Code);
        CollectionAssert.AreEqual(before, Files(root));
    }

    [TestMethod]
    public async Task Directory_ThatNamesSomebodyElse_IsRefused()
    {
        using var root = new TestTempDirectory();
        (string ann, string bob) = await FillAsync(root);
        string file = root.GetPath("data/" + DirectoryOf(ann) + "principal.json");
        await File.WriteAllTextAsync(file, (await File.ReadAllTextAsync(file)).Replace(JsonSerializer.Serialize(ann), JsonSerializer.Serialize(bob), StringComparison.Ordinal));
        string[] before = Files(root);
        (int code, _, string error) = Run(root, "--principal-data", ann, "--delete-all-of-it");
        Assert.AreEqual(2, code);
        Assert.Contains("names another one", error);
        CollectionAssert.AreEqual(before, Files(root));
    }

    [TestMethod]
    public void DataRoot_ThatIsNotThere_IsNotMade()
    {
        using var root = new TestTempDirectory();
        (int code, _, string error) = Run(root, "--principal-data", "ann");
        Assert.AreEqual(2, code);
        Assert.Contains("no data root", error);
        Assert.IsFalse(Directory.Exists(root.GetPath("data")));
    }

    [TestMethod]
    [DataRow("--delete-all-of-it")]
    [DataRow("--principal-data")]
    [DataRow("--principal-data", "--delete-all-of-it")]
    [DataRow("--principal-data", "ann", "--principal-data", "bob")]
    [DataRow("--principal-data", "ann", "--delete")]
    public async Task Command_ThatIsNotWhole_DoesNothing(params string[] args)
    {
        using var root = new TestTempDirectory();
        _ = await FillAsync(root);
        string[] before = Files(root);
        Assert.IsTrue(PrincipalDataCommand.IsAsked(args));
        (int code, string output, string error) = Run(root, args);
        Assert.AreEqual(2, code, output);
        Assert.AreNotEqual(string.Empty, error);
        CollectionAssert.AreEqual(before, Files(root));
    }

    // Two people with a deck each, and Ann with a thread as well. Gives their IDs.
    private static async Task<(string Ann, string Bob)> FillAsync(TestTempDirectory root)
    {
        await using (TestServer server = await TestServer.StartAsync(dataRoot: root.GetPath("data")))
        {
            string workspace = await server.CreateWorkspaceAsync();
            _ = await server.AddSlideAsync(workspace);
            _ = await server.CreateThreadAsync(workspace);
            _ = await server.CallAsync(HttpMethod.Post, $"/api/v1/workspaces/{workspace}/exports", """{"format":"markdown","output":{"target":"deck.md"}}""", System.Net.HttpStatusCode.Created);
            _ = await server.CreateWorkspaceAsync(token: TestServer.Bob);
        }

        string[] ids = [.. Directory.EnumerateFiles(root.GetPath("data/principals"), "principal.json", SearchOption.AllDirectories)
            .Select(static file => JsonElement.Parse(File.ReadAllText(file)).GetProperty("id").GetString()!)];
        return (ids.Single(static id => id.Contains("ann", StringComparison.Ordinal)), ids.Single(static id => id.Contains("bob", StringComparison.Ordinal)));
    }

    private static string DirectoryOf(string id)
    {
        return "principals/" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(id))) + "/";
    }

    private static string[] Files(TestTempDirectory root)
    {
        string data = root.GetPath("data");
        return [.. Directory.EnumerateFiles(data, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(data, file).Replace('\\', '/')).Order(StringComparer.Ordinal)];
    }

    private static (int Code, string Output, string Error) Run(TestTempDirectory root, params string[] args)
    {
        using var output = new StringWriter();
        using var error = new StringWriter();
        int code = PrincipalDataCommand.Run([.. args, "--data", root.GetPath("data")], output, error);
        return (code, output.ToString(), error.ToString());
    }
}
