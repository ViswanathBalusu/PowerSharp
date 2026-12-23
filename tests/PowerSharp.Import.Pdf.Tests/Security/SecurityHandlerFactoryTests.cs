// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Filters;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>
/// Tests of <see cref="SecurityHandlerFactory"/> (T31.05.04): whole files are opened with each password, refused with the exceptions of the specification, and
/// nothing that is reported or traced holds a password or a key.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-081")]
[Requirement("FR-IMP-085")]
[Requirement("FR-IMP-086")]
[Requirement("FR-IMP-089")]
public sealed class SecurityHandlerFactoryTests
{
    private const int EncryptNumber = 10;

    private readonly FilterTestContext _context = new();

    public static IEnumerable<object[]> Vectors => EncryptionVector.All.Select(static v => new object[] { v.Name });

    private static EncryptionVector Vector(string name)
    {
        return EncryptionVector.All.Single(v => v.Name == name);
    }

    // A file whose object 7 2 is a stream with an encrypted string and encrypted data.
    private PdfObjectStore Store(EncryptionVector vector, string? encryption = null)
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal()
            .AddStream(7, $"/Note <{vector.Cipher}>", vector.CipherBytes, generation: 2)
            .AddObject(EncryptNumber, encryption ?? vector.Dictionary)
            .Build();
        Assert.IsTrue(StartXrefLocator.TryFind(file.Bytes.Span, null, null, out PdfStartXref start));
        Assert.AreEqual(TrailerChainStatus.Read, TrailerChain.TryRead(file.Bytes.Span, start, null, _context.Guard, null, null, out TrailerChain? chain));
        return new PdfObjectStore(file.Bytes, chain!, _context.Guard, names: chain!.Names);
    }

    private PdfSecurity? Open(PdfObjectStore store, string? password)
    {
        PdfArray id = _context.Dictionary($"<< /ID [<{EncryptionVector.FileId}> <00>] >>").Get("ID"u8)!.AsArray()!;
        return SecurityHandlerFactory.Open(store, new PdfReference(EncryptNumber, 0), id, password is null ? null : PowerSharp.Security.SecretValue.FromChars(password), new DiagnosticsReporter(_context.Sink));
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void EachRevision_OpensWithBothPasswords(string name)
    {
        EncryptionVector vector = Vector(name);
        foreach ((string password, PdfAccess access) in new[] { (vector.UserPassword, PdfAccess.User), (vector.OwnerPassword, PdfAccess.Owner) })
        {
            PdfObjectStore store = Store(vector);
            PdfDictionary before = store.Resolve(EncryptionVector.Object).AsStream()!.Dictionary;
            Assert.AreEqual(vector.Cipher, Convert.ToHexString(before.Get("Note"u8)!.AsString()!.Bytes));

            using PdfSecurity security = Open(store, password)!;

            Assert.AreEqual(vector.Version, security.Version);
            Assert.AreEqual(vector.Revision, security.Revision);
            Assert.AreEqual(vector.Key.Length * 4, security.KeyBits);
            Assert.AreEqual(EncryptionVector.Permissions, security.Permissions);
            Assert.AreEqual(access, security.Access);

            // The object that was read before is read again, now decrypted; the encryption dictionary is not encrypted.
            PdfStream stream = store.Resolve(EncryptionVector.Object).AsStream()!;
            Assert.AreEqual(EncryptionVector.Text, Encoding.Latin1.GetString(stream.Dictionary.Get("Note"u8)!.AsString()!.Bytes));
            Assert.AreEqual(EncryptionVector.Text, Encoding.Latin1.GetString(store.GetEncodedData(stream).Span));
            PdfDictionary encryption = store.Resolve(new PdfReference(EncryptNumber, 0)).AsDictionary()!;
            Assert.AreEqual(vector.Owner, Convert.ToHexString(encryption.Get("O"u8)!.AsString()!.Bytes));
        }

        Assert.AreEqual(0, _context.Sink.Count);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void MissingAndWrongPasswords_AreRefusedWithoutASecretInAnyText(string name)
    {
        const string Wrong = "wr0ng-Pa55phrase";
        EncryptionVector vector = Vector(name);
        var traced = new ConcurrentQueue<string>();
        using var activities = new ActivityListener
        {
            ShouldListenTo = static _ => true,
            Sample = static (ref _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => traced.Enqueue(activity.DisplayName + " " + string.Join(' ', activity.TagObjects)),
        };
        ActivitySource.AddActivityListener(activities);
        using var meters = new MeterListener { InstrumentPublished = static (instrument, listener) => listener.EnableMeasurementEvents(instrument) };
        meters.SetMeasurementEventCallback<long>((instrument, value, tags, _) => traced.Enqueue(instrument.Name + " " + string.Join(' ', tags.ToArray())));
        meters.Start();

        EncryptedDocumentException missing = Assert.ThrowsExactly<EncryptedDocumentException>(() => Open(Store(vector), null));
        _ = Assert.ThrowsExactly<EncryptedDocumentException>(() => Open(Store(vector), string.Empty));
        InvalidPasswordException wrong = Assert.ThrowsExactly<InvalidPasswordException>(() => Open(Store(vector), Wrong));
        InvalidPasswordException notEncodable = Assert.ThrowsExactly<InvalidPasswordException>(() => Open(Store(vector), "\u4E2D\u0007"));
        PdfObjectStore store = Store(vector);
        using PdfSecurity security = Open(store, vector.UserPassword)!;

        Assert.AreEqual(4, _context.Sink.Count);
        List<string> texts = [missing.ToString(), wrong.ToString(), notEncodable.ToString(), security.ToString(), .. traced];
        foreach (Diagnostic diagnostic in _context.Sink.Diagnostics)
        {
            Assert.AreEqual("PSA3103", diagnostic.Code.ToString());
            texts.Add(diagnostic.ToString());
            texts.Add(diagnostic.Message);
        }

        foreach (string secret in (string[])[Wrong, vector.UserPassword, vector.OwnerPassword, vector.Key])
        {
            foreach (string form in (string[])[secret, Convert.ToHexString(Encoding.UTF8.GetBytes(secret)), Convert.ToBase64String(Encoding.UTF8.GetBytes(secret))])
            {
                Assert.IsFalse(texts.Exists(text => Holds(text, form)), "A secret is in a text.");
            }
        }
    }

    // "owner" is a word that a message may use; it counts only as a quoted value.
    private static bool Holds(string text, string secret)
    {
        return text.Contains(secret == "owner" ? "'owner'" : secret, StringComparison.OrdinalIgnoreCase);
    }

    [TestMethod]
    public void EmptyUserPassword_OpensTheFileAndTheOwnerPasswordStillCounts()
    {
        // Revision 2 with an empty user password: the entries are those of Algorithms 3 and 4 as the writer of these tests computes them.
        (string encryption, string cipher) = EmptyPasswordFile.Create("owner");
        EncryptionVector vector = EncryptionVector.R2 with { Cipher = cipher };

        foreach ((string? password, PdfAccess access) in new[] { (null, PdfAccess.User), ("something else", PdfAccess.User), ("owner", PdfAccess.Owner) })
        {
            PdfObjectStore store = Store(vector, encryption);
            using PdfSecurity security = Open(store, password)!;
            Assert.AreEqual(access, security.Access);
            Assert.AreEqual(EncryptionVector.Text, Encoding.Latin1.GetString(store.GetEncodedData(store.Resolve(EncryptionVector.Object).AsStream()!).Span));
        }
    }

    [TestMethod]
    [DataRow("<< /Filter /Adobe.PubSec /SubFilter /adbe.pkcs7.s5 /V 4 >>")]
    [DataRow("<< /Filter /Unknown /V 1 /R 2 >>")]
    [DataRow("<< /V 1 /R 2 >>")]
    [DataRow("<< /Filter /Standard >>")]
    [DataRow("<< /Filter /Standard /V 3 /R 3 >>")]
    [DataRow("<< /Filter /Standard /V 5 /R 5 >>")]
    [DataRow("<< /Filter /Standard /V 5 /R 7 >>")]
    [DataRow("<< /Filter /Standard /V 2 /R 3 /Length 20 >>")]
    [DataRow("<< /Filter /Standard /V 1 /R 2 /O (short) /U (short) >>")]
    [DataRow("<< /Filter /Standard /V 5 /R 6 /O (short) /U (short) >>")]
    [DataRow("<< /Filter /Standard /V 4 /R 4 /StmF /Missing >>")]
    [DataRow("<< /Filter /Standard /V 4 /R 4 /CF << /A << /CFM /AESV3 >> >> /StmF /A >>")]
    [DataRow("42")]
    public void UnsupportedHandlers_AreRefusedWithPs3117(string encryption)
    {
        FeatureNotSupportedException exception = Assert.ThrowsExactly<FeatureNotSupportedException>(() => Open(Store(EncryptionVector.R2, encryption), "x"));

        Assert.AreEqual("PS3117", exception.Code.ToString());
        Assert.AreEqual("PS3117", _context.Sink.Diagnostics.Single().Code.ToString());
    }

    [TestMethod]
    public void ChangedPermissions_CountOnlyWhereBothEntriesPermit()
    {
        EncryptionVector vector = EncryptionVector.R6;
        string changed = vector.Dictionary.Replace("/P -3900", "/P -4", StringComparison.Ordinal);
        using PdfSecurity security = Open(Store(vector, changed), vector.UserPassword)!;

        Assert.AreEqual(EncryptionVector.Permissions, security.Permissions);
        Assert.AreEqual(1, _context.Count("PS3106"));
    }

    [TestMethod]
    public void UnsignedPermissions_AreTheSameBits()
    {
        EncryptionVector vector = EncryptionVector.R3;
        string unsigned = vector.Dictionary.Replace("/P -3900", "/P " + unchecked((uint)EncryptionVector.Permissions).ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
        using PdfSecurity security = Open(Store(vector, unsigned), vector.UserPassword)!;

        Assert.AreEqual(EncryptionVector.Permissions, security.Permissions);
    }

    [TestMethod]
    public void Dispose_ClearsTheFileKey()
    {
        EncryptionVector vector = EncryptionVector.R6;
        byte[] key = vector.KeyBytes;
        var decryptor = new ObjectDecryptor(key, vector.Filters(_context), true, _context.Guard, EncryptionVector.Direct);
        decryptor.Dispose();

        Assert.AreEqual(new string('0', 64), Convert.ToHexString(key));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => decryptor.DecryptStream(PdfDictionary.Empty, vector.CipherBytes, EncryptionVector.Object));
    }

    [TestMethod]
    public void NoEncryption_OpensWithoutAHandler()
    {
        PdfObjectStore store = Store(EncryptionVector.R2);

        Assert.IsNull(SecurityHandlerFactory.Open(store, null, null, PowerSharp.Security.SecretValue.FromChars("x"), new DiagnosticsReporter(_context.Sink)));
        Assert.AreEqual(0, _context.Sink.Count);
    }
}
