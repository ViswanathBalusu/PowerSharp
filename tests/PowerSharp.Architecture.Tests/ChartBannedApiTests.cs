// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using PowerSharp.Architecture.Tests.Layering;
using PowerSharp.Testing;

namespace PowerSharp.Architecture.Tests;

/// <summary>
/// Chart and spreadsheet code reaches no file, network or process and loads no code (FR-CHM-902, FR-CHM-903): they are in the assembly of the
/// whole library, so the scan is of their source files.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-CHM-903")]
public sealed partial class ChartBannedApiTests
{
    private static readonly string[] s_folders = ["src/PowerSharp/Charts", "src/PowerSharp/Spreadsheet", "src/PowerSharp/Formats/Pptx/Charts"];

    // System.Net.WebUtility only decodes text.
    [GeneratedRegex(@"\bSystem\.Net\.(?!WebUtility\b)|\b(HttpClient|WebRequest|Socket|ProcessStartInfo|FileStream|FileInfo|Directory|XmlDocument)\b|\bXmlResolver\b(?!\s*=\s*null)|\bProcess\.Start\b|\bFile\.|\bAssembly\.Load|\[(DllImport|LibraryImport)\b")]
    private static partial Regex Banned();

    [TestMethod]
    public void NoBannedApiIsUsed()
    {
        List<string> found = [];
        foreach (string folder in s_folders)
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(RepositoryReader.Root, folder), "*.cs", SearchOption.AllDirectories))
            {
                found.AddRange(File.ReadLines(path)
                    .Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal) && Banned().IsMatch(line))
                    .Select(line => Path.GetFileName(path) + ": " + line.Trim()));
            }
        }

        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }
}
