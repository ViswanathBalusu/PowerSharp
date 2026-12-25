// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tool.Tests;

/// <summary>The lock files of the native binaries (eng/McpBinaries.targets): a binary has the packages that the .NET tool has and no others, except the compiler.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-141")]
public sealed class BinaryLockTests
{
    [TestMethod]
    public void LockFiles_HaveThePackagesOfTheTool()
    {
        string root = ClientDocumentationTests.RepositoryRoot();
        Dictionary<string, string> tool = Packages(Path.Combine(root, "src", "PowerSharp.Mcp.Tool", "packages.lock.json"));
        string[] files = Directory.GetFiles(Path.Combine(root, "eng", "mcp-binaries"), "*.lock.json");
        Assert.IsNotEmpty(files);
        foreach (string file in files)
        {
            Dictionary<string, string> binary = Packages(file);
            foreach ((string package, string locked) in binary)
            {
                if (!package.Contains("ILCompiler", StringComparison.Ordinal))
                {
                    Assert.AreEqual(tool.GetValueOrDefault(package), locked, Path.GetFileName(file) + ": " + package + ". See eng/McpBinaries.targets for how to write the file again.");
                }
            }

            Assert.IsEmpty(tool.Keys.Except(binary.Keys, StringComparer.Ordinal), Path.GetFileName(file));
        }
    }

    // The part of the runtime identifier repeats packages with what they resolve to there, so each package is taken once.
    private static Dictionary<string, string> Packages(string file)
    {
        var packages = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (JsonProperty target in JsonElement.Parse(File.ReadAllText(file)).GetProperty("dependencies").EnumerateObject())
        {
            foreach (JsonProperty package in target.Value.EnumerateObject())
            {
                if (package.Value.TryGetProperty("resolved", out JsonElement version))
                {
                    packages[package.Name] = version.GetString() + " " + package.Value.GetProperty("contentHash").GetString();
                }
            }
        }

        return packages;
    }
}
