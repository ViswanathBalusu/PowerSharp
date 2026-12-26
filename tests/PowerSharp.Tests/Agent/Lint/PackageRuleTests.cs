// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Formats.Pptx.Repairs;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL0601 to PSL0603 about the package of a deck (T06.11.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-502")]
public sealed class PackageRuleTests
{
    private static Presentation Ordinary()
    {
        using Presentation deck = ScanDecks.Create();
        return ViewJson.Reload(deck, DocumentFormat.Pptx);
    }

    private static Presentation WithoutDirectory()
    {
        using Presentation deck = ScanDecks.Create();
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        byte[] bytes = file.ToArray();
        int directory = bytes.AsSpan().IndexOf("PK\x01\x02"u8);
        return ObjectDecks.Load(bytes[..directory]);
    }

    private static Presentation Signed(bool isChanged)
    {
        using Presentation deck = ScanDecks.Create();
        deck.Security.Signatures.Add(new SignatureRequest(TestSignatureBuilder.RsaCertificate));
        Presentation signed = ViewJson.Reload(deck, DocumentFormat.Pptx);
        if (isChanged)
        {
            signed.Slides[0].Name = "Changed";
        }

        return signed;
    }

    internal static LintFinding[] Run(Presentation deck, string rule, LintOptions? options = null)
    {
        return [.. new DeckLinter().Lint(deck, options ?? new LintOptions()).Findings.Where(finding => finding.RuleId == rule)];
    }

    [TestMethod]
    public void Psl0601_AnUnreachablePart_IsNamed()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL0601", Positive = static () => ObjectDecks.Load(RepairFixturePackages.Build("ps2113-unreachable-part")), Negative = Ordinary });

        using Presentation deck = ObjectDecks.Load(RepairFixturePackages.Build("ps2113-unreachable-part"));
        Assert.Contains("1 parts", Run(deck, "PSL0601").Single().Message);
    }

    [TestMethod]
    public void Psl0602_APackageWithoutItsDirectory_IsReportedWithTheCode()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL0602", Positive = WithoutDirectory, Negative = Ordinary });

        using Presentation deck = WithoutDirectory();
        Assert.IsTrue(Run(deck, "PSL0602").Any(static finding => finding.Message.Contains("PS0615", StringComparison.Ordinal)));
        Assert.IsTrue(ViewJson.Member(deck, DetailLevel.Full, "package")!.Value.GetProperty("recovered").GetBoolean());
    }

    [TestMethod]
    public void Psl0603_AChangedDeckWithASignature_IsReported()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL0603", Positive = static () => Signed(isChanged: true), Negative = static () => Signed(isChanged: false) });

        using Presentation deck = Signed(isChanged: true);
        deck.Security.Signatures.Clear();
        Assert.IsEmpty(Run(deck, "PSL0603"));
    }
}
