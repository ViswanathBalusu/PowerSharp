// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.CodeRegistry;

namespace PowerSharp.DocChecks.Tests;

/// <summary>T35.16.05: every diagnostic, operation error and lint code has a page, and the check fails when one has not.</summary>
[TestClass]
public sealed class CodeCatalogPagesTests
{
    private static RegistryFile Planted(string remediation = "Use a smaller {name}.", string message = "{name} is too large.")
    {
        return RegistryFile.Parse($$"""
            { "schemaVersion": 1, "blocks": {}, "codes": [
              { "code": "PS0401", "name": "TooLarge", "kind": "diagnostic", "chapter": 4, "severity": "warning", "category": "Limits",
                "message": "{{message}}", "remediation": "{{remediation}}", "status": "active", "since": "1.0.0", "requirements": [ "FR-COR-001" ] } ] }
            """);
    }

    [TestMethod]
    public void Render_Code_HasAPageWithMeaningAndRemediationAndARowInTheIndex()
    {
        IReadOnlyDictionary<string, string> pages = CodeCatalogPages.Render(Planted());

        StringAssert.Contains(pages["PS0401.md"], "# PS0401 TooLarge", StringComparison.Ordinal);
        StringAssert.Contains(pages["PS0401.md"], "Diagnostic, severity warning, category Limits, since 1.0.0", StringComparison.Ordinal);
        StringAssert.Contains(pages["PS0401.md"], "## What to do\n\nUse a smaller {name}.", StringComparison.Ordinal);
        StringAssert.Contains(pages["README.md"], "[PS0401](PS0401.md)", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Render_CodeWithoutRemediation_SaysSo()
    {
        StringAssert.Contains(CodeCatalogPages.Render(Planted(remediation: " "))["PS0401.md"], CodeCatalogPages.NoRemediation, StringComparison.Ordinal);
    }

    [TestMethod]
    public void Check_PlantedGaps_AreReported()
    {
        RegistryFile registry = Planted(message: " ");
        Dictionary<string, string> pages = new(CodeCatalogPages.Render(registry), StringComparer.Ordinal);
        _ = pages.Remove("PS0401.md");

        IReadOnlyList<string> findings = CodeCatalogPages.Check(registry, pages, ["PSA0999"]);

        CollectionAssert.AreEqual(
            (string[])["PS0401: no page", "PS0401: no meaning (message) in the registry", "PSA0999: in src/PowerSharp/Agent/Catalog/codes.json but has no page"],
            findings.ToArray());
    }

    [TestMethod]
    public void Check_Repository_EveryCodeHasAPage()
    {
        var registry = RegistryFile.Parse(Repository.Read(CodeCatalogPages.RegistryPath));
        IReadOnlyList<string> shipped = CodeCatalogPages.ShippedCodes(Repository.Read(CodeCatalogPages.AgentCatalogPath));

        IReadOnlyList<string> findings = CodeCatalogPages.Check(registry, CodeCatalogPages.Render(registry), shipped);

        Assert.IsNotEmpty(shipped);
        Assert.AreEqual(string.Empty, string.Join('\n', findings.Take(20)));
    }
}
