// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using PowerSharp.Import.Pdf.Security;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Filters;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Security;

/// <summary>Tests of <see cref="ObjectDecryptor"/> and <see cref="CryptFilterSet"/> (T31.05.03): each method, the exemptions, and damaged AES data.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-082")]
[Requirement("FR-IMP-083")]
[Requirement("FR-IMP-084")]
public sealed class ObjectDecryptorTests
{
    private const string Mixed =
        "<< /V 4 /CF << /A << /CFM /V2 >> /B << /CFM /AESV2 >> /C << /CFM /None >> /D << /CFM /Other >> >> /StmF /A /StrF /Identity /EFF /B >>";

    private readonly FilterTestContext _context = new();

    public static IEnumerable<object[]> Vectors => EncryptionVector.All.Select(static v => new object[] { v.Name });

    private ObjectDecryptor Decryptor(EncryptionVector vector, string? encryption = null, bool? encryptMetadata = null)
    {
        CryptFilterSet filters = encryption is null
            ? vector.Filters(_context)
            : CryptFilterSet.Read(_context.Dictionary(encryption), 4, EncryptionVector.Direct);
        return new ObjectDecryptor(vector.KeyBytes, filters, encryptMetadata ?? vector.EncryptMetadata, _context.Guard, EncryptionVector.Direct);
    }

    private string Stream(ObjectDecryptor decryptor, string dictionary, byte[] data)
    {
        return Encoding.Latin1.GetString(decryptor.DecryptStream(_context.Dictionary(dictionary), data, EncryptionVector.Object).Span);
    }

    [TestMethod]
    [DynamicData(nameof(Vectors))]
    public void EachMethod_DecryptsStringsAndStreams(string name)
    {
        EncryptionVector vector = EncryptionVector.All.Single(v => v.Name == name);
        using ObjectDecryptor decryptor = Decryptor(vector);

        PdfDictionary source = _context.Dictionary($"<< /A <{vector.Cipher}> /B [1 [<{vector.Cipher}>] /N] /C () /D << /E 2 >> >>");
        PdfDictionary result = decryptor.DecryptStrings(source, EncryptionVector.Object).AsDictionary()!;

        Assert.AreEqual(EncryptionVector.Text, Latin1(result.Get("A"u8)));
        Assert.AreEqual(EncryptionVector.Text, Latin1(result.Get("B"u8)!.AsArray()![1]!.AsArray()![0]));
        Assert.AreEqual(1L, result.Get("B"u8)!.AsArray()![0]!.AsInteger());
        Assert.AreEqual(string.Empty, Latin1(result.Get("C"u8)));
        Assert.AreSame(source.Get("D"u8), result.Get("D"u8), "An object without strings is not copied.");
        Assert.AreEqual(EncryptionVector.Text, Stream(decryptor, "<< >>", vector.CipherBytes));
        Assert.AreEqual(0, _context.Count("PS3106"));
    }

    [TestMethod]
    public void Identity_KeepsTheData()
    {
        EncryptionVector vector = EncryptionVector.R4;
        using ObjectDecryptor decryptor = Decryptor(vector, "<< /V 4 /StmF /Identity >>");
        PdfDictionary source = _context.Dictionary($"<< /A <{vector.Cipher}> >>");
        ReadOnlyMemory<byte> data = vector.CipherBytes;

        Assert.AreSame(source, decryptor.DecryptStrings(source, EncryptionVector.Object));
        Assert.IsTrue(data.Equals(decryptor.DecryptStream(source, data, EncryptionVector.Object)));
    }

    [TestMethod]
    public void CryptFilters_AreFoundByName()
    {
        var filters = CryptFilterSet.Read(_context.Dictionary(Mixed), 4, EncryptionVector.Direct);

        Assert.AreEqual(PdfCryptMethod.Rc4, filters.Streams);
        Assert.AreEqual(PdfCryptMethod.Identity, filters.Strings);
        Assert.AreEqual(PdfCryptMethod.AesV2, filters.EmbeddedFiles);
        Assert.IsTrue(filters.IsSupported);
        Assert.AreEqual(PdfCryptMethod.Identity, filters.Find(null));
        Assert.AreEqual(PdfCryptMethod.Identity, filters.Find(new PdfName("C"u8.ToArray())));
        Assert.AreEqual(PdfCryptMethod.Unsupported, filters.Find(new PdfName("D"u8.ToArray())));
        Assert.AreEqual(PdfCryptMethod.Unsupported, filters.Find(new PdfName("E"u8.ToArray())));

        // Without /EFF embedded files are like the other streams.
        var short4 = CryptFilterSet.Read(_context.Dictionary("<< /CF << /A << /CFM /V2 >> >> /StmF /A /StrF /X >>"), 4, EncryptionVector.Direct);
        Assert.AreEqual(PdfCryptMethod.Rc4, short4.EmbeddedFiles);
        Assert.IsFalse(short4.IsSupported);
    }

    [TestMethod]
    public void Streams_UseTheFilterThatAppliesToThem()
    {
        byte[] rc4 = EncryptionVector.R3.CipherBytes;
        byte[] aes = EncryptionVector.R4.CipherBytes;
        using ObjectDecryptor decryptor = Decryptor(EncryptionVector.R4, Mixed);

        Assert.AreEqual(EncryptionVector.Text, Stream(decryptor, "<< >>", rc4));
        Assert.AreEqual(EncryptionVector.Text, Stream(decryptor, "<< /Type /EmbeddedFile >>", aes));
        Assert.AreEqual(EncryptionVector.Text, Stream(decryptor, "<< /Filter [/Crypt] /DecodeParms [<< /Name /B >>] >>", aes));
        Assert.AreEqual("plain", Stream(decryptor, "<< /Filter /Crypt >>", "plain"u8.ToArray()));
        Assert.AreEqual("plain", Stream(decryptor, "<< /Filter [/Crypt /FlateDecode] /DecodeParms [<< /Name /Identity >> null] >>", "plain"u8.ToArray()));
        Assert.AreEqual(0, _context.Count("PS3106"));

        Assert.AreEqual(string.Empty, Stream(decryptor, "<< /Filter /Crypt /DecodeParms << /Name /Unknown >> >>", rc4));
        Assert.AreEqual(1, _context.Count("PS3106"));
    }

    [TestMethod]
    public void Metadata_IsReadAsItIsWhenItIsNotEncrypted()
    {
        const string Metadata = "<< /Type /Metadata /Subtype /XML >>";
        EncryptionVector vector = EncryptionVector.R4OpenMetadata;
        using ObjectDecryptor open = Decryptor(vector);
        using ObjectDecryptor closed = Decryptor(vector, encryptMetadata: true);

        Assert.AreEqual("<x/>", Stream(open, Metadata, "<x/>"u8.ToArray()));
        Assert.AreEqual(EncryptionVector.Text, Stream(open, "<< >>", vector.CipherBytes));
        Assert.AreEqual(EncryptionVector.Text, Stream(closed, Metadata, vector.CipherBytes));
    }

    [TestMethod]
    public void CrossReferenceStreamsAndSignatures_AreExempt()
    {
        EncryptionVector vector = EncryptionVector.R3;
        using ObjectDecryptor decryptor = Decryptor(vector);
        var xref = new PdfStream(_context.Dictionary($"<< /Type /XRef /ID [<{vector.Cipher}>] >>"), 0, 0);
        Assert.AreSame(xref, decryptor.DecryptStrings(xref, EncryptionVector.Object));
        Assert.AreEqual("data", Stream(decryptor, "<< /Type /XRef >>", "data"u8.ToArray()));

        foreach (string mark in (string[])["/ByteRange [0 1 2 3]", "/Type /Sig", "/Type /DocTimeStamp"])
        {
            PdfDictionary signature = decryptor.DecryptStrings(
                _context.Dictionary($"<< {mark} /Contents <{vector.Cipher}> /Reason <{vector.Cipher}> >>"), EncryptionVector.Object).AsDictionary()!;
            Assert.AreEqual(vector.Cipher, Convert.ToHexString(signature.Get("Contents"u8)!.AsString()!.Bytes));
            Assert.AreEqual(EncryptionVector.Text, Latin1(signature.Get("Reason"u8)));
        }

        // The text of an annotation has the same key.
        PdfObject note = decryptor.DecryptStrings(_context.Dictionary($"<< /Type /Annot /Contents <{vector.Cipher}> >>"), EncryptionVector.Object);
        Assert.AreEqual(EncryptionVector.Text, Latin1(note.AsDictionary()!.Get("Contents"u8)));
    }

    [TestMethod]
    public void BadPadding_KeepsTheData()
    {
        using ObjectDecryptor decryptor = Decryptor(EncryptionVector.R6);

        // The last byte of the initialization vector changes the last byte of the only block: five bytes 05 become 05 05 05 05 04.
        byte[] data = EncryptionVector.R6.CipherBytes;
        data[15] ^= 1;
        Assert.AreEqual(EncryptionVector.Text + "\u0005\u0005\u0005\u0005\u0004", Stream(decryptor, "<< >>", data));
        Assert.AreEqual(1, _context.Count("PS3106"));

        // Bytes after the last whole block are lost, and what decrypts is kept.
        Assert.AreEqual(EncryptionVector.Text + "\u0005\u0005\u0005\u0005\u0005", Stream(decryptor, "<< >>", [.. EncryptionVector.R6.CipherBytes, 1, 2, 3]));
        Assert.AreEqual(2, _context.Count("PS3106"));

        // No block after the initialization vector, or not even that.
        Assert.AreEqual(string.Empty, Stream(decryptor, "<< >>", new byte[16]));
        Assert.AreEqual(string.Empty, Stream(decryptor, "<< >>", new byte[5]));
        Assert.AreEqual(4, _context.Count("PS3106"));

        // An empty stream is empty.
        Assert.AreEqual(string.Empty, Stream(decryptor, "<< >>", []));
        Assert.AreEqual(4, _context.Count("PS3106"));
    }

    private static string Latin1(PdfObject? value)
    {
        PdfString? text = value?.AsString();
        Assert.IsNotNull(text, string.Create(CultureInfo.InvariantCulture, $"{value?.Kind} is not a string."));
        return Encoding.Latin1.GetString(text.Bytes);
    }
}
