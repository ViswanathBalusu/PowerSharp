// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx;
using static PowerSharp.Tests.Security.Signatures.SigningTestPackage;
using static PowerSharp.Tests.Security.Signatures.TestSignatureBuilder;

namespace PowerSharp.Tests.Security;

/// <summary>
/// Tests of presentations that are signed and encrypted (T32.07.04, FR-SEC-059): the signatures are made over the inner package before it is encrypted and
/// verified after it is decrypted.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-059")]
public sealed class SignedEncryptedTests
{
    private const string Password = "Test-Password-1";

    [TestMethod]
    [DataRow(EncryptionKind.Agile)]
    [DataRow(EncryptionKind.Standard)]
    public void SignedAndEncrypted_VerifiesAfterTheLoadWithThePassword(EncryptionKind kind)
    {
        byte[] saved = SignAndEncrypt(kind);

        EncryptedSaveTests.IsEncrypted(saved);
        Assert.AreEqual(-1, saved.AsSpan().IndexOf("_xmlsignatures"u8), "The signature is inside the encrypted package.");
        Assert.ThrowsExactly<EncryptedDocumentException>(() => Presentation.Load(saved));
        using var loaded = Presentation.Load(saved, EncryptedSaveTests.Options(Password));
        AssertValid(loaded);

        // The signing profile leaves out the core properties and nothing else (OfficeSigningProfile).
        DigitalSignature outer = loaded.Security.Signatures.Verify(Trusting(RsaCertificate))[0];
        Assert.IsTrue(outer.CoversDocument);
        Assert.AreEqual("/docProps/core.xml", Assert.ContainsSingle(outer.UncoveredParts));

        // The signature covers the package that is encrypted, not the container.
        DigitalSignature inner = Assert.ContainsSingle(Verify(EncryptedSaveTests.Decrypt(saved), RsaCertificate));
        Assert.AreEqual(SignatureValidity.Valid, inner.Validity, string.Join(", ", inner.Problems));
    }

    [TestMethod]
    public void AnUneditedSave_EncryptsAgainAndKeepsTheSignatureValid()
    {
        using var first = Presentation.Load(SignAndEncrypt(EncryptionKind.Agile), EncryptedSaveTests.Options(Password));

        byte[] again = Save(first, SignatureSavePolicy.Fail);

        EncryptedSaveTests.IsEncrypted(again);
        using var loaded = Presentation.Load(again, EncryptedSaveTests.Options(Password));
        AssertValid(loaded);
    }

    [TestMethod]
    public void AnEditedSave_LeavesNoSignatureThatDoesNotHold()
    {
        using var first = Presentation.Load(SignAndEncrypt(EncryptionKind.Agile), EncryptedSaveTests.Options(Password));
        ((AutoShape)first.Slides[0].Shapes.Shapes[0]).TextBody!.Paragraphs[0].Runs.First().Text = "changed";

        Assert.ThrowsExactly<InvalidOperationException>(() => Save(first, SignatureSavePolicy.Fail));
        byte[] saved = Save(first, SignatureSavePolicy.RemoveInvalidated);

        EncryptedSaveTests.IsEncrypted(saved);
        using var loaded = Presentation.Load(saved, EncryptedSaveTests.Options(Password));
        Assert.IsEmpty(loaded.Security.Signatures);
    }

    [TestMethod]
    public void ChangedInnerContent_IsFoundAfterTheDecryption()
    {
        // The package is changed and encrypted anew, as someone who knows the password can do: the data integrity value holds, the signature does not.
        byte[] inner = EncryptedSaveTests.Decrypt(SignAndEncrypt(EncryptionKind.Agile));
        string slide = Read(inner, "ppt/slides/slide1.xml")!;
        using var changed = Presentation.Load(Replace(inner, "ppt/slides/slide1.xml", slide.Replace("text", "test", StringComparison.Ordinal)));
        EncryptedSaveTests.Set(changed, Password, new EncryptionSettings { SpinCount = 10_000 });
        byte[] encrypted = Save(changed, SignatureSavePolicy.KeepInvalid);

        using var loaded = Presentation.Load(encrypted, EncryptedSaveTests.Options(Password));

        DigitalSignature result = Assert.ContainsSingle(loaded.Security.Signatures.Verify(Trusting(RsaCertificate)));
        Assert.AreEqual(SignatureValidity.Invalid, result.Validity);
        Assert.IsTrue(result.Problems.Any(static problem => problem.Kind == SignatureProblemKind.ContentChanged && problem.Part == "/ppt/slides/slide1.xml"));
    }

    private static void AssertValid(Presentation presentation)
    {
        DigitalSignature result = Assert.ContainsSingle(presentation.Security.Signatures.Verify(Trusting(RsaCertificate)));
        Assert.AreEqual(SignatureValidity.Valid, result.Validity, string.Join(", ", result.Problems));
    }

    private static byte[] SignAndEncrypt(EncryptionKind kind)
    {
        using var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[6]);
        _ = slide.Shapes.Shapes.AddTextBox(default, "text");
        EncryptedSaveTests.Set(presentation, Password, kind == EncryptionKind.Agile ? new EncryptionSettings { SpinCount = 10_000 } : new EncryptionSettings { Kind = kind });
        presentation.Security.Signatures.Add(new SignatureRequest(RsaCertificate));
        return EncryptedSaveTests.Save(presentation);
    }

    private static byte[] Save(Presentation presentation, SignatureSavePolicy policy)
    {
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx, new SaveOptions { Security = new SecuritySaveOptions { Signatures = policy } });
        return output.ToArray();
    }
}
