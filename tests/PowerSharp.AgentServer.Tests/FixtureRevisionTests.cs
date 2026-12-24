// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Testing;

namespace PowerSharp.AgentServer.Tests;

/// <summary>The files that were taken from the specification of a protocol are those that the record next to them names (TR-AGT-015).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-AGT-015")]
public sealed class FixtureRevisionTests
{
    private const string Record = "REVISION.md";

    [TestMethod]
    public void ProtocolFixtures_MatchTheirRecordedRevision()
    {
        // One directory for each revision of a protocol, in the test project of its door. A2UI goes through two doors, so its files are with the surfaces of the host.
        string tests = Path.Combine(TestRepository.Root, "tests");
        string[] revisions =
        [
            .. Directory.EnumerateDirectories(tests, "PowerSharp.Agents.*.Tests")
                .Select(project => Path.Combine(project, "Fixtures")).Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories),
            .. Directory.EnumerateDirectories(Path.Combine(tests, "PowerSharp.Agents.Tests", "Surfaces", "Fixtures")),
        ];

        // The requests that the AG-UI door must refuse are our own and come from no specification. Every other directory is one of a protocol.
        revisions = [.. revisions.Where(directory => Path.GetFileName(directory) != "rejected")];
        Assert.IsNotEmpty(revisions);
        foreach (string directory in revisions)
        {
            Assert.IsEmpty(FindProblems(directory), Path.GetFileName(directory));
        }
    }

    [TestMethod]
    public void ChangedNewOrUnrecordedFile_IsFound()
    {
        using var root = new TestTempDirectory();
        string file = root.WriteAllText("p-1/schema.json", "{}");
        CollectionAssert.AreEqual((string[])["There is no " + Record + "."], FindProblems(root.GetPath("p-1")));
        string digest = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
        _ = root.WriteAllText("p-1/" + Record, "| File | `schema.json` |\n| SHA-256 | `" + digest + "` |\n");
        Assert.IsEmpty(FindProblems(root.GetPath("p-1")));
        _ = root.WriteAllText("p-1/more/new.json", "{}");
        Assert.HasCount(1, FindProblems(root.GetPath("p-1")));
        _ = root.WriteAllText("p-1/schema.json", "[]");
        Assert.HasCount(2, FindProblems(root.GetPath("p-1")));
    }

    private static string[] FindProblems(string directory)
    {
        string path = Path.Combine(directory, Record);
        if (!File.Exists(path))
        {
            return ["There is no " + Record + "."];
        }

        string record = File.ReadAllText(path);
        var problems = new List<string>();
        foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal))
        {
            string name = Path.GetRelativePath(directory, file).Replace('\\', '/');
            if (name != Record && (!record.Contains('`' + name + '`', StringComparison.Ordinal)
                || !record.Contains('`' + Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file))) + '`', StringComparison.Ordinal)))
            {
                problems.Add("'" + name + "' is not recorded, or it has changed.");
            }
        }

        return [.. problems];
    }
}
