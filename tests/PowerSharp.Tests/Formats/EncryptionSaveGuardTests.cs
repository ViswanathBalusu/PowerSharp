// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Formats;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats;

/// <summary>
/// The guard of every save: a presentation with a password is written by no writer that does not declare that it encrypts, and nothing is touched
/// by the refused save; after <c>RemovePassword</c> it is written (FR-SEC-058).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-058")]
public sealed class EncryptionSaveGuardTests
{
    private static Presentation Protected()
    {
        var presentation = Presentation.Create();
        using var password = SecretValue.FromChars("guard-test");
        presentation.Security.SetPassword(password);
        return presentation;
    }

    private static FormatTable Table(IPresentationWriter writer)
    {
        return new FormatTable([], [writer]);
    }

    [TestMethod]
    public async Task APlainWriter_IsNeverCalledAndNothingIsWritten()
    {
        var writer = new FakePresentationWriter(DocumentFormat.Odp);
        using Presentation presentation = Protected();
        using var stream = new MemoryStream();

        FeatureNotSupportedException thrown = Assert.ThrowsExactly<FeatureNotSupportedException>(
            () => presentation.Save(stream, DocumentFormat.Odp, null, Table(writer)));
        await Assert.ThrowsExactlyAsync<FeatureNotSupportedException>(
            async () => await presentation.SaveAsync(stream, DocumentFormat.Odp, null, Table(writer), CancellationToken.None));

        Assert.AreEqual(FormatErrorCodes.Write, thrown.Code);
        Assert.IsEmpty(writer.Calls);
        Assert.AreEqual(0L, stream.Length);
    }

    [TestMethod]
    public void AnExistingTargetFile_StaysUnchanged()
    {
        DirectoryInfo folder = Directory.CreateTempSubdirectory();
        string path = Path.Combine(folder.FullName, "deck.odp");
        File.WriteAllText(path, "before");
        using Presentation presentation = Protected();

        Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(path, null, Table(new FakePresentationWriter(DocumentFormat.Odp))));

        Assert.AreEqual("before", File.ReadAllText(path));
        CollectionAssert.AreEqual(new[] { path }, Directory.GetFiles(folder.FullName));
        folder.Delete(recursive: true);
    }

    [TestMethod]
    public void AfterRemovePassword_TheDocumentIsWritten()
    {
        using Presentation presentation = Protected();
        presentation.Security.RemovePassword();
        using var stream = new MemoryStream();

        presentation.Save(stream, DocumentFormat.Odp, null, Table(new FakePresentationWriter(DocumentFormat.Odp)));

        Assert.AreEqual("fake:Odp", Encoding.UTF8.GetString(stream.ToArray()));
    }

    [TestMethod]
    public void ThePptxWriter_EncryptsButNotTheFlatForm()
    {
        using Presentation presentation = Protected();
        using var stream = new MemoryStream();

        Assert.ThrowsExactly<FeatureNotSupportedException>(() => presentation.Save(stream, DocumentFormat.PptxFlatXml));
        Assert.AreEqual(0L, stream.Length);

        presentation.Save(stream, DocumentFormat.Pptx);
        CollectionAssert.AreEqual(new byte[] { 0xD0, 0xCF, 0x11, 0xE0 }, stream.ToArray()[..4]);
    }

    [TestMethod]
    public void AWriterThatDeclaresThatItEncrypts_IsCalled()
    {
        var writer = new Encrypting();
        using Presentation presentation = Protected();

        presentation.Save(new MemoryStream(), DocumentFormat.Odp, null, Table(writer));

        Assert.AreEqual(1, writer.Writes);
    }

    private sealed class Encrypting : IEncryptingPresentationWriter
    {
        public int Writes { get; private set; }

        public IReadOnlyList<DocumentFormat> Formats => [DocumentFormat.Odp];

        public void Write(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options)
        {
            Writes++;
        }

        public ValueTask WriteAsync(Presentation presentation, Stream stream, DocumentFormat format, SaveOptions options, CancellationToken cancellationToken)
        {
            Writes++;
            return ValueTask.CompletedTask;
        }
    }
}
