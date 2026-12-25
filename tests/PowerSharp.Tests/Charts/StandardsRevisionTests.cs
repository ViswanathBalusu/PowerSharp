// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;

namespace PowerSharp.Tests.Charts;

/// <summary>The standards index records the revision of the three documents that the chart tables were checked against (T16.30.04).</summary>
[TestClass]
[Requirement("TR-CHM-024")]
public sealed class StandardsRevisionTests
{
    [TestMethod]
    [DataRow("MS-ODRAWXML", "Revision 35.0")]
    [DataRow("MS-OI29500", "Revision 25.0")]
    [DataRow("MS-XLSX", "Revision 31.0")]
    public void TheIndex_RecordsTheRevision(string document, string revision)
    {
        string row = File.ReadLines(RepositoryFiles.Path("docs/standards/README.md")).Single(line => line.StartsWith("| `[" + document + "]`", StringComparison.Ordinal));
        StringAssert.Contains(row, revision, StringComparison.Ordinal);
        StringAssert.Contains(File.ReadAllText(RepositoryFiles.Path("docs/standards/recheck-charts.md")), "[" + document + "]", StringComparison.Ordinal);
    }
}
