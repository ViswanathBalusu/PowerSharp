// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Diagnostics;

/// <summary>
/// Tests of <see cref="CodeCatalog"/> over the embedded agent catalog <c>codes.json</c> (T05.09.02, FR-DIA-085, FR-DIA-089,
/// SR-DIA-004): look-up of a diagnostic, an operation error and a lint rule, an unknown code, and that the embedded resource is the
/// generated file and agrees with the registry.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class CodeCatalogTests
{
    private const string ResourceName = "PowerSharp.Agent.Schemas.codes.json";

    [TestMethod]
    [Requirement("FR-DIA-089")]
    public void TryGet_Diagnostic_ReturnsTheEntryWithSeverityAndCategory()
    {
        bool found = CodeCatalog.TryGet(DiagnosticCode.Parse("PS0411"), out CodeInfo? info);

        Assert.IsTrue(found);
        Assert.IsNotNull(info);
        Assert.AreEqual(DiagnosticCode.Parse("PS0411"), info.Code);
        Assert.AreEqual("ValueClamped", info.Name);
        Assert.AreEqual(DiagnosticCodeKind.Diagnostic, info.Kind);
        Assert.AreEqual(4, info.Chapter);
        Assert.AreEqual(DiagnosticSeverity.Info, info.Severity);
        Assert.AreEqual(DiagnosticCategory.MinorFormattingLoss, info.Category);
        StringAssert.Contains(info.MessageTemplate, "{value}");
        Assert.IsFalse(string.IsNullOrWhiteSpace(info.Remediation));
        Assert.IsFalse(info.IsRetired);
        StringAssert.EndsWith(info.HelpUrl, "/docs/reference/codes.md#ps0411");
    }

    [TestMethod]
    [Requirement("FR-DIA-089")]
    public void TryGet_OperationError_HasNoSeverityAndNoCategory()
    {
        bool found = CodeCatalog.TryGet(DiagnosticCode.Parse("PSA3801"), out CodeInfo? info);

        Assert.IsTrue(found);
        Assert.IsNotNull(info);
        Assert.AreEqual("StaleVersion", info.Name);
        Assert.AreEqual(DiagnosticCodeKind.OperationError, info.Kind);
        Assert.AreEqual(38, info.Chapter);
        Assert.IsNull(info.Severity);
        Assert.IsNull(info.Category);
        Assert.IsFalse(string.IsNullOrWhiteSpace(info.Remediation));
        StringAssert.EndsWith(info.HelpUrl, "#psa3801");
    }

    [TestMethod]
    [Requirement("FR-DIA-089")]
    public void TryGet_LintRule_HasASeverityAndNoCategory()
    {
        bool found = CodeCatalog.TryGet(DiagnosticCode.Parse("PSL3801"), out CodeInfo? info);

        Assert.IsTrue(found);
        Assert.IsNotNull(info);
        Assert.AreEqual("SlideHasNoTitle", info.Name);
        Assert.AreEqual(DiagnosticCodeKind.LintRule, info.Kind);
        Assert.AreEqual(DiagnosticSeverity.Warning, info.Severity);
        Assert.IsNull(info.Category);
    }

    [TestMethod]
    [Requirement("FR-DIA-089")]
    public void TryGet_UnregisteredAndEmptyCodes_ReturnFalse()
    {
        Assert.IsFalse(CodeCatalog.TryGet(DiagnosticCode.Parse("PS9999"), out CodeInfo? unknown));
        Assert.IsNull(unknown);
        Assert.IsFalse(CodeCatalog.TryGet(DiagnosticCode.Parse("PSA9901"), out CodeInfo? unknownOperation));
        Assert.IsNull(unknownOperation);
        Assert.IsFalse(CodeCatalog.TryGet(default, out CodeInfo? empty));
        Assert.IsNull(empty);
    }

    [TestMethod]
    [Requirement("FR-DIA-085")]
    [Requirement("SR-DIA-004")]
    public void Catalog_IsEmbeddedAndIsTheGeneratedFile()
    {
        using Stream? stream = typeof(CodeCatalog).Assembly.GetManifestResourceStream(ResourceName);

        Assert.IsNotNull(stream, "codes.json is not embedded as " + ResourceName);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        byte[] committed = File.ReadAllBytes(RepositoryFiles.Path("src/PowerSharp/Agent/Catalog/codes.json"));
        CollectionAssert.AreEqual(committed, copy.ToArray(), "The embedded resource differs from src/PowerSharp/Agent/Catalog/codes.json.");
    }

    [TestMethod]
    [Requirement("FR-DIA-085")]
    [Requirement("SR-DIA-004")]
    public void All_HoldsEveryRegistryEntryInCodeOrder()
    {
        using var registry = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path("eng/diagnostics/registry.json")));
        JsonElement[] expected = [.. registry.RootElement.GetProperty("codes").EnumerateArray()];

        IReadOnlyList<CodeInfo> all = CodeCatalog.All;

        Assert.HasCount(expected.Length, all);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i].GetProperty("code").GetString(), all[i].Code.Value);
            Assert.AreEqual(expected[i].GetProperty("name").GetString(), all[i].Name);
            Assert.AreEqual(expected[i].GetProperty("message").GetString(), all[i].MessageTemplate);
            Assert.AreEqual(expected[i].GetProperty("remediation").GetString(), all[i].Remediation);
            Assert.AreEqual(expected[i].GetProperty("chapter").GetInt32(), all[i].Chapter);
            Assert.AreEqual(expected[i].GetProperty("status").GetString() == "retired", all[i].IsRetired);
            Assert.IsTrue(CodeCatalog.TryGet(all[i].Code, out CodeInfo? looked));
            Assert.AreSame(all[i], looked);
        }

        for (int i = 1; i < all.Count; i++)
        {
            Assert.IsLessThan(0, all[i - 1].Code.CompareTo(all[i].Code), all[i].Code.Value + " is out of order.");
        }
    }

    [TestMethod]
    [Requirement("SR-DIA-004")]
    public void PowerSharpVersion_IsTheVersionOfTheGeneratedCatalog()
    {
        using var catalog = JsonDocument.Parse(File.ReadAllText(RepositoryFiles.Path("src/PowerSharp/Agent/Catalog/codes.json")));

        Assert.AreEqual(catalog.RootElement.GetProperty("powerSharpVersion").GetString(), CodeCatalog.PowerSharpVersion);
    }

    [TestMethod]
    [Requirement("FR-DIA-089")]
    public void TryGet_FromManyThreads_FindsTheSameEntry()
    {
        var code = DiagnosticCode.Parse("PS0411");
        var found = new CodeInfo?[16];

        Parallel.For(0, found.Length, i => found[i] = CodeCatalog.TryGet(code, out CodeInfo? info) ? info : null);

        Assert.IsNotNull(found[0]);
        foreach (CodeInfo? item in found)
        {
            Assert.AreSame(found[0], item);
        }
    }

    [TestMethod]
    [Requirement("FR-DIA-085")]
    public void CatalogContract_IsSourceGenerated()
    {
        Assert.IsNotNull(CodeCatalogJsonContext.Default.CatalogFile, "The JSON contract of codes.json must be source-generated.");
    }
}
