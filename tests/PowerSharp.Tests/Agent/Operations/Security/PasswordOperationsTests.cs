// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Security;
using PowerSharp.Formats;
using PowerSharp.Formats.Ppt;
using PowerSharp.Security;
using PowerSharp.Security.Protection;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Views;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Operations.Security;

/// <summary>The operations on the password, the write protection and the notices of a deck (T32.14.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-301")]
[Requirement("FR-SEC-303")]
public sealed class PasswordOperationsTests
{
    private static readonly OperationTestKit s_kit = OperationTestKit.For(SecurityOperationModule.Instance).WithSnapshot(HostSecrets.Dump);

    private static Presentation Protected()
    {
        Presentation deck = ScanDecks.Create();
        using var password = SecretValue.FromChars(HostSecrets.OtherPhrase);
        deck.Security.SetPassword(password, new EncryptionSettings { SpinCount = 20_000 });
        return deck;
    }

    [TestMethod]
    public void SetPassword_EncryptsTheNextSave_WithThePasswordOfTheHost()
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Apply(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", KeyBits = 128, Hash = "sha256", SpinCount = 100_000 }).Applied().Changed(0, "deck");

        EncryptionInfo encryption = deck.Security.Encryption!;
        Assert.AreEqual((EncryptionKind.Agile, 128, "SHA256", 100_000), (encryption.Kind, encryption.KeyBits, encryption.Hash, encryption.SpinCount!.Value));
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var password = SecretValue.FromChars(HostSecrets.Phrase);
        using var loaded = Presentation.Load(file, new LoadOptions { Password = password });
        Assert.IsTrue(loaded.Security.HasPassword);
    }

    [TestMethod]
    [Requirement("FR-SEC-302")]
    [Requirement("FR-SEC-304")]
    public void SetPassword_WithASecretThatCannotBeUsed_NamesTheMember_AndNotTheValue()
    {
        using Presentation deck = ScanDecks.Create();

        ErrorExpectation unknown = s_kit.Validate(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "hunter-2" }).Rejected().Error("PSA3201").At("/ops/0/secretRef").HasHint();
        Assert.DoesNotContain("hunter", unknown.Error.ToString());
        _ = s_kit.Validate(deck, new SetPasswordOperation { SecretRef = "deck" }).Rejected().Error("PSA3201").At("/ops/0/secretRef");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "long" }).Rejected().Error("PSA3201").At("/ops/0/secretRef").Expected("a secret of 1 to 255 characters").Found(null);
    }

    [TestMethod]
    [Requirement("FR-SEC-302")]
    public void APassword_IsNoMemberOfTheSchema()
    {
        using Presentation deck = ScanDecks.Create();

        ApplyResult result = new OperationEngine(OperationRegistry.Core).ApplyJson(
            deck, "{\"ops\":[{\"op\":\"setPassword\",\"secretRef\":\"deck\",\"password\":\"" + HostSecrets.Phrase + "\"}]}");

        Assert.AreEqual("PSA3805", result.Errors[0].Code);
        Assert.IsFalse(deck.Security.HasPassword);
    }

    [TestMethod]
    public void WeakSettings_NeedConsent()
    {
        using Presentation deck = ScanDecks.Create();
        var standard = new SetPasswordOperation { SecretRef = "deck", Kind = "standard" };
        var quick = new SetPasswordOperation { SecretRef = "deck", SpinCount = 99_999 };

        _ = s_kit.Validate(deck, HostSecrets.Options, standard).Rejected().Error("PSA3206").At("/ops/0/kind").Expected("agile").Found("standard");
        _ = s_kit.Validate(deck, HostSecrets.Options, quick).Rejected().Error("PSA3206").At("/ops/0/spinCount").Expected("at least 100000").Found("99999");
        _ = s_kit.Apply(deck, HostSecrets.Options, quick with { AllowWeak = true }).Applied();
        Assert.AreEqual(99_999, deck.Security.Encryption!.SpinCount);
        _ = s_kit.Apply(deck, HostSecrets.Options, standard with { AllowWeak = true }).Applied();
        Assert.AreEqual(EncryptionKind.Standard, deck.Security.Encryption!.Kind);
    }

    [TestMethod]
    public void OptionsOfAnotherFormat_AreRefused()
    {
        using Presentation created = ScanDecks.Create();
        using Presentation odp = ViewJson.Reload(created, DocumentFormat.Odp);
        using Presentation ppt = ViewJson.Reload(created, DocumentFormat.Ppt);

        _ = s_kit.Validate(created, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", Kind = "rc4CryptoApi", AllowWeak = true })
            .Rejected().Error("PSA3205").At("/ops/0/kind").Expected("agile", "standard").Found("rc4CryptoApi");
        _ = s_kit.Validate(created, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", EncryptDocumentProperties = false }).Rejected().Error("PSA3205").At("/ops/0/encryptDocumentProperties");
        _ = s_kit.Validate(created, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", Kind = "standard", KeyBits = 256, AllowWeak = true }).Rejected().Error("PSA3205").At("/ops/0/keyBits");
        _ = s_kit.Validate(odp, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", Kind = "agile" }).Rejected().Error("PSA3205").At("/ops/0/kind");
        _ = s_kit.Apply(odp, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck" }).Applied();
        _ = s_kit.Validate(ppt, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", Hash = "sha512", AllowWeak = true }).Rejected().Error("PSA3205").At("/ops/0/hash");
        _ = s_kit.Validate(ppt, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck" }).Rejected().Error("PSA3206").Expected("agile").Found("rc4CryptoApi");
        _ = s_kit.Apply(ppt, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", EncryptDocumentProperties = false, AllowWeak = true }).Applied();
        Assert.AreEqual(EncryptionKind.Rc4CryptoApi, ppt.Security.Encryption!.Kind);
        Assert.IsFalse(ppt.Security.EncryptDocumentProperties);
    }

    [TestMethod]
    public void ValuesOutOfRange_AreRefused()
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Validate(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", Kind = "aes" }).Rejected().Error("PSA3805").At("/ops/0/kind").Found("aes");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", KeyBits = 64 }).Rejected().Error("PSA3805").At("/ops/0/keyBits");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck", SpinCount = 9 }).Rejected().Error("PSA3806").At("/ops/0/spinCount");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SetWriteProtectionOperation { SecretRef = "deck", Hash = "md5" }).Rejected().Error("PSA3805").At("/ops/0/hash");
    }

    [TestMethod]
    public void RemovePassword_WritesAPlainFile()
    {
        using Presentation deck = Protected();

        _ = s_kit.Apply(deck, new RemovePasswordOperation()).Applied().Changed(0, "deck");
        Assert.IsFalse(deck.Security.HasPassword);
        long version = deck.Version;
        _ = s_kit.Apply(deck, new RemovePasswordOperation()).Applied().Changed(0);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void WriteProtection_IsSetWithThePasswordOfTheHost_AndRemoved()
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Validate(deck, HostSecrets.Options, new SetWriteProtectionOperation { SecretRef = "deck", SpinCount = 50_000 }).Rejected().Error("PSA3206").At("/ops/0/spinCount");
        _ = s_kit.Validate(deck, HostSecrets.Options, new SetWriteProtectionOperation { SecretRef = "none" }).Rejected().Error("PSA3201").At("/ops/0/secretRef");
        _ = s_kit.Apply(deck, HostSecrets.Options, new SetWriteProtectionOperation { SecretRef = "deck", Hash = "sha384" }).Applied().Changed(0, "deck");
        using (var password = SecretValue.FromChars(HostSecrets.Phrase))
        {
            Assert.IsTrue(deck.Security.VerifyWriteProtectionPassword(password));
        }

        Assert.Contains("384", deck.Security.WriteProtection!.AlgorithmName);
        _ = s_kit.Apply(deck, new RemoveWriteProtectionOperation()).Applied().Changed(0, "deck");
        Assert.IsNull(deck.Security.WriteProtection);
    }

    [TestMethod]
    public void TheNotices_AreSetAndTakenAway()
    {
        using Presentation deck = ScanDecks.Create();

        _ = s_kit.Apply(deck, new SetReadOnlyRecommendedOperation { Value = true }, new SetMarkedAsFinalOperation { Value = true }).Applied().Changed(0, "deck").Changed(1, "deck");
        Assert.IsTrue(DocSecurityMapper.GetReadOnlyRecommended(deck.Properties));
        Assert.IsTrue(DocSecurityMapper.GetMarkedAsFinal(deck.Properties));
        _ = s_kit.Apply(deck, new SetReadOnlyRecommendedOperation { Value = true }, new SetMarkedAsFinalOperation { Value = true }).Applied().Changed(0).Changed(1);
        _ = s_kit.Apply(deck, new SetReadOnlyRecommendedOperation { Value = false }, new SetMarkedAsFinalOperation { Value = false }).Applied();
        Assert.IsFalse(DocSecurityMapper.GetReadOnlyRecommended(deck.Properties));
        Assert.IsFalse(DocSecurityMapper.GetMarkedAsFinal(deck.Properties));
        Assert.IsNull(deck.Properties.Core.ContentStatus);
    }

    [TestMethod]
    [Requirement("FR-AIX-142")]
    public void ADryRunAndARollback_LeaveTheProtectionAsItWas()
    {
        DeckOperation[] all =
        [
            new SetPasswordOperation { SecretRef = "deck" }, new SetReadOnlyRecommendedOperation { Value = true }, new SetMarkedAsFinalOperation { Value = true }, new RemovePasswordOperation(),
        ];
        _ = s_kit.DryRunEqualsRealRun(Protected, HostSecrets.Options, all);

        using Presentation deck = Protected();
        _ = s_kit.Apply(deck, HostSecrets.Options, [.. all, new SetWriteProtectionOperation { SecretRef = "deck" }, new SetPasswordOperation { SecretRef = "none" }]).Rejected().ModelUnchanged();

        // The password that came back is still the usable one.
        Assert.AreEqual(20_000, deck.Security.Encryption!.SpinCount);
        using var file = new MemoryStream();
        deck.Save(file, DocumentFormat.Pptx);
        file.Position = 0;
        using var password = SecretValue.FromChars(HostSecrets.OtherPhrase);
        using var loaded = Presentation.Load(file, new LoadOptions { Password = password });
        Assert.HasCount(1, loaded.Slides);
    }

    [TestMethod]
    [Requirement("FR-AIX-141")]
    public void Undo_BringsTheOldPasswordBack_AndDisposalClearsAll()
    {
        Presentation deck = Protected();
        deck.EnableHistory(HistoryOptions.Default);
        SecretValue before = deck.Security.Password!;
        _ = s_kit.Apply(deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck" }).Applied();
        SecretValue after = deck.Security.Password!;

        Assert.IsNotNull(deck.History!.Undo());
        Assert.AreSame(before, deck.Security.Password);
        Assert.AreEqual(HostSecrets.OtherPhrase, new string(before.AsSpan()));
        Assert.IsNotNull(deck.History.Redo());
        Assert.AreEqual(HostSecrets.Phrase, new string(deck.Security.Password!.AsSpan()));

        deck.Dispose();
        _ = Assert.Throws<ObjectDisposedException>(() => before.AsSpan().Length);
        _ = Assert.Throws<ObjectDisposedException>(() => after.AsSpan().Length);
    }

    [TestMethod]
    [Requirement("FR-SEC-302")]
    public void NoResultHasAPassword()
    {
        using Presentation deck = ScanDecks.Create();

        string json = s_kit.Apply(
            deck, HostSecrets.Options, new SetPasswordOperation { SecretRef = "deck" }, new SetWriteProtectionOperation { SecretRef = "other" }).Applied().Result.ToJson(OperationRegistry.Core);

        Assert.DoesNotContain(HostSecrets.Phrase, json);
        Assert.DoesNotContain(HostSecrets.OtherPhrase, json);
        Assert.AreEqual(JsonValueKind.Object, JsonElement.Parse(json).ValueKind);
    }
}
