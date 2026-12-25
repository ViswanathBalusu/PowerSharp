// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Formatting;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>The catalog of the formatting error codes (spec 10 section 12.5).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-410")]
public sealed class FormattingErrorCatalogTests
{
    [TestMethod]
    public void EveryCode_IsRegistered_AndDocumentedWithItsRemediation()
    {
        string page = File.ReadAllText(Path.Combine(Root(), "docs", "agents", "codes", "PSA10xx.md"));

        Assert.HasCount(15, FormattingOperationErrors.Codes);
        foreach (string code in FormattingOperationErrors.Codes)
        {
            Assert.IsTrue(PsaCodes.TryGet(code, out CodeInfo? entry), code);
            Assert.IsFalse(string.IsNullOrEmpty(entry!.Remediation), code);
            StringAssert.Contains(page, "## " + code, StringComparison.Ordinal);
            StringAssert.Contains(page, "Remediation: " + entry!.Remediation, StringComparison.Ordinal);
        }
    }

    private static string Root()
    {
        string? directory = AppContext.BaseDirectory;
        while (directory is not null && !File.Exists(Path.Combine(directory, "PowerSharp.slnx")))
        {
            directory = Path.GetDirectoryName(directory);
        }

        if (directory is null)
        {
            Assert.Inconclusive("The repository root is not above the test binaries.");
        }

        return directory;
    }
}
