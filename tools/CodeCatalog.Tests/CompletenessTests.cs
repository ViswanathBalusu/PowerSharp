// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.CodeRegistry;

namespace PowerSharp.CodeCatalogTool.Tests;

/// <summary>Every registered code has an entry in the catalog page (T38.10.05, FR-AIX-091).</summary>
[TestClass]
public sealed class CompletenessTests
{
    [TestMethod]
    public void CommittedPage_HasAnEntryForEveryRegisteredCode()
    {
        // The codes are read from the JSON directly, not through the reader that the generator uses.
        using var registry = JsonDocument.Parse(Read(CatalogPage.RegistryPath));
        string[] codes = [.. registry.RootElement.GetProperty("codes").EnumerateArray().Select(static entry => entry.GetProperty("code").GetString()!)];
        string[] lines = Read(CatalogPage.PagePath).Split('\n');

        string[] missing = [.. codes.Where(code => !lines.Any(line => line.StartsWith("| [" + code + "](", StringComparison.Ordinal)))];

        Assert.IsTrue(codes.Length > 0);
        Assert.AreEqual(string.Empty, string.Join(", ", missing), "run dotnet run tools/CodeCatalog/CodeCatalog.cs");
    }

    [TestMethod]
    public void CommittedPage_IsWhatTheToolWrites()
    {
        Assert.AreEqual(CatalogPage.Render(RegistryFile.Parse(Read(CatalogPage.RegistryPath))), Read(CatalogPage.PagePath));
    }

    [TestMethod]
    public void Missing_NamesACodeWithoutAnEntry()
    {
        var registry = RegistryFile.Parse(Read(CatalogPage.RegistryPath));
        string page = CatalogPage.Render(registry);
        string removed = registry.Codes[5].Code;

        string shorter = string.Join('\n', page.Split('\n').Where(line => !line.StartsWith("| [" + removed + "]", StringComparison.Ordinal)));

        Assert.AreEqual(0, CatalogPage.Missing(registry, page).Count);
        CollectionAssert.AreEqual(new[] { removed }, CatalogPage.Missing(registry, shorter).ToArray());
    }

    private static string Read(string relativePath)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory.Parent is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        return File.ReadAllText(Path.Combine(directory.FullName, relativePath)).ReplaceLineEndings("\n");
    }
}
