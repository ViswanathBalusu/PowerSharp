// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Formats;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>What DeckView says about the protection of a presentation (T32.14.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-300")]
[Requirement("FR-SEC-304")]
public sealed class SecurityDeckViewContributorTests
{
    private const string Phrase = "Correct-Horse-7";

    private static readonly Guid s_label = new("2c6f3a10-1111-4222-8333-444455556666");
    private static readonly Guid s_site = new("7d1e2b20-aaaa-4bbb-8ccc-ddddeeeeffff");

    [TestMethod]
    public void ADeckWithoutProtection_HasNoObject()
    {
        using Presentation created = ScanDecks.Create();
        using Presentation loaded = ViewJson.Reload(created, DocumentFormat.Pptx);
        _ = created.Security;

        Assert.IsNull(ViewJson.Member(created, DetailLevel.Full, "security"));
        Assert.IsNull(ViewJson.Member(loaded, DetailLevel.Full, "security"));
        Assert.IsNull(loaded.ExistingSecurity?.Encryption);
    }

    [TestMethod]
    public void AProtectedDeck_HasTheParameters_AndNoSecret()
    {
        using Presentation deck = ScanDecks.Create();
        using (var password = SecretValue.FromChars(Phrase))
        {
            deck.Security.SetPassword(password);
            deck.Security.SetWriteProtection(password);
        }

        _ = deck.Security.SensitivityLabels.Set(s_label, s_site, LabelAssignmentMethod.Privileged, ContentMarkings.Header | ContentMarkings.Watermark);

        Assert.AreEqual("""{"encrypted":true,"labels":1}""", ViewJson.Member(deck, DetailLevel.Outline, "security")?.GetRawText());
        JsonElement full = ViewJson.Member(deck, DetailLevel.Full, "security")!.Value;
        JsonElement encryption = full.GetProperty("encryption");
        Assert.AreEqual("agile", encryption.GetProperty("kind").GetString());
        Assert.AreEqual(256, encryption.GetProperty("keyBits").GetInt32());
        Assert.AreEqual(100_000, encryption.GetProperty("spinCount").GetInt32());
        Assert.IsTrue(encryption.GetProperty("integrity").GetBoolean());
        Assert.IsFalse(encryption.GetProperty("weak").GetBoolean());
        Assert.IsFalse(full.GetProperty("writeProtection").GetProperty("legacyForm").GetBoolean());
        JsonElement label = full.GetProperty("labels").EnumerateArray().Single();
        Assert.AreEqual(s_label.ToString("D"), label.GetProperty("id").GetString());
        Assert.AreEqual("privileged", label.GetProperty("method").GetString());
        Assert.AreEqual("""["header","watermark"]""", label.GetProperty("contentMarkings").GetRawText());
        string everything = deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson();
        Assert.DoesNotContain(Phrase, everything);
        Assert.DoesNotContain("salt", everything);
        Assert.DoesNotContain("hashValue", everything);
    }

    [TestMethod]
    public void WeakEncryption_IsMarked()
    {
        using Presentation deck = ScanDecks.Create();
        using var password = SecretValue.FromChars(Phrase);
        deck.Security.SetPassword(password, new EncryptionSettings { SpinCount = 50_000 });

        Assert.IsTrue(ViewJson.Member(deck, DetailLevel.Full, "security")!.Value.GetProperty("encryption").GetProperty("weak").GetBoolean());
    }

    [TestMethod]
    [Requirement("FR-AIX-014")]
    public void ASignedDeck_ListsTheSignature_AndAnEditInvalidatesIt()
    {
        using Presentation source = ScanDecks.Create();
        source.Security.Signatures.Add(new SignatureRequest(TestSignatureBuilder.RsaCertificate));
        Assert.AreEqual(1, ViewJson.Member(source, DetailLevel.Outline, "security")!.Value.GetProperty("signaturesAtSave").GetInt32());
        using Presentation deck = ViewJson.Reload(source, DocumentFormat.Pptx);

        Assert.AreEqual("""{"signed":true}""", ViewJson.Member(deck, DetailLevel.Outline, "security")?.GetRawText());
        Assert.IsTrue(ViewJson.Member(deck, DetailLevel.Outline, "format")!.Value.GetProperty("signed").GetBoolean());
        JsonElement signature = ViewJson.Member(deck, DetailLevel.Full, "security")!.Value.GetProperty("signatures").EnumerateArray().Single();
        Assert.AreEqual(TestSignatureBuilder.RsaCertificate.Thumbprint, signature.GetProperty("thumbprint").GetString());
        Assert.IsFalse(signature.TryGetProperty("invalidatedByChanges", out _));
        string subject = signature.GetProperty("subject").GetString()!;
        string prompt = deck.Describe(new DescribeOptions(DetailLevel.Full)).ToPromptText();
        Assert.IsGreaterThan(prompt.IndexOf("<document_content", StringComparison.Ordinal), prompt.IndexOf(subject, StringComparison.Ordinal));

        deck.Slides[0].Name = "Changed";

        Assert.IsTrue(ViewJson.Member(deck, DetailLevel.Full, "security")!.Value.GetProperty("signatures").EnumerateArray().Single().GetProperty("invalidatedByChanges").GetBoolean());
        deck.Security.Signatures.Clear();
        Assert.IsNull(ViewJson.Member(deck, DetailLevel.Full, "security"));
    }

    [TestMethod]
    public void AnEmbeddedProgram_HasItsRisk()
    {
        using Presentation deck = ScanDecks.WithFile("MZ\0\0"u8.ToArray(), "setup.exe");

        var root = JsonElement.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());

        Assert.Contains("executable", ViewJson.All(root, "oleRisk").Single().EnumerateArray().Select(static flag => flag.GetString()));
        Assert.IsEmpty(ViewJson.All(JsonElement.Parse(deck.Describe(new DescribeOptions(DetailLevel.Style)).ToJson()), "oleRisk"));
    }
}
