// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.DocChecks.Tests;

/// <summary>T35.16.01: the documentation gate stays closed and every feature area is listed with its guides.</summary>
[TestClass]
public sealed class XmlDocCoverageTests
{
    private static TempRepository GoodRepository()
    {
        return new TempRepository()
            .Write("src/.editorconfig", "[*.cs]\ndotnet_diagnostic.CS1591.severity = warning\n")
            .Write("src/Lib/Lib.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />")
            .Write("src/Lib/PublicAPI.Unshipped.txt", "#nullable enable\nLib.Tables.Table\nstatic Lib.Tables.Table.Create(int rows) -> Lib.Tables.Table!\nLib.Deck\n")
            .Write("src/Lib/Code.cs", "#pragma warning disable CA1822\n")
            .Write("docs/guides/tables.md", "# Tables\n\n```csharp\n```\n")
            .Write("eng/feature-areas.json", """
                { "areas": [
                  { "name": "Deck", "projects": [ "Lib" ] },
                  { "name": "Tables", "namespaces": [ "Lib.Tables" ], "guides": [ "tables.md" ] }
                ] }
                """);
    }

    [TestMethod]
    public void Check_DocumentedRepository_HasNoFindingsAndListsGuidesPerArea()
    {
        using TempRepository repository = GoodRepository();

        XmlDocResult result = XmlDocCoverage.Check(repository.Root);

        Assert.AreEqual(string.Empty, string.Join('\n', result.Findings));
        StringAssert.Contains(result.Report, "| Deck | 1 | none yet |", StringComparison.Ordinal);
        StringAssert.Contains(result.Report, "| Tables | 2 | tables.md |", StringComparison.Ordinal);
        StringAssert.Contains(result.Report, "2 feature areas, 1 without a guide.", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("src/Lib/Lib.csproj", "<Project><PropertyGroup><NoWarn>$(NoWarn);CS1591</NoWarn></PropertyGroup></Project>", "NoWarn")]
    [DataRow("src/Lib/Lib.csproj", "<Project><PropertyGroup><GenerateDocumentationFile>false</GenerateDocumentationFile></PropertyGroup></Project>", "GenerateDocumentationFile")]
    [DataRow("src/Directory.Build.props", "<Project><PropertyGroup><WarningsNotAsErrors>1591</WarningsNotAsErrors></PropertyGroup></Project>", "WarningsNotAsErrors")]
    [DataRow("src/Lib/Code.cs", "#pragma warning disable CS1591\n", "pragma")]
    [DataRow("src/Lib/Code.cs", "    #pragma warning disable // all of them\n", "pragma")]
    [DataRow("src/Lib/.editorconfig", "[*.cs]\ndotnet_diagnostic.CS1591.severity = none\n", "lowered to none")]
    [DataRow("src/.editorconfig", "[*.cs]\ndotnet_diagnostic.CS1591.severity = suggestion\n", "has to be a warning")]
    [DataRow("docs/guides/other.md", "# Other\n", "no feature area lists the guide other.md")]
    [DataRow("docs/guides/tables.md", "# Tables without a snippet\n", "no snippet")]
    [DataRow("src/New/New.csproj", "<Project />", "no feature area names the library New")]
    public void Check_PlantedBadSample_IsReported(string file, string text, string expected)
    {
        using TempRepository repository = GoodRepository();
        repository.Write(file, text);

        XmlDocResult result = XmlDocCoverage.Check(repository.Root);

        StringAssert.Contains(string.Join('\n', result.Findings), expected, StringComparison.Ordinal);
        Assert.AreEqual(1, DocChecksTool.Run(["xml-docs", "--root", repository.Root], TextWriter.Null, TextWriter.Null));
    }

    [TestMethod]
    [DataRow("Lib.Tables.Table.Rows.get -> int", "Lib.Tables.Table.Rows.get")]
    [DataRow("static Lib.Tables.Table.Create(int rows) -> Lib.Tables.Table!", "Lib.Tables.Table.Create")]
    [DataRow("const Lib.Limits.Max = 3 -> int", "Lib.Limits.Max")]
    [DataRow("~override sealed Lib.Deck.ToString() -> string", "Lib.Deck.ToString")]
    [DataRow("virtual Lib.Deck.Find<T>(T value) -> void", "Lib.Deck.Find")]
    public void MemberName_LineOfAPublicApiFile_IsTheQualifiedName(string line, string expected)
    {
        Assert.AreEqual(expected, XmlDocCoverage.MemberName(line));
    }

    [TestMethod]
    public void Check_Repository_HasNoFindings()
    {
        XmlDocResult result = XmlDocCoverage.Check(Repository.Root);

        Assert.AreEqual(string.Empty, string.Join('\n', result.Findings));
    }
}
