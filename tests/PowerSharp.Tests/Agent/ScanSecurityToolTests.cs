// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface.Contracts;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Tools;
using PowerSharp.SecurityScanning;
using PowerSharp.Testing;
using PowerSharp.Tests.Sanitizing;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of the tool <c>scanSecurity</c> (T40.26.08).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-900")]
[Requirement("FR-ENH-906")]
public sealed class ScanSecurityToolTests
{
    [TestMethod]
    public void TheReport_IsCompactJsonOfThePublishedSchema()
    {
        using Presentation deck = SanitizeAssert.Seeded();
        long version = deck.Version;

        ScanSecurityResult result = ScanSecurityTool.Run(deck);

        Assert.IsNull(result.ErrorCode);
        Assert.AreEqual(version, deck.Version);
        Assert.DoesNotContain("\n", result.Report!);
        Assert.IsTrue(AgentSchemas.TryGetText(SecurityReportContract.SchemaName, out string? text));
        using var schema = JsonDocument.Parse(text);
        var report = JsonElement.Parse(result.Report!);
        JsonSchemaValidationResult valid = JsonSchemaValidator.Create(schema.RootElement).Validate(report);
        Assert.IsTrue(valid.IsValid, string.Join('\n', valid.Violations.Select(static violation => violation.InstancePointer + " " + violation.Message)));
        Assert.AreEqual(SecurityScanReport.StaticScanNotice, report.GetProperty("notice").GetString());
        Assert.AreNotEqual(0, report.GetProperty("findings").GetArrayLength());
        Assert.AreEqual(result.Report, ScanSecurityTool.Run(deck).Report);
    }

    [TestMethod]
    public void Categories_SelectTheChecks_AndSarifIsALog()
    {
        using Presentation deck = ScanDecks.WithLink("Click", "javascript:alert(1)");

        var report = JsonElement.Parse(ScanSecurityTool.Run(deck, ["hyperlinks", "hyperlinks"]).Report!);
        var none = JsonElement.Parse(ScanSecurityTool.Run(deck, ["macros"], "json").Report!);
        var sarif = JsonElement.Parse(ScanSecurityTool.Run(deck, null, "sarif").Report!);

        Assert.AreEqual("hyperlinks", report.GetProperty("checked").EnumerateArray().Single().GetString());
        JsonElement finding = report.GetProperty("findings").EnumerateArray().Single();
        Assert.AreEqual("PSL4033", finding.GetProperty("rule").GetString());
        Assert.AreEqual("error", finding.GetProperty("severity").GetString());
        Assert.AreEqual("unsafeLinks", finding.GetProperty("sanitize").GetString());
        Assert.AreEqual(0, none.GetProperty("findings").GetArrayLength());
        Assert.AreEqual("2.1.0", sarif.GetProperty("version").GetString());
        Assert.AreEqual("PSL4033", sarif.GetProperty("runs")[0].GetProperty("results")[0].GetProperty("ruleId").GetString());
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public void AWrongRequest_IsAnErrorWithItsPlaceAndEscapedText()
    {
        using var deck = Presentation.Create();
        string reversed = "x" + (char)0x202E + "y\n";

        ScanSecurityResult result = ScanSecurityTool.Run(deck, ["macros", reversed]);

        Assert.IsNull(result.Report);
        Assert.AreEqual("PSA3805", result.ErrorCode);
        Assert.AreEqual("/categories/1", result.JsonPointer);
        Assert.Contains(@"'x\u202Ey\u000A'", result.ErrorMessage!);
        Assert.AreEqual("/categories", ScanSecurityTool.Run(deck, []).JsonPointer);
        Assert.AreEqual("/format", ScanSecurityTool.Run(deck, null, "xml").JsonPointer);
    }
}
