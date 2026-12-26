// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Equations;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Errors;

/// <summary>The catalog of the math error codes (FR-MTH-406).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-MTH-406")]
public sealed class MathOperationErrorTests
{
    [TestMethod]
    public void EveryCode_IsRegistered_AndDocumentedWithItsRemediation()
    {
        string page = File.ReadAllText(Path.Combine(Root(), "docs", "agents", "codes", "PSA19xx.md"));

        Assert.HasCount(7, MathOperationErrors.Codes);
        foreach (string code in MathOperationErrors.Codes)
        {
            Assert.IsTrue(PsaCodes.TryGet(code, out CodeInfo? entry), code);
            StringAssert.Contains(page, "## " + code + "\n", StringComparison.Ordinal);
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
