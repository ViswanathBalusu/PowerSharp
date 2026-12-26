// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Docs;

/// <summary>Every diagnostic code that a guide names exists in the code catalog, and the loss tables of the format guides have every code of their ranges (T22.29.01, T23.26.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-350")]
[Requirement("FR-ODP-505")]
public sealed partial class DocsCodeReferenceTests
{
    private static readonly string s_root = Testing.Corpus.Corpus.Default.RepositoryRoot;

    [TestMethod]
    [DataRow("ppt.md")]
    [DataRow("odp.md")]
    [DataRow("math.md")]
    [DataRow("pdf-export.md")]
    [DataRow("svg-emf-export.md")]
    [DataRow("html-export.md")]
    [DataRow("markdown-export.md")]
    [DataRow("../ai/formats-odf.md")]
    [DataRow("../ai/formats-ppt.md")]
    [DataRow("../guide/security.md")]
    [DataRow("import-pdf.md")]
    [DataRow("import-html.md")]
    [DataRow("import-excel.md")]
    public void Codes_OfTheGuide_AreInTheCatalog(string guide)
    {
        HashSet<string> catalog = Catalog();
        string[] named = [.. Code().Matches(Guide(guide)).Select(static match => match.Value).Distinct()];

        Assert.IsNotEmpty(named);
        Assert.IsEmpty(named.Where(code => !catalog.Contains(code)).ToArray(), guide);
    }

    [TestMethod]
    [DataRow("ppt.md", 2240, 2264)]
    [DataRow("odp.md", 2340, 2366)]
    [DataRow("../ai/formats-odf.md", 2340, 2366)]
    public void LossTable_HasEveryCodeOfItsRange(string guide, int first, int last)
    {
        string text = Guide(guide);
        string[] missing =
        [
            .. Catalog().Where(code => code.StartsWith("PS2", StringComparison.Ordinal) && int.Parse(code.AsSpan(2), CultureInfo.InvariantCulture) is var number && number >= first && number <= last)
                .Where(code => !text.Contains("| `" + code + "` |", StringComparison.Ordinal)).Order(StringComparer.Ordinal),
        ];

        Assert.IsEmpty(missing, string.Join(' ', missing));
    }

    private static string Guide(string name)
    {
        return File.ReadAllText(Path.Combine(s_root, "docs", "guides", name));
    }

    private static HashSet<string> Catalog()
    {
        using var registry = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(s_root, "eng", "diagnostics", "registry.json")));
        return [.. registry.RootElement.GetProperty("codes").EnumerateArray()
            .Where(static code => code.GetProperty("status").GetString() == "active")
            .Select(static code => code.GetProperty("code").GetString()!)];
    }

    [GeneratedRegex(@"\bPS[AL]?\d{4}\b", RegexOptions.CultureInvariant)]
    private static partial Regex Code();
}
