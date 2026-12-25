// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Charts;

/// <summary>
/// Every code of spec 16 section 8.1 is registered and has a test that asks for it, and chart and spreadsheet code emits no other PS16 code
/// (FR-CHM-907). The fixtures that raise them are those of the mapping, workbook and refresh tests.
/// </summary>
[TestClass]
public sealed partial class ChartDiagnosticsCoverageTests
{
    [GeneratedRegex(@"^\| (PS16\d\d) ", RegexOptions.Multiline)]
    private static partial Regex Row();

    [GeneratedRegex("PS16[0-9]{2}")]
    private static partial Regex Code();

    private static IEnumerable<string> Specified()
    {
        return Row().Matches(File.ReadAllText(RepositoryFiles.Path("docs/spec/16-charts-model-data.md"))).Select(static match => match.Groups[1].Value).Distinct();
    }

    private static HashSet<string> CodesUnder(string folder)
    {
        return
        [
            .. Directory.EnumerateFiles(RepositoryFiles.Path(folder), "*.cs", SearchOption.AllDirectories)
                .Where(static path => !path.EndsWith(nameof(ChartDiagnosticsCoverageTests) + ".cs", StringComparison.Ordinal))
                .SelectMany(static path => Code().Matches(string.Join('\n', File.ReadLines(path).Where(static line => !line.TrimStart().StartsWith("//", StringComparison.Ordinal)))).Select(static match => match.Value)),
        ];
    }

    [TestMethod]
    public void EverySpecifiedCodeIsRegisteredAndTested()
    {
        string registry = File.ReadAllText(RepositoryFiles.Path("eng/diagnostics/registry.json"));
        HashSet<string> tested = CodesUnder("tests");
        string[] codes = [.. Specified()];

        Assert.IsGreaterThan(20, codes.Length);
        Assert.AreEqual(string.Empty, string.Join(' ', codes.Where(code => !registry.Contains('"' + code + '"', StringComparison.Ordinal))), "not registered");
        Assert.AreEqual(string.Empty, string.Join(' ', codes.Where(code => !tested.Contains(code))), "not tested");
    }

    [TestMethod]
    [DataRow("src/PowerSharp/Charts")]
    [DataRow("src/PowerSharp/Spreadsheet")]
    [DataRow("src/PowerSharp/Formats/Pptx/Charts")]
    public void NoOtherChartCodeIsUsed(string folder)
    {
        Assert.AreEqual(string.Empty, string.Join(' ', CodesUnder(folder).Except(Specified())));
    }
}
