// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Security;
using PowerSharp.Formats;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Operations.Security;

/// <summary>The operations on digital signatures, with test certificates (T32.14.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-301")]
[Requirement("FR-SEC-303")]
public sealed class SignatureOperationsTests
{
    private static readonly OperationTestKit s_kit = OperationTestKit.For(SecurityOperationModule.Instance).WithSnapshot(HostSecrets.Dump);

    private static Presentation Signed(DocumentFormat format, int count = 1)
    {
        using Presentation deck = ScanDecks.Create();
        for (int i = 0; i < count; i++)
        {
            deck.Security.Signatures.Add(new SignatureRequest(TestSignatureBuilder.RsaCertificate) { Comments = "Signature " + (i + 1) });
        }

        return ViewJson.Reload(deck, format);
    }

    private static JsonElement Verify(Presentation deck)
    {
        return s_kit.Apply(deck, new VerifySignaturesOperation()).Applied().Result.Operations[0].Data!.Value;
    }

    [TestMethod]
    [DataRow("rsa", null)]
    [DataRow("rsa", "rsaPss")]
    [DataRow("ec", "ecdsa")]
    public void Sign_SignsTheNextSave(string certificate, string? algorithm)
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Apply(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = certificate, Comments = "Approved", Algorithm = algorithm }).Applied().Changed(0, "deck");

        Assert.AreEqual("""{"signatures":[],"signaturesAtSave":1}""", Verify(deck).GetRawText());
        using Presentation signed = ViewJson.Reload(deck, DocumentFormat.Pptx);
        DigitalSignature signature = signed.Security.Signatures.Single();
        Assert.AreEqual("Approved", signature.Comments);
        Assert.IsTrue(IsIntact(signature), string.Join("; ", signature.Problems));
    }

    [TestMethod]
    [Requirement("FR-SEC-302")]
    [Requirement("FR-SEC-304")]
    public void Sign_WithWhatTheHostDoesNotHave_IsRefused()
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Validate(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "nobody" }).Rejected().Error("PSA3202").At("/ops/0/certificateRef").HasHint();
        _ = s_kit.Validate(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "public" }).Rejected().Error("PSA3202").At("/ops/0/certificateRef");
        _ = s_kit.Validate(deck, new SignPresentationOperation { CertificateRef = "rsa" }).Rejected().Error("PSA3202").At("/ops/0/certificateRef");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "rsa", Algorithm = "ecdsa" }).Rejected().Error("PSA3202").Expected("ECDSA").Found("RSA");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "rsa", XadesLevel = "baselineT" })
            .Rejected().Error("PSA3207").At("/ops/0/xadesLevel").Expected("baselineB").Found("baselineT").HasHint();
        _ = s_kit.Validate(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "rsa", Comments = new string('x', 1_025) }).Rejected().Error("PSA3806").At("/ops/0/comments");
        _ = s_kit.Apply(deck, HostSecrets.WithTimestamps, new SignPresentationOperation { CertificateRef = "rsa", XadesLevel = "baselineT" }).Applied();
        SignatureRequest request = deck.Security.Signatures.Queued.Single();
        Assert.AreEqual(XadesLevel.BaselineT, request.Level);
        Assert.IsNotNull(request.TimestampClient);
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Ppt)]
    public void Sign_ASignedDeck_KeepsTheSignatureThatItHas(DocumentFormat format)
    {
        using Presentation deck = Signed(format);

        _ = s_kit.Apply(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "rsa" }).Applied();

        Assert.IsTrue(deck.IsContentAsLoaded);
        Assert.IsFalse(Verify(deck).GetProperty("signatures")[0].TryGetProperty("invalidatedByChanges", out _));
        using Presentation twice = ViewJson.Reload(deck, format);
        Assert.HasCount(2, twice.Security.Signatures.ToList());
        Assert.IsTrue(twice.Security.Signatures.All(IsIntact));
    }

    [TestMethod]
    public void Verify_SaysWhatEachSignatureIs_AndWhatEditsDoToIt()
    {
        using Presentation deck = Signed(DocumentFormat.Pptx);

        JsonElement signature = Verify(deck).GetProperty("signatures")[0];
        Assert.AreEqual("opcXmlDsig", signature.GetProperty("kind").GetString());
        Assert.IsTrue(IsIntact(deck.Security.Signatures.Single()));
        Assert.AreEqual(TestSignatureBuilder.RsaCertificate.Thumbprint, signature.GetProperty("thumbprint").GetString());

        deck.Slides[0].Name = "Changed";
        Assert.IsTrue(Verify(deck).GetProperty("signatures")[0].GetProperty("invalidatedByChanges").GetBoolean());
    }

    [TestMethod]
    public void Remove_OneOfTwo_KeepsTheOther()
    {
        using Presentation deck = Signed(DocumentFormat.Pptx, 2);
        string first = Verify(deck).GetProperty("signatures")[0].GetProperty("id").GetString()!;
        string second = Verify(deck).GetProperty("signatures")[1].GetProperty("id").GetString()!;

        _ = s_kit.Apply(deck, new RemoveSignaturesOperation { SignatureIds = [first] }).Applied().Changed(0, "deck");

        Assert.AreEqual(second, Verify(deck).GetProperty("signatures").EnumerateArray().Single().GetProperty("id").GetString());
        _ = s_kit.Validate(deck, new RemoveSignaturesOperation { SignatureIds = [first] }).Rejected().Error("PSA3803").At("/ops/0/signatureIds/0").ExpectedIncludes(second);
        using Presentation saved = ViewJson.Reload(deck, DocumentFormat.Pptx);
        Assert.IsTrue(IsIntact(saved.Security.Signatures.Single()));
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx)]
    [DataRow(DocumentFormat.Odp)]
    [DataRow(DocumentFormat.Ppt)]
    public void Remove_All_LeavesNone(DocumentFormat format)
    {
        using Presentation deck = Signed(format);

        _ = s_kit.Apply(deck, HostSecrets.Options, new SignPresentationOperation { CertificateRef = "rsa" }, new RemoveSignaturesOperation { All = true }).Applied();

        Assert.AreEqual("""{"signatures":[]}""", Verify(deck).GetRawText());
        using Presentation saved = ViewJson.Reload(deck, format);
        Assert.HasCount(0, saved.Security.Signatures.ToList());
    }

    [TestMethod]
    public void Remove_NeedsOneOfItsTwoMembers()
    {
        using Presentation deck = Signed(DocumentFormat.Pptx);

        _ = s_kit.Validate(deck, new RemoveSignaturesOperation()).Rejected().Error("PSA3806").At("/ops/0/signatureIds");
        _ = s_kit.Validate(deck, new RemoveSignaturesOperation { All = true, SignatureIds = ["x"] }).Rejected().Error("PSA3806").At("/ops/0/signatureIds");
    }

    [TestMethod]
    [Requirement("FR-AIX-142")]
    [Requirement("FR-AIX-141")]
    public void ADryRunARollbackAndAnUndo_LeaveTheSignaturesAsTheyWere()
    {
        using Presentation deck = Signed(DocumentFormat.Pptx, 2);
        string before = Verify(deck).GetRawText();
        DeckOperation[] all = [new SignPresentationOperation { CertificateRef = "rsa" }, new RemoveSignaturesOperation { All = true }];

        _ = s_kit.DryRunThenRealRun(Signed(DocumentFormat.Pptx), HostSecrets.Options, all);
        _ = s_kit.Apply(deck, HostSecrets.Options, [.. all, new SignPresentationOperation { CertificateRef = "nobody" }]).Rejected().ModelUnchanged();
        Assert.AreEqual(before, Verify(deck).GetRawText());

        deck.EnableHistory(HistoryOptions.Default);
        _ = s_kit.Apply(deck, HostSecrets.Options, all).Applied();
        Assert.IsNotNull(deck.History!.Undo());
        Assert.AreEqual(before, Verify(deck).GetRawText());
        using Presentation saved = ViewJson.Reload(deck, DocumentFormat.Pptx);
        Assert.HasCount(2, saved.Security.Signatures.ToList());
        Assert.IsTrue(saved.Security.Signatures.All(IsIntact));
    }

    // No computer trusts the certificate of the tests, and that alone makes a signature invalid.
    private static bool IsIntact(DigitalSignature signature)
    {
        return signature.Problems.All(static problem => problem.Kind is SignatureProblemKind.CertificateUntrusted or SignatureProblemKind.RevocationUnknown);
    }
}
