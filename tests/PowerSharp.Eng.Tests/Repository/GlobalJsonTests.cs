// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>T02.01.01: global.json pins the SDK band of decision D-112, the test runner and MSTest.Sdk (FR-PLT-022).</summary>
[TestClass]
public sealed class GlobalJsonTests
{
    private static JsonElement ReadGlobalJson(out JsonDocument document)
    {
        document = JsonDocument.Parse(File.ReadAllText(RepoPaths.Combine("global.json")));
        return document.RootElement;
    }

    [TestMethod]
    public void Sdk_IsPinnedToAnExactSdk11Version()
    {
        JsonElement root = ReadGlobalJson(out JsonDocument document);
        using (document)
        {
            string version = root.GetProperty("sdk").GetProperty("version").GetString()!;
            Match match = Regex.Match(version, @"^(\d+)\.(\d+)\.(\d+)$");
            Assert.IsTrue(match.Success, $"sdk.version '{version}' must be an exact stable version without a prerelease suffix");
            Assert.AreEqual(11, int.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), "D-112: the SDK is a .NET 11 SDK; projects still target net10.0");
        }
    }

    [TestMethod]
    public void Sdk_RollsForwardToTheLatestFeatureBandWithoutPrereleases()
    {
        JsonElement root = ReadGlobalJson(out JsonDocument document);
        using (document)
        {
            JsonElement sdk = root.GetProperty("sdk");
            Assert.AreEqual("latestFeature", sdk.GetProperty("rollForward").GetString());
            Assert.IsFalse(sdk.GetProperty("allowPrerelease").GetBoolean());
        }
    }

    [TestMethod]
    public void TestRunner_IsMicrosoftTestingPlatform()
    {
        JsonElement root = ReadGlobalJson(out JsonDocument document);
        using (document)
        {
            Assert.AreEqual("Microsoft.Testing.Platform", root.GetProperty("test").GetProperty("runner").GetString());
        }
    }

    [TestMethod]
    public void MSBuildSdks_PinsExactlyOneMSTestSdkVersion()
    {
        JsonElement root = ReadGlobalJson(out JsonDocument document);
        using (document)
        {
            JsonElement sdks = root.GetProperty("msbuild-sdks");
            List<JsonProperty> entries = [.. sdks.EnumerateObject()];
            Assert.HasCount(1, entries, "msbuild-sdks pins MSTest.Sdk and nothing else");
            Assert.AreEqual("MSTest.Sdk", entries[0].Name);
            Assert.IsTrue(Regex.IsMatch(entries[0].Value.GetString()!, @"^\d+\.\d+\.\d+$"), "the MSTest.Sdk pin must be one exact stable version");
        }
    }

    [TestMethod]
    public void TestProjects_UseMSTestSdkWithoutAnInlineVersion()
    {
        foreach (string project in Directory.EnumerateFiles(RepoPaths.Combine("tests"), "*.csproj", SearchOption.AllDirectories))
        {
            if (project.Contains(Path.DirectorySeparatorChar + "Fixtures" + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                || project.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                continue;
            }

            string firstLine = File.ReadLines(project).First(static line => line.Contains("<Project", StringComparison.Ordinal));
            if (firstLine.Contains("MSTest.Sdk", StringComparison.Ordinal))
            {
                Assert.IsFalse(Regex.IsMatch(firstLine, @"MSTest\.Sdk/"), $"{project}: the MSTest.Sdk version is pinned in global.json, not inline");
            }
        }
    }

    [TestMethod]
    public void EngTestProject_IsAnMSTestSdkProject()
    {
        string project = File.ReadAllText(RepoPaths.Combine("tests", "PowerSharp.Eng.Tests", "PowerSharp.Eng.Tests.csproj"));
        StringAssert.Contains(project, "<Project Sdk=\"MSTest.Sdk\">", StringComparison.Ordinal);
    }

    [TestMethod]
    public void DotnetVersion_InTheRepositoryRootIsAnSdk11()
    {
        ProcessResult result = ProcessRunner.Dotnet(["--version"], RepoPaths.Root, new Dictionary<string, string?> { ["DOTNET_ROLL_FORWARD"] = null });
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        StringAssert.StartsWith(result.StandardOutput.Trim(), "11.", StringComparison.Ordinal, "global.json must select an 11.0 SDK (D-112)");
    }
}
