// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Docs;

/// <summary>Every text and animation code of the registry has a catalogue entry with meaning, example and remediation (T11.27.03, T20.30.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TXT-440")]
[Requirement("FR-TXT-450")]
public sealed class TextCodeCatalogTests
{
    [TestMethod]
    [DataRow("PS11")]
    [DataRow("PSA11")]
    [DataRow("PSL11")]
    [DataRow("PS20")]
    [DataRow("PSA20")]
    [DataRow("PSL20")]
    [DataRow("PS23")]
    [DataRow("PSA23")]
    [DataRow("PSL23")]
    public void EveryCodeOfTheRange_HasAnEntry(string prefix)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
        {
            directory = directory.Parent;
        }

        Assert.IsNotNull(directory, "The repository root was not found.");
        using var registry = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "eng", "diagnostics", "registry.json")));
        string page = File.ReadAllText(Path.Combine(directory.FullName, "docs", "agents", "codes", prefix + "xx.md")).ReplaceLineEndings("\n");
        string[] codes = [.. registry.RootElement.GetProperty("codes").EnumerateArray().Select(static entry => entry.GetProperty("code").GetString()!)
            .Where(code => Regex.IsMatch(code, "^" + prefix + @"\d\d$"))];

        Assert.AreNotEqual(0, codes.Length);
        foreach (string code in codes)
        {
            Match entry = Regex.Match(page, "## " + code + "\n(.*?)(?=\n## |$)", RegexOptions.Singleline);
            Assert.IsTrue(entry.Success, code + " has no entry.");
            Assert.MatchesRegex(@"- Meaning: \S", entry.Value, code);
            Assert.MatchesRegex(@"- Example: \S", entry.Value, code);
            Assert.MatchesRegex(@"Remediation: \S", entry.Value, code);
        }
    }
}
