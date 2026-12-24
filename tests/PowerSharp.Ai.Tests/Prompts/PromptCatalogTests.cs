// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Ai.Tests.Prompts;

/// <summary>Compares <c>docs/ai/prompts.md</c> with the templates that are embedded in the library (T39.06.07, FR-AIS-150).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-150")]
public sealed partial class PromptCatalogTests
{
    [TestMethod]
    public void TheCatalog_ListsEveryEmbeddedTemplate_WithItsVersion_AndNoOther()
    {
        string[] embedded = [.. typeof(PromptTemplate).Assembly.GetManifestResourceNames()
            .Select(static name => Resource().Match(name))
            .Where(static match => match.Success)
            .Select(static match => match.Groups[1].Value + " " + match.Groups[2].Value)
            .Order(StringComparer.Ordinal)];
        string[] rows = [.. Row().Matches(File.ReadAllText(RepositoryFiles.Path("docs/ai/prompts.md")))
            .Select(static match =>
            {
                Assert.AreEqual(match.Groups[1].Value + ".v" + match.Groups[3].Value + ".md", Path.GetFileName(match.Groups[2].Value));
                Assert.IsTrue(File.Exists(Path.Combine(RepositoryFiles.Path("docs/ai"), match.Groups[2].Value)), match.Value);
                return match.Groups[1].Value + " " + match.Groups[3].Value;
            })
            .Order(StringComparer.Ordinal)];

        Assert.IsNotEmpty(embedded);
        CollectionAssert.AreEqual(embedded, rows);
        foreach (PromptTemplate template in PromptTemplate.All)
        {
            Assert.Contains(template.Name + " " + template.Version, rows);
        }
    }

    [GeneratedRegex(@"^PowerSharp\.Ai\.Prompts\.(\w+)\.v(\d+)\.md$")]
    private static partial Regex Resource();

    [GeneratedRegex(@"^\| \[(\w+)\]\(([^)]+)\) \| (\d+) \| \S.* \|\r?$", RegexOptions.Multiline)]
    private static partial Regex Row();
}
