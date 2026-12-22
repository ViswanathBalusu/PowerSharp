// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Tables;

/// <summary>The table diagnostics (FR-TBL-301): registered with the severities of spec 13 section 8 and with remediation text.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-TBL-301")]
public sealed class TableDiagnosticsTests
{
    [TestMethod]
    [DataRow(1301, DiagnosticSeverity.Warning)]
    [DataRow(1302, DiagnosticSeverity.Warning)]
    [DataRow(1303, DiagnosticSeverity.Warning)]
    [DataRow(1304, DiagnosticSeverity.Warning)]
    [DataRow(1305, DiagnosticSeverity.Info)]
    [DataRow(1306, DiagnosticSeverity.Info)]
    [DataRow(1307, DiagnosticSeverity.Warning)]
    public void Code_IsRegistered(int number, DiagnosticSeverity severity)
    {
        string code = "PS" + number.ToString(CultureInfo.InvariantCulture);

        Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(code), out CodeInfo? info), code);
        Assert.AreEqual(severity, info!.Severity, code);
        Assert.IsFalse(string.IsNullOrEmpty(info!.Remediation), code);
    }
}
