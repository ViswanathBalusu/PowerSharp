// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.Formats;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Lint;

/// <summary>The rules PSL3201 to PSL3206 about protection, signatures, labels and objects (T32.14.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-305")]
public sealed class SecurityLintRulesTests
{
    private static readonly Guid s_label = new("2c6f3a10-1111-4222-8333-444455556666");
    private static readonly Guid s_site = new("7d1e2b20-aaaa-4bbb-8ccc-ddddeeeeffff");

    private static Presentation Encrypted(EncryptionSettings settings)
    {
        Presentation deck = ScanDecks.Create();
        using var password = SecretValue.FromChars("Canary-Phrase-41");
        deck.Security.SetPassword(password, settings);
        return deck;
    }

    private static Presentation Labeled()
    {
        using Presentation deck = ScanDecks.Create();
        _ = deck.Security.SensitivityLabels.Set(s_label, s_site, LabelAssignmentMethod.Standard);
        return ViewJson.Reload(deck, DocumentFormat.Pptx);
    }

    // A save writes the current form, so the file is made by hand.
    private static Presentation LabeledInTheOldForm()
    {
        string prefix = "MSIP_Label_" + s_label.ToString("D") + "_";
        string Property(int id, string name, string value)
        {
            return "<property fmtid=\"{D5CDD505-2E9C-101B-9397-08002B2CF9AE}\" pid=\"" + id + "\" name=\"" + prefix + name + "\"><vt:lpwstr>" + value + "</vt:lpwstr></property>";
        }

        OpcBuilder builder = MinimalPptx.CreateBuilder();
        _ = builder.AddPart(
            "/docProps/custom.xml",
            "application/vnd.openxmlformats-officedocument.custom-properties+xml",
            Encoding.UTF8.GetBytes(
                "<Properties xmlns=\"http://schemas.openxmlformats.org/officeDocument/2006/custom-properties\" xmlns:vt=\"http://schemas.openxmlformats.org/officeDocument/2006/docPropsVTypes\">"
                    + Property(2, "Enabled", "true") + Property(3, "Method", "Standard") + Property(4, "SiteId", s_site.ToString("D")) + "</Properties>"));
        _ = builder.AddPackageRelationship("http://schemas.openxmlformats.org/officeDocument/2006/relationships/custom-properties", "docProps/custom.xml", id: "rId91");
        return ObjectDecks.Load(builder.Build());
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

    private static Presentation WriteProtected(HashAlgorithmNameChoice hash)
    {
        Presentation deck = ScanDecks.Create();
        using var password = SecretValue.FromChars("Canary-Phrase-41");
        deck.Security.SetWriteProtection(
            password, new WriteProtectionSettings { Hash = hash == HashAlgorithmNameChoice.Sha1 ? System.Security.Cryptography.HashAlgorithmName.SHA1 : System.Security.Cryptography.HashAlgorithmName.SHA512, SpinCount = 1_000 });
        return deck;
    }

    [TestMethod]
    public void Psl3201_WeakEncryption()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3201",
            Positive = static () => Encrypted(new EncryptionSettings { Kind = EncryptionKind.Standard }),
            Negative = static () => Encrypted(new EncryptionSettings()),
        });
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3201",
            Positive = static () => Encrypted(new EncryptionSettings { SpinCount = 199_999 }),
            Negative = static () => Encrypted(new EncryptionSettings { SpinCount = 200_000 }),
            Options = new LintOptions { Security = new SecurityLintOptions { MinSpinCount = 200_000 } },
        });
    }

    [TestMethod]
    public void Psl3202_ASignatureThatEditsInvalidate_SuggestsToRemoveIt()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3202", Positive = static () => Signed(true), Negative = static () => Signed(false), SuggestsFix = true });
    }

    [TestMethod]
    public void Psl3203_AMissingLabel_SuggestsTheDefaultOne()
    {
        var options = new LintOptions { Security = new SecurityLintOptions { RequiredLabelSiteId = s_site } };
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3203", Positive = ScanDecks.Create, Negative = static () => Labeled(), Options = options });
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3203",
            Positive = ScanDecks.Create,
            Negative = static () => Labeled(),
            Options = options with { Security = options.Security with { DefaultLabelId = s_label } },
            SuggestsFix = true,
        });

        using Presentation deck = ScanDecks.Create();
        Assert.HasCount(0, PackageRuleTests.Run(deck, "PSL3203"));
    }

    [TestMethod]
    public void Psl3204_LabelsOfTheOldForm()
    {
        LintTestKit.For().Verify(new LintFixture { RuleId = "PSL3204", Positive = static () => LabeledInTheOldForm(), Negative = static () => Labeled() });
    }

    [TestMethod]
    public void Psl3205_AnObjectWithAProgram_SuggestsToDeleteIt()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3205",
            Positive = static () => ScanDecks.WithFile("MZ-program"u8.ToArray(), "setup.exe"),
            Negative = static () => ScanDecks.WithFile("plain text"u8.ToArray(), "notes.txt"),
            SuggestsFix = true,
        });
    }

    [TestMethod]
    public void Psl3206_AWeakWriteProtection()
    {
        LintTestKit.For().Verify(new LintFixture
        {
            RuleId = "PSL3206",
            Positive = static () => WriteProtected(HashAlgorithmNameChoice.Sha1),
            Negative = static () => WriteProtected(HashAlgorithmNameChoice.Sha512),
        });
    }

    [TestMethod]
    public void TheOptions_AreChecked()
    {
        _ = Assert.Throws<ArgumentException>(static () => new LintOptions { Security = new SecurityLintOptions { MinSpinCount = 0 } }.Validate());
        _ = Assert.Throws<ArgumentException>(static () => new LintOptions { Security = new SecurityLintOptions { RequiredLabelSiteId = Guid.Empty } }.Validate());
        _ = Assert.Throws<ArgumentException>(static () => new LintOptions { Security = new SecurityLintOptions { DefaultLabelId = Guid.Empty } }.Validate());
        _ = Assert.Throws<ArgumentException>(static () => new LintOptions { Vba = new VbaLintOptions { MinCapabilitySeverity = (PowerSharp.Vba.Risk.MacroSeverity)9 } }.Validate());
    }

    private enum HashAlgorithmNameChoice
    {
        Sha1,
        Sha512,
    }
}
