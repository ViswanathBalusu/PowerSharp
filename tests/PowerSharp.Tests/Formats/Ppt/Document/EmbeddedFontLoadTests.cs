// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Security.Interop;
using D = PowerSharp.Tests.Formats.Ppt.Slides.PptDeck;

namespace PowerSharp.Tests.Formats.Ppt.Document;

/// <summary>
/// The embedded fonts of a loaded .ppt file (FR-PPT-043). The places of the fonts are in the decrypted document container when the file has a password, so
/// the bytes must not be taken from the stream of the file. The fonts are made-up bytes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-043")]
public sealed class EmbeddedFontLoadTests
{
    private const string Password = "test-password";

    private static readonly byte[] s_regular = [.. Enumerable.Range(0, 300).Select(static i => (byte)(i * 7))];
    private static readonly byte[] s_bold = [.. Enumerable.Range(0, 200).Select(static i => (byte)(i * 11 + 3))];

    private static byte[] Deck()
    {
        byte[] entity = new byte[68];
        _ = System.Text.Encoding.Unicode.GetBytes("Made Up Sans", entity);
        byte[] fonts = PptRecords.Container(
            0x07D5, 0, PptRecords.Atom(0x0FB7, entity), PptRecords.Atom(0x0FB8, s_regular), PptRecords.Atom(0x0FB8, s_bold, 1));
        var deck = new D();
        deck.DocumentRecords.Add(PptRecords.Container(0x03F2, 0, fonts));
        deck.AddSlide(256, D.SlideAtom(7, D.MasterId, 7), null, D.Drawing());
        return deck.ToFile();
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(40)]
    [DataRow(128)]
    public void Load_RegistersTheBytesOfTheFonts(int keyBits)
    {
        byte[] file = keyBits == 0 ? Deck() : Encrypt(Deck(), keyBits);

        using var password = SecretValue.FromChars(Password.AsSpan());
        using var presentation = Presentation.Load(file, new LoadOptions { Format = DocumentFormat.Ppt, Password = keyBits == 0 ? null : password });

        CollectionAssert.AreEqual(s_regular, Read(presentation, s_regular));
        CollectionAssert.AreEqual(s_bold, Read(presentation, s_bold));
    }

    private static byte[] Read(Presentation presentation, byte[] expected)
    {
        var id = BlobId.Compute(expected);
        Assert.IsTrue(presentation.Blobs.Contains(id), "The font is not in the blob store.");
        using Stream stream = presentation.Blobs.Get(id).OpenRead();
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static byte[] Encrypt(byte[] file, int keyBits)
    {
        using var blobs = new BlobStore();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null));
        return PptFixtureTranscoder.Encrypt(file, Password, keyBits, 7, scope, blobs);
    }
}
