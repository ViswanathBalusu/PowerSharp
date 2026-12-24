// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Testing;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the inspection and the property update of an encrypted PPTX (T21.14.03, FR-DOM-308): without the password only the flags of the container can be read; with it the properties are read and
/// updated, and the copy is encrypted again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-308")]
public sealed class EncryptedInspectTests
{
    private const string Password = "Test-Password-1";

    private static readonly EncryptionSettings s_agile = new() { SpinCount = 12_345, KeyBits = 128, Hash = HashAlgorithmName.SHA256 };

    private static readonly EncryptionSettings s_standard = new() { Kind = EncryptionKind.Standard };

    [TestMethod]
    public void Inspect_WithoutThePassword_GivesTheFlagsOnly()
    {
        using var stream = new MemoryStream(Deck(s_agile));

        PresentationInfo info = Presentation.Inspect(stream);

        Assert.AreEqual(DocumentFormat.Pptx, info.Format);
        Assert.IsTrue(info.IsEncrypted);
        Assert.IsTrue(info.IsPasswordProtected);
        Assert.AreEqual(12_345, info.Encryption?.SpinCount);
        Assert.IsNull(info.SlideCount);
        Assert.ThrowsExactly<EncryptedDocumentException>(() => info.ReadProperties());
        Assert.IsFalse(info.CheckPassword("wrong"));
        Assert.IsTrue(info.CheckPassword(Password));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ReadProperties_WithThePassword_ReadsThem(bool standard)
    {
        byte[] deck = Deck(standard ? s_standard : s_agile);

        Assert.AreEqual("Before", Read(deck).Core.Title);
        Assert.ThrowsExactly<InvalidPasswordException>(() => Read(deck, "wrong"));
    }

    [TestMethod]
    [Requirement("FR-SEC-008")]
    [DataRow(false)]
    [DataRow(true)]
    public void Update_WithThePassword_EncryptsTheCopyAsBefore(bool standard)
    {
        byte[] deck = Deck(standard ? s_standard : s_agile);

        byte[] updated = Update(deck, new CollectingDiagnosticsSink());

        EncryptedSaveTests.IsEncrypted(updated);
        Assert.AreEqual("After", Read(updated).Core.Title);
        Assert.AreEqual(Presentation.Inspect(new MemoryStream(deck)).Encryption, Presentation.Inspect(new MemoryStream(updated)).Encryption);

        // Only the part with the title is another one.
        Dictionary<string, uint> before = Parts(deck);
        Dictionary<string, uint> after = Parts(updated);
        CollectionAssert.AreEquivalent(before.Keys, after.Keys);
        Assert.AreEqual("docProps/core.xml", string.Join(' ', before.Where(e => after[e.Key] != e.Value).Select(static e => e.Key)));
    }

    [TestMethod]
    public void Update_WithoutThePassword_WritesNothing()
    {
        using var output = new MemoryStream();

        Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.UpdateProperties(new MemoryStream(Deck(s_agile)), output, static properties => properties.Core.Title = "After"));

        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void Update_OfASignedPackage_ReportsTheSignatureThatNoLongerHolds(bool isSigned)
    {
        var sink = new CollectingDiagnosticsSink();

        byte[] updated = Update(Deck(s_agile, isSigned), sink);

        Assert.AreEqual("After", Read(updated).Core.Title);
        Assert.AreEqual(isSigned ? 1 : 0, sink.Diagnostics.Count(static d => d.Code.Value == "PS0722"));
    }

    private static byte[] Deck(EncryptionSettings settings, bool isSigned = false)
    {
        using var presentation = Presentation.Create();
        presentation.Properties.Core.Title = "Before";
        EncryptedSaveTests.Set(presentation, Password, settings);
        if (isSigned)
        {
            presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        }

        return EncryptedSaveTests.Save(presentation);
    }

    private static byte[] Update(byte[] deck, CollectingDiagnosticsSink sink)
    {
        using var password = SecretValue.FromChars(Password);
        using var output = new MemoryStream();
        var options = new UpdatePropertiesOptions { Password = password, Diagnostics = new DiagnosticsOptions { Sink = sink } };
        Presentation.UpdateProperties(new MemoryStream(deck), output, static properties => properties.Core.Title = "After", options);
        return output.ToArray();
    }

    private static DocumentProperties Read(byte[] deck, string text = Password)
    {
        using var password = SecretValue.FromChars(text);
        using var stream = new MemoryStream(deck);
        return Presentation.Inspect(stream, new InspectOptions { Password = password }).ReadProperties();
    }

    private static Dictionary<string, uint> Parts(byte[] encrypted)
    {
        return PptxPropertyDeck.Entries(EncryptedSaveTests.Decrypt(encrypted)).ToDictionary(static e => e.Name, static e => e.Crc);
    }
}
