// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

#pragma warning disable CA5351 // The tests derive the keys of the standard security handler with the platform MD5 (ISO 32000-2 section 7.6.4); MD5 is the algorithm under test, not a security control.

using System.Buffers;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using PowerSharp.Export.Pdf.Metadata;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Tests.Writer;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Testing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Export.Pdf.Tests.Security;

/// <summary>
/// Tests of the encryption hook in the writer core (T27.18.05): exports go through <see cref="PdfDocumentWriter"/> with each algorithm and
/// are read back with code of this test class that follows ISO 32000-2 section 7.6 on its own: Algorithm 2 for the file key, Algorithm 7 for
/// the owner password, Algorithm 1 for the object keys, RC4 and AES-CBC through the platform. Revision 6 recovers the file key with the
/// verified Algorithm 2.A of <see cref="StandardSecurityR6"/> (T27.18.03). The deterministic random source counts upwards from 0, so the
/// expected file identifier is the bytes 00 to 0F and, for revision 6 with an owner password, the file key is the bytes 10 to 2F.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed partial class PdfSecurityHandlerTests
{
    private const string UserPassword = "user-Pw-7";
    private const string OwnerPassword = "owner-Pw-9";
    private const string Title = "Secret board deck";
    private const string SequentialId = "000102030405060708090A0B0C0D0E0F";

    private static readonly PdfEncryptionAlgorithm[] s_algorithms =
    [
        PdfEncryptionAlgorithm.Rc4With40BitKey,
        PdfEncryptionAlgorithm.Rc4With128BitKey,
        PdfEncryptionAlgorithm.Aes128,
        PdfEncryptionAlgorithm.Aes256,
    ];

    // The padding string of Algorithm 2, step a (ISO 32000-2 section 7.6.4.3.2).
    private static readonly byte[] s_padding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    private static readonly int[] s_markedObjects = [3, 3, 3, 3, 3, 3, 5];

    public static IEnumerable<object[]> Algorithms => s_algorithms.Select(static a => new object[] { a });

    public static IEnumerable<object[]> AlgorithmsAndLayouts =>
        s_algorithms.SelectMany(static a => new[] { new object[] { a, false }, new object[] { a, true } });

    // ---- Helpers ---------------------------------------------------------------------------------------------------------------------

    // Counts upwards from 0 across every call, so the first 16 bytes (the file identifier) are 00 to 0F.
    private static PdfRandomFill Sequential()
    {
        byte next = 0;
        return destination =>
        {
            for (int index = 0; index < destination.Length; index++)
            {
                destination[index] = next++;
            }
        };
    }

    private static DisplayList Scene()
    {
        return ConformanceScenes.Load("fill-star-evenodd").List;
    }

    private static PdfDocumentWriterSettings Settings(
        PdfEncryptionAlgorithm algorithm,
        bool packed = false,
        PdfRandomFill? random = null,
        string? owner = OwnerPassword,
        string user = UserPassword,
        PdfPermissions permissions = PdfPermissions.All,
        bool encryptMetadata = true,
        int major = 1,
        int minor = 7,
        DiagnosticsReporter? reporter = null,
        XmpMetadata? xmp = null,
        bool accessibility = false)
    {
        return new PdfDocumentWriterSettings
        {
            MajorVersion = major,
            MinorVersion = minor,
            ObjectStreams = packed,
            Diagnostics = reporter,
            Language = "en-US",
            Information = new PdfInformation { Title = Title },
            Xmp = xmp ?? new XmpMetadata(),
            Encryption = new PdfEncryptionSettings
            {
                Algorithm = algorithm,
                UserPassword = user,
                OwnerPassword = owner,
                Permissions = permissions,
                EncryptMetadata = encryptMetadata,
                Random = random ?? Sequential(),
                AccessibilityProfile = accessibility,
            },
        };
    }

    private static byte[] Export(PdfDocumentWriterSettings settings)
    {
        return ExportedPdf.Export([Scene()], settings);
    }

    private static string Latin1(byte[] file)
    {
        return Encoding.Latin1.GetString(file);
    }

    private static byte[] Inflate(byte[] data)
    {
        using MemoryStream source = new(data);
        using ZLibStream inflate = new(source, CompressionMode.Decompress);
        using MemoryStream result = new();
        inflate.CopyTo(result);
        return result.ToArray();
    }

    private static string DictionaryOf(byte[] file, int objectNumber)
    {
        return ExportedPdf.ObjectBody(file, objectNumber);
    }

    private static int EncryptObjectNumber(byte[] file)
    {
        MatchCollection matches = EncryptReference().Matches(Latin1(file));
        Assert.IsNotEmpty(matches, "The trailer has no /Encrypt.");
        return int.Parse(matches[^1].Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private static string HexOf(string dictionary, string key)
    {
        Match match = Regex.Match(dictionary, "/" + key + "<([0-9A-F]*)>", RegexOptions.CultureInvariant);
        Assert.IsTrue(match.Success, "/" + key + " is missing from " + dictionary);
        return match.Groups[1].Value;
    }

    private static int IntegerOf(string dictionary, string key)
    {
        Match match = Regex.Match(dictionary, "/" + key + @" (-?\d+)", RegexOptions.CultureInvariant);
        Assert.IsTrue(match.Success, "/" + key + " is missing from " + dictionary);
        return int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
    }

    private sealed record RawStream(int Number, string Dictionary, byte[] Data);

    // Every top-level stream with the data as written, without any decoding, and with /Length checked against the bytes before endstream.
    private static List<RawStream> RawStreams(byte[] file)
    {
        string text = Latin1(file);
        List<RawStream> streams = [];
        foreach (Match match in StreamHeader().Matches(text))
        {
            string dictionary = match.Groups[2].Value;
            int length = int.Parse(LengthEntry().Match(dictionary).Groups[1].Value, CultureInfo.InvariantCulture);
            int start = match.Index + match.Length;
            Assert.AreEqual("\nendstream\nendobj\n", text.Substring(start + length, 18), "/Length of object " + match.Groups[1].Value + " is not the exact size of its data.");
            streams.Add(new RawStream(int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture), dictionary, file[start..(start + length)]));
        }

        return streams;
    }

    private static RawStream ContentStream(byte[] file)
    {
        return RawStreams(file).Single(static s => !s.Dictionary.Contains("/Type", StringComparison.Ordinal));
    }

    private static RawStream MetadataStream(byte[] file)
    {
        return RawStreams(file).Single(static s => s.Dictionary.Contains("/Type/Metadata", StringComparison.Ordinal));
    }

    // RC4 as RFC 6229 describes it, written again here so that the test does not use the cipher of the code under test.
    private static byte[] Rc4(byte[] key, byte[] data)
    {
        byte[] s = new byte[256];
        for (int i = 0; i < 256; i++)
        {
            s[i] = (byte)i;
        }

        int j = 0;
        for (int i = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }

        byte[] output = new byte[data.Length];
        int a = 0;
        int b = 0;
        for (int n = 0; n < data.Length; n++)
        {
            a = (a + 1) & 0xFF;
            b = (b + s[a]) & 0xFF;
            (s[a], s[b]) = (s[b], s[a]);
            output[n] = (byte)(data[n] ^ s[(s[a] + s[b]) & 0xFF]);
        }

        return output;
    }

    private static byte[] Pad(string password)
    {
        byte[] bytes = Encoding.Latin1.GetBytes(password);
        byte[] padded = new byte[32];
        int count = Math.Min(bytes.Length, 32);
        Array.Copy(bytes, padded, count);
        Array.Copy(s_padding, 0, padded, count, 32 - count);
        return padded;
    }

    /// <summary>Opens an encrypted file with a password, the way a viewer does, and decrypts strings and streams by object number.</summary>
    private sealed class Reader
    {
        private readonly int _revision;
        private readonly byte[] _fileKey;

        public Reader(byte[] file, string password, bool owner)
        {
            string dictionary = DictionaryOf(file, EncryptObjectNumber(file));
            _revision = IntegerOf(dictionary, "R");
            if (_revision == 6)
            {
                byte[] passwordBytes = Encoding.UTF8.GetBytes(password);
                byte[]? key = owner
                    ? StandardSecurityR6.TryRecoverFileKeyWithOwnerPassword(passwordBytes, Convert.FromHexString(HexOf(dictionary, "O")), Convert.FromHexString(HexOf(dictionary, "OE")), Convert.FromHexString(HexOf(dictionary, "U")))
                    : StandardSecurityR6.TryRecoverFileKeyWithUserPassword(passwordBytes, Convert.FromHexString(HexOf(dictionary, "U")), Convert.FromHexString(HexOf(dictionary, "UE")));
                Assert.IsNotNull(key, "The password does not open the revision 6 file.");
                _fileKey = key;
                return;
            }

            byte[] o = Convert.FromHexString(HexOf(dictionary, "O"));
            int keyBytes = IntegerOf(dictionary, "Length") / 8;
            byte[] paddedUser = owner ? UserPasswordFromOwner(password, o, keyBytes) : Pad(password);
            byte[] id = Convert.FromHexString(ExportedPdf.FileIds(file).First);
            bool encryptMetadata = !dictionary.Contains("/EncryptMetadata false", StringComparison.Ordinal);

            // Algorithm 2.
            List<byte> input = [.. paddedUser, .. o];
            int p = IntegerOf(dictionary, "P");
            input.AddRange([(byte)p, (byte)(p >> 8), (byte)(p >> 16), (byte)(p >> 24)]);
            input.AddRange(id);
            if (_revision >= 4 && !encryptMetadata)
            {
                input.AddRange([0xFF, 0xFF, 0xFF, 0xFF]);
            }

            byte[] digest = MD5.HashData([.. input]);
            if (_revision >= 3)
            {
                for (int round = 0; round < 50; round++)
                {
                    digest = MD5.HashData(digest.AsSpan(0, keyBytes));
                }
            }

            _fileKey = digest[..keyBytes];
        }

        public byte[] Decrypt(int objectNumber, byte[] data)
        {
            if (_revision == 6)
            {
                return AesDecrypt(_fileKey, data);
            }

            bool aes = _revision == 4;
            List<byte> input = [.. _fileKey, (byte)objectNumber, (byte)(objectNumber >> 8), (byte)(objectNumber >> 16), 0, 0];
            if (aes)
            {
                input.AddRange("sAlT"u8.ToArray());
            }

            byte[] key = MD5.HashData([.. input])[..Math.Min(_fileKey.Length + 5, 16)];
            return aes ? AesDecrypt(key, data) : Rc4(key, data);
        }

        public string DecryptHexString(int objectNumber, string hex)
        {
            return Encoding.Latin1.GetString(Decrypt(objectNumber, Convert.FromHexString(hex)));
        }

        // Algorithm 7: the user password is the /O entry decrypted with a key from the owner password.
        private byte[] UserPasswordFromOwner(string owner, byte[] o, int keyBytes)
        {
            byte[] digest = MD5.HashData(Pad(owner));
            if (_revision >= 3)
            {
                for (int round = 0; round < 50; round++)
                {
                    digest = MD5.HashData(digest);
                }
            }

            byte[] key = digest[..keyBytes];
            if (_revision == 2)
            {
                return Rc4(key, o);
            }

            byte[] data = o;
            for (int round = 19; round >= 0; round--)
            {
                data = Rc4([.. key.Select(b => (byte)(b ^ round))], data);
            }

            return data;
        }

        private static byte[] AesDecrypt(byte[] key, byte[] data)
        {
            Assert.IsGreaterThanOrEqualTo(32, data.Length, "AES data has an initialization vector and at least one block.");
            Assert.AreEqual(0, data.Length % 16, "AES data is a whole number of blocks.");
            using var aes = Aes.Create();
            aes.Key = key;
            return aes.DecryptCbc(data.AsSpan(16), data.AsSpan(0, 16), PaddingMode.PKCS7);
        }
    }

    private static string DecodedContent(byte[] file, Reader reader)
    {
        RawStream content = ContentStream(file);
        return Encoding.ASCII.GetString(Inflate(reader.Decrypt(content.Number, content.Data)));
    }

    private static string ExpectedContent(PdfDocumentWriterSettings settings)
    {
        byte[] plain = Export(settings with { Encryption = null });
        return ExportedPdf.ContentStreams(plain).Single();
    }

    // ---- Encryption dictionary (SR-PDF-009, FR-PDF-360) -------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-009")]
    [Requirement("FR-PDF-375")]
    [DynamicData(nameof(Algorithms))]
    public void EncryptionDictionary_IsTheFirstObjectAfterTheHeaderAndCarriesTheStandardEntries(PdfEncryptionAlgorithm algorithm)
    {
        byte[] file = Export(Settings(algorithm));
        string text = Latin1(file);

        Assert.StartsWith("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n3 0 obj\n<<", text, "Object 3, the encryption dictionary, follows the header (section 6.2, step 3).");
        Assert.AreEqual(3, EncryptObjectNumber(file));
        string dictionary = DictionaryOf(file, 3);
        string expected = algorithm switch
        {
            PdfEncryptionAlgorithm.Rc4With40BitKey => "^<</Filter/Standard/V 1/R 2/Length 40/O<[0-9A-F]{64}>/U<[0-9A-F]{64}>/P -4>>$",
            PdfEncryptionAlgorithm.Rc4With128BitKey => "^<</Filter/Standard/V 2/R 3/Length 128/O<[0-9A-F]{64}>/U<[0-9A-F]{64}>/P -4>>$",
            PdfEncryptionAlgorithm.Aes128 => "^<</Filter/Standard/V 4/R 4/Length 128/CF<</StdCF<</CFM/AESV2/Length 16>>>>/StmF/StdCF/StrF/StdCF/O<[0-9A-F]{64}>/U<[0-9A-F]{64}>/P -4>>$",
            _ => "^<</Filter/Standard/V 5/R 6/Length 256/CF<</StdCF<</CFM/AESV3/Length 32>>>>/StmF/StdCF/StrF/StdCF/O<[0-9A-F]{96}>/OE<[0-9A-F]{64}>/U<[0-9A-F]{96}>/UE<[0-9A-F]{64}>/P -4/Perms<[0-9A-F]{32}>>>$",
        };
        Assert.IsTrue(Regex.IsMatch(dictionary, expected, RegexOptions.CultureInvariant), dictionary);
        Assert.DoesNotContain("EncryptMetadata", dictionary, "/EncryptMetadata is written only when it is false.");
    }

    [TestMethod]
    [Requirement("FR-PDF-029")]
    [Requirement("FR-PDF-371")]
    [Requirement("FR-PDF-375")]
    [DynamicData(nameof(AlgorithmsAndLayouts))]
    public void FileId_IsFixedBeforeTheFirstObjectAndStaysReadable(PdfEncryptionAlgorithm algorithm, bool packed)
    {
        byte[] file = Export(Settings(algorithm, packed));

        (string first, string second) = ExportedPdf.FileIds(file);
        Assert.AreEqual(SequentialId, first, "The identifier is the first 16 bytes of the random source.");
        Assert.AreEqual(first, second);
        Assert.AreEqual(3, EncryptObjectNumber(file));
        if (packed)
        {
            var xref = DecodedXrefStream.Read(file);
            Assert.Contains("/Encrypt 3 0 R", xref.Dictionary);
            Assert.AreEqual(1, xref.Entries[3].Type, "The encryption dictionary is a top-level object, never packed (FR-PDF-027).");
        }
        else
        {
            Assert.Contains("/Encrypt 3 0 R", Latin1(file)[(int)ExportedPdf.StartXref(file)..]);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-375")]
    public void FileId_OfADocumentIdIsTheMd5OfItsText()
    {
        Guid id = new("4f1c0a3e-9d52-4b7e-8a61-2c3d4e5f6a7b");
        XmpMetadata xmp = new() { DocumentId = id };

        byte[] file = Export(Settings(PdfEncryptionAlgorithm.Aes256, xmp: xmp));

        Assert.AreEqual(Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes("4f1c0a3e-9d52-4b7e-8a61-2c3d4e5f6a7b"))), ExportedPdf.FileIds(file).First);
    }

    // ---- Strings and streams (FR-PDF-370, FR-PDF-374) ---------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-370")]
    [Requirement("FR-PDF-374")]
    [Requirement("FR-PDF-023")]
    [DynamicData(nameof(AlgorithmsAndLayouts))]
    public void Streams_AreCompressedThenEncryptedAndOpenWithBothPasswords(PdfEncryptionAlgorithm algorithm, bool packed)
    {
        PdfDocumentWriterSettings settings = Settings(algorithm, packed);
        byte[] file = Export(settings);
        string expected = ExpectedContent(settings);

        Assert.AreEqual(expected, DecodedContent(file, new Reader(file, UserPassword, owner: false)));
        Assert.AreEqual(expected, DecodedContent(file, new Reader(file, OwnerPassword, owner: true)));

        // /Length is the size of the ciphertext (checked for every stream by RawStreams): the Flate data alone for RC4, a vector, the data and padding for AES.
        int flateLength = RawStreams(Export(settings with { Encryption = null })).Single(static s => !s.Dictionary.Contains("/Type", StringComparison.Ordinal)).Data.Length;
        int encryptedLength = ContentStream(file).Data.Length;
        Assert.AreEqual(algorithm is PdfEncryptionAlgorithm.Aes128 or PdfEncryptionAlgorithm.Aes256 ? 16 + (((flateLength / 16) + 1) * 16) : flateLength, encryptedLength);
    }

    [TestMethod]
    [Requirement("FR-PDF-370")]
    [DynamicData(nameof(Algorithms))]
    public void Strings_OfATopLevelObjectAreHexStringsOfTheCiphertext(PdfEncryptionAlgorithm algorithm)
    {
        byte[] file = Export(Settings(algorithm));
        Reader reader = new(file, UserPassword, owner: false);

        int info = int.Parse(InfoReference().Match(Latin1(file)).Groups[1].Value, CultureInfo.InvariantCulture);
        string infoBody = DictionaryOf(file, info);
        Assert.AreEqual(Title, reader.DecryptHexString(info, HexOf(infoBody, "Title")));
        Assert.DoesNotContain("(" + Title + ")", Latin1(file), "The title is not written in the clear.");

        string catalog = DictionaryOf(file, 1);
        Assert.AreEqual("en-US", reader.DecryptHexString(1, HexOf(catalog, "Lang")));
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    [Requirement("FR-PDF-376")]
    [DynamicData(nameof(Algorithms))]
    public void ObjectStream_IsEncryptedAsAWholeAndItsObjectsAreNot(PdfEncryptionAlgorithm algorithm)
    {
        byte[] file = Export(Settings(algorithm, packed: true, minor: 7));
        Reader reader = new(file, UserPassword, owner: false);

        RawStream objectStream = RawStreams(file).Single(static s => s.Dictionary.Contains("/Type/ObjStm", StringComparison.Ordinal));
        byte[] decrypted = reader.Decrypt(objectStream.Number, objectStream.Data);
        Assert.AreEqual((byte)0x78, decrypted[0], "The decrypted object stream starts with a zlib header.");
        string packed = Encoding.Latin1.GetString(Inflate(decrypted));
        Assert.Contains("/Title(" + Title + ")", packed, "The information dictionary inside the object stream keeps its strings as they are.");
        Assert.Contains("/Lang(en-US)", packed);
        Assert.DoesNotContain("/Encrypt", packed);

        // The cross-reference stream is read without a key: Read inflates it as it is.
        var xref = DecodedXrefStream.Read(file);
        Assert.DoesNotContain("/Filter[/Crypt]", xref.Dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-376")]
    public void Encryption_DoesNotDisableObjectStreamsAndAes128RaisesPdf14ToTheVersionThatHasThem()
    {
        byte[] file = Export(Settings(PdfEncryptionAlgorithm.Aes128, packed: true, minor: 4));

        Assert.StartsWith("%PDF-1.6\n", Latin1(file));
        Assert.IsTrue(RawStreams(file).Any(static s => s.Dictionary.Contains("/Type/ObjStm", StringComparison.Ordinal)));
        Assert.IsTrue(RawStreams(file).Any(static s => s.Dictionary.Contains("/Type/XRef", StringComparison.Ordinal)));
    }

    // ---- Metadata (FR-PDF-371, FR-PDF-372) ---------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-371")]
    [DataRow(PdfEncryptionAlgorithm.Aes128)]
    [DataRow(PdfEncryptionAlgorithm.Aes256)]
    public void Metadata_WithEncryptMetadataFalse_UsesTheIdentityCryptFilterAndStaysInTheClear(PdfEncryptionAlgorithm algorithm)
    {
        byte[] file = Export(Settings(algorithm, encryptMetadata: false));
        Reader reader = new(file, UserPassword, owner: false);

        RawStream metadata = MetadataStream(file);
        Assert.Contains("/Filter[/Crypt]", metadata.Dictionary);
        Assert.Contains("/DecodeParms[<</Type/CryptFilterDecodeParms/Name/Identity>>]", metadata.Dictionary);
        Assert.StartsWith("<?xpacket", Encoding.UTF8.GetString(metadata.Data));
        Assert.Contains("/EncryptMetadata false", DictionaryOf(file, 3));

        // Everything else is still encrypted, and the key of a revision 4 file takes the 0xFFFFFFFF suffix into account (the reader does).
        Assert.AreEqual(ExpectedContent(Settings(algorithm, encryptMetadata: false)), DecodedContent(file, reader));
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    [DynamicData(nameof(Algorithms))]
    public void Metadata_WithEncryptMetadataTrue_IsEncryptedLikeAnyStream(PdfEncryptionAlgorithm algorithm)
    {
        byte[] file = Export(Settings(algorithm));
        Reader reader = new(file, UserPassword, owner: false);

        RawStream metadata = MetadataStream(file);
        Assert.DoesNotContain("Crypt", metadata.Dictionary);
        Assert.IsFalse(Encoding.UTF8.GetString(metadata.Data).StartsWith("<?xpacket", StringComparison.Ordinal));
        Assert.StartsWith("<?xpacket", Encoding.UTF8.GetString(reader.Decrypt(metadata.Number, metadata.Data)));
    }

    [TestMethod]
    [Requirement("FR-PDF-372")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With40BitKey)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey)]
    public void Metadata_WithEncryptMetadataFalseAndRc4_IsIgnoredWithPs2702(PdfEncryptionAlgorithm algorithm)
    {
        CollectingDiagnosticsSink sink = new();
        byte[] file = Export(Settings(algorithm, encryptMetadata: false, reporter: new DiagnosticsReporter(sink)));
        Reader reader = new(file, UserPassword, owner: false);

        Diagnostic adjustment = sink.Diagnostics.Single(static d => d.Code.ToString() == "PS2702");
        Assert.IsTrue(adjustment.Arguments.Any(static a => a.Key == "setting" && a.Value == "EncryptMetadata"));
        RawStream metadata = MetadataStream(file);
        Assert.DoesNotContain("Crypt", metadata.Dictionary);
        Assert.StartsWith("<?xpacket", Encoding.UTF8.GetString(reader.Decrypt(metadata.Number, metadata.Data)));
        Assert.DoesNotContain("EncryptMetadata", DictionaryOf(file, 3));
    }

    // ---- Version (FR-PDF-361, FR-PDF-362) ---------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-361")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With40BitKey, 4, "1.4", false, false)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey, 4, "1.4", false, false)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey, 7, "1.7", false, false)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, 4, "1.6", true, false)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, 5, "1.6", true, false)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, 6, "1.6", false, false)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, 7, "1.7", false, false)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, 4, "1.7", true, true)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, 6, "1.7", true, true)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, 7, "1.7", false, true)]
    public void Version_IsRaisedToWhatTheAlgorithmNeedsWithPs2702AndAnExtensionForAes256(PdfEncryptionAlgorithm algorithm, int minor, string expectedVersion, bool raised, bool extension)
    {
        CollectingDiagnosticsSink sink = new();
        byte[] file = Export(Settings(algorithm, minor: minor, reporter: new DiagnosticsReporter(sink)));

        Assert.StartsWith("%PDF-" + expectedVersion + "\n", Latin1(file));
        Assert.AreEqual(raised ? 1 : 0, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2702" && d.Arguments.Any(static a => a.Key == "setting" && a.Value == "Version")));
        string catalog = DictionaryOf(file, 1);
        Assert.AreEqual(extension, catalog.Contains("/Extensions<</ADBE<</BaseVersion/1.7/ExtensionLevel 8>>>>", StringComparison.Ordinal), catalog);
        Assert.AreEqual(extension, catalog.Contains("/Extensions", StringComparison.Ordinal), catalog);
    }

    [TestMethod]
    [Requirement("FR-PDF-361")]
    [Requirement("FR-PDF-362")]
    public void Aes256_WithPdf20_NeedsNoExtensionAndOpens()
    {
        CollectingDiagnosticsSink sink = new();
        byte[] file = Export(Settings(PdfEncryptionAlgorithm.Aes256, major: 2, minor: 0, reporter: new DiagnosticsReporter(sink)));

        Assert.StartsWith("%PDF-2.0\n", Latin1(file));
        Assert.DoesNotContain("/Extensions", DictionaryOf(file, 1));
        Assert.IsEmpty(sink.Diagnostics.Where(static d => d.Code.ToString() == "PS2702"));
        Assert.AreEqual(ExpectedContent(Settings(PdfEncryptionAlgorithm.Aes256, major: 2, minor: 0)), DecodedContent(file, new Reader(file, UserPassword, owner: false)));
    }

    [TestMethod]
    [Requirement("FR-PDF-362")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With40BitKey)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey)]
    [DataRow(PdfEncryptionAlgorithm.Aes128)]
    public void Pdf20_WithAnAlgorithmOtherThanAes256_FailsWithPs2701BeforeAnyByteIsWritten(PdfEncryptionAlgorithm algorithm)
    {
        CollectingDiagnosticsSink sink = new();
        using MemoryStream output = new();

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => ExportedPdf.Export([Scene()], Settings(algorithm, major: 2, minor: 0, reporter: new DiagnosticsReporter(sink)), output));

        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.AreEqual(0, output.Length);
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2701"));
    }

    [TestMethod]
    [Requirement("FR-PDF-290")]
    public void PdfA_WithEncryption_FailsWithPs2701BeforeAnyByteIsWritten()
    {
        XmpMetadata xmp = new() { Identification = new XmpIdentification { PdfAPart = 2, PdfAConformance = "B" } };
        using MemoryStream output = new();

        PdfExportException exception = Assert.ThrowsExactly<PdfExportException>(
            () => ExportedPdf.Export([Scene()], Settings(PdfEncryptionAlgorithm.Aes256, xmp: xmp), output));

        Assert.AreEqual("PS2701", exception.Code.ToString());
        Assert.AreEqual(0, output.Length);
    }

    // ---- Permissions (SR-PDF-110, FR-PDF-367, FR-PDF-369) ------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("SR-PDF-110")]
    [Requirement("FR-PDF-367")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With40BitKey, -44)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey, -3884)]
    [DataRow(PdfEncryptionAlgorithm.Aes128, -3884)]
    [DataRow(PdfEncryptionAlgorithm.Aes256, -3884)]
    public void Permissions_PrintAndCopy_AreTheBitsOfTheSpecInTheDictionary(PdfEncryptionAlgorithm algorithm, int expected)
    {
        // Bits 3 and 5 (Print 4, Copy 16): 0xFFFFF0C0 | 0x14 = 0xFFFFF0D4 = -3884; revision 2: 0xFFFFFFC0 | 0x14 = 0xFFFFFFD4 = -44.
        byte[] file = Export(Settings(algorithm, permissions: PdfPermissions.Print | PdfPermissions.Copy));

        Assert.AreEqual(expected, IntegerOf(DictionaryOf(file, 3), "P"));
    }

    [TestMethod]
    [Requirement("SR-PDF-110")]
    public void Perms_OfRevision6_HoldsTheBitsAndTheMetadataFlagUnderTheFileKey()
    {
        byte[] file = Export(Settings(PdfEncryptionAlgorithm.Aes256, permissions: PdfPermissions.Print | PdfPermissions.Copy, encryptMetadata: false));
        string dictionary = DictionaryOf(file, 3);

        // With the counting source: bytes 00 to 0F are the identifier, 10 to 2F the file key.
        byte[] fileKey = [.. Enumerable.Range(16, 32).Select(static i => (byte)i)];
        using var aes = Aes.Create();
        aes.Key = fileKey;
        byte[] perms = aes.DecryptEcb(Convert.FromHexString(HexOf(dictionary, "Perms")), PaddingMode.None);

        Assert.AreEqual(-3884, IntegerOf(dictionary, "P"));
        CollectionAssert.AreEqual(new byte[] { 0xD4, 0xF0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, (byte)'F', (byte)'a', (byte)'d', (byte)'b' }, perms[..12]);
        Assert.Contains("/EncryptMetadata false", dictionary);
    }

    [TestMethod]
    [Requirement("FR-PDF-369")]
    [Requirement("FR-PDF-367")]
    public void AccessibilityProfile_ForcesExtractForAccessibilityWithPs2702()
    {
        // None plus bit 10 (512): 0xFFFFF0C0 | 0x200 = 0xFFFFF2C0 = -3392.
        CollectingDiagnosticsSink sink = new();
        byte[] explicitProfile = Export(Settings(PdfEncryptionAlgorithm.Aes256, permissions: PdfPermissions.None, accessibility: true, reporter: new DiagnosticsReporter(sink)));
        Assert.AreEqual(-3392, IntegerOf(DictionaryOf(explicitProfile, 3), "P"));
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2702"));

        XmpMetadata pdfUa = new() { Identification = new XmpIdentification { PdfUaPart = 1 } };
        byte[] fromXmp = Export(Settings(PdfEncryptionAlgorithm.Aes256, permissions: PdfPermissions.None, xmp: pdfUa));
        Assert.AreEqual(-3392, IntegerOf(DictionaryOf(fromXmp, 3), "P"));

        byte[] without = Export(Settings(PdfEncryptionAlgorithm.Aes256, permissions: PdfPermissions.None));
        Assert.AreEqual(-3904, IntegerOf(DictionaryOf(without, 3), "P"));
    }

    // ---- Determinism and randomness (FR-PDF-379) ---------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-379")]
    [DynamicData(nameof(AlgorithmsAndLayouts))]
    public void Output_WithADeterministicRandomSource_IsByteIdentical(PdfEncryptionAlgorithm algorithm, bool packed)
    {
        byte[] first = Export(Settings(algorithm, packed));
        byte[] second = Export(Settings(algorithm, packed));

        CollectionAssert.AreEqual(first, second);
    }

    [TestMethod]
    [Requirement("FR-PDF-379")]
    public void Output_WithoutARandomSource_UsesTheSystemGeneratorAndDiffersBetweenRuns()
    {
        PdfDocumentWriterSettings settings = Settings(PdfEncryptionAlgorithm.Aes256) with { Encryption = new PdfEncryptionSettings { UserPassword = UserPassword, OwnerPassword = OwnerPassword } };

        byte[] first = Export(settings);
        byte[] second = Export(settings);

        CollectionAssert.AreNotEqual(first, second);
        Assert.AreEqual(DecodedContent(first, new Reader(first, UserPassword, owner: false)), DecodedContent(second, new Reader(second, UserPassword, owner: false)));
    }

    [TestMethod]
    [Requirement("FR-PDF-366")]
    [Requirement("FR-PDF-379")]
    public void OwnerPassword_WhenNull_IsGeneratedFromTheRandomSourceAfterTheIdentifier()
    {
        // Bytes 00 to 0F are the identifier and 10 to 2F the owner password (base64url of those 32 bytes), so the file key is 30 to 4F.
        byte[] file = Export(Settings(PdfEncryptionAlgorithm.Aes256, owner: null));
        string dictionary = DictionaryOf(file, 3);
        byte[] ownerPassword = Encoding.UTF8.GetBytes(Convert.ToBase64String([.. Enumerable.Range(16, 32).Select(static i => (byte)i)]).Replace('+', '-').Replace('/', '_').TrimEnd('='));

        byte[]? key = StandardSecurityR6.TryRecoverFileKeyWithOwnerPassword(ownerPassword, Convert.FromHexString(HexOf(dictionary, "O")), Convert.FromHexString(HexOf(dictionary, "OE")), Convert.FromHexString(HexOf(dictionary, "U")));

        CollectionAssert.AreEqual(Enumerable.Range(48, 32).Select(static i => (byte)i).ToArray(), key);
    }

    [TestMethod]
    [Requirement("FR-PDF-038")]
    [Requirement("FR-PDF-379")]
    public void Output_ToANonSeekableStream_IsTheSameAsToAMemoryStream()
    {
        PdfDocumentWriterSettings settings = Settings(PdfEncryptionAlgorithm.Aes256, packed: true);
        byte[] expected = Export(settings);
        using MemoryStream memory = new();
        using NonSeekableStream pipe = new(memory);

        ExportedPdf.Export([Scene()], Settings(PdfEncryptionAlgorithm.Aes256, packed: true), pipe);

        CollectionAssert.AreEqual(expected, memory.ToArray());
    }

    [TestMethod]
    [Requirement("FR-PDF-375")]
    [Requirement("FR-PDF-279")]
    public void XmpInstanceId_OfAnEncryptedFile_IsDerivedFromTheFileIdentifier()
    {
        byte[] file = Export(Settings(PdfEncryptionAlgorithm.Aes256, xmp: new XmpMetadata()) with { DeriveXmpIdentifiers = true });
        Reader reader = new(file, UserPassword, owner: false);
        RawStream metadata = MetadataStream(file);

        string packet = Encoding.UTF8.GetString(reader.Decrypt(metadata.Number, metadata.Data));

        Guid expected = XmpIdentifiers.InstanceId(Convert.FromHexString(SequentialId));
        Assert.Contains(expected.ToString("D"), packet);
    }

    // ---- Platform check and passwords (FR-PDF-373, FR-PDF-377) -------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-373")]
    [DataRow(PdfEncryptionAlgorithm.Aes128)]
    [DataRow(PdfEncryptionAlgorithm.Aes256)]
    public void Create_OnAPlatformWithoutAes_FailsWithPs2735(PdfEncryptionAlgorithm algorithm)
    {
        CollectingDiagnosticsSink sink = new();
        PdfEncryptionSettings settings = new() { Algorithm = algorithm, UserPassword = UserPassword, OwnerPassword = OwnerPassword, Random = Sequential() };

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(
            () => PdfSecurityHandler.Create(settings, null, new DiagnosticsReporter(sink), static () => throw new PlatformNotSupportedException("no AES here")));

        Assert.AreEqual("PS2735", exception.Code.ToString());
        Assert.AreEqual(1, sink.Diagnostics.Count(static d => d.Code.ToString() == "PS2735"));
    }

    [TestMethod]
    [Requirement("FR-PDF-373")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With40BitKey)]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey)]
    public void Create_ForRc4_NeedsNoAesAndWorksWithTheManagedCiphers(PdfEncryptionAlgorithm algorithm)
    {
        PdfEncryptionSettings settings = new() { Algorithm = algorithm, UserPassword = UserPassword, OwnerPassword = OwnerPassword, Random = Sequential() };

        using var handler = PdfSecurityHandler.Create(settings, null, null, static () => throw new PlatformNotSupportedException("no AES here"));

        Assert.AreEqual(algorithm == PdfEncryptionAlgorithm.Rc4With40BitKey ? 2 : 3, handler.Revision);
    }

    [TestMethod]
    [Requirement("FR-PDF-377")]
    [Requirement("SR-PDF-009")]
    [DynamicData(nameof(AlgorithmsAndLayouts))]
    public void Passwords_NeverReachDiagnosticsExceptionsResultsOrTheFile(PdfEncryptionAlgorithm algorithm, bool packed)
    {
        // The same text for both passwords raises PS2732 as well; RC4 raises PS2736 and PS2733, an accessibility profile PS2702.
        string[] secrets = ["Zq9-secretUSER", "Zq9-secretUSER"];
        CollectingDiagnosticsSink sink = new();
        DiagnosticsReporter reporter = new(sink);
        PdfDocumentWriterSettings settings = Settings(algorithm, packed, owner: secrets[1], user: secrets[0], permissions: PdfPermissions.All, accessibility: true, reporter: reporter);

        byte[] file = Export(settings);
        _ = reporter.Complete();

        Assert.IsNotEmpty(sink.Diagnostics);
        foreach (Diagnostic diagnostic in sink.Diagnostics)
        {
            string text = diagnostic.Message + " " + string.Join(' ', diagnostic.Arguments.Select(static a => a.Key + "=" + a.Value)) + " " + diagnostic;
            Assert.DoesNotContain("secretUSER", text, diagnostic.Code + " shows a password.");
        }

        string raw = Latin1(file);
        Assert.DoesNotContain("secretUSER", raw);
        Assert.DoesNotContain("Zq9", Encoding.BigEndianUnicode.GetString(file));
        Assert.DoesNotContain("secretUSER", settings.ToString());
        Assert.DoesNotContain("secretUSER", settings.Encryption!.ToString());
        using var handler = PdfSecurityHandler.Create(settings.Encryption!, null, null);
        Assert.DoesNotContain("secretUSER", handler.ToString());
    }

    [TestMethod]
    [Requirement("FR-PDF-377")]
    [Requirement("FR-PDF-365")]
    [DataRow(PdfEncryptionAlgorithm.Rc4With128BitKey, "zzq-\u4E2D\u6587-zzq")]
    [DataRow(PdfEncryptionAlgorithm.Aes256, "zzq-\u0007-zzq")]
    public void Password_WithACharacterTheAlgorithmCannotEncode_FailsWithPs2731WithoutShowingIt(PdfEncryptionAlgorithm algorithm, string password)
    {
        CollectingDiagnosticsSink sink = new();
        using MemoryStream output = new();

        PowerSharpException exception = Assert.ThrowsExactly<PowerSharpException>(
            () => ExportedPdf.Export([Scene()], Settings(algorithm, user: password, reporter: new DiagnosticsReporter(sink)), output));

        Assert.AreEqual("PS2731", exception.Code.ToString());
        Assert.AreEqual(0, output.Length, "Nothing is written before the passwords are accepted.");
        Assert.DoesNotContain("zzq", exception.Message);
        Assert.DoesNotContain("zzq", exception.ToString());
        Assert.IsTrue(sink.Diagnostics.All(static d => !d.Message.Contains("zzq", StringComparison.Ordinal)));
    }

    // ---- Version table of the handler -------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-361")]
    [Requirement("FR-PDF-362")]
    public void ResolveVersion_FollowsTheTable()
    {
        Assert.AreEqual(new PdfEncryptionVersion(1, 4, false, false, 0), PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Rc4With128BitKey, 1, 4));
        Assert.AreEqual(new PdfEncryptionVersion(1, 6, true, false, 0), PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Aes128, 1, 5));
        Assert.AreEqual(new PdfEncryptionVersion(1, 7, true, false, 8), PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Aes256, 1, 6));
        Assert.AreEqual(new PdfEncryptionVersion(1, 7, false, false, 8), PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Aes256, 1, 7));
        Assert.AreEqual(new PdfEncryptionVersion(2, 0, false, false, 0), PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Aes256, 2, 0));
        Assert.IsTrue(PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Aes128, 2, 0).Conflict);
        Assert.IsTrue(PdfSecurityHandler.ResolveVersion(PdfEncryptionAlgorithm.Rc4With40BitKey, 2, 0).Conflict);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PdfSecurityHandler.ResolveVersion((PdfEncryptionAlgorithm)99, 1, 7));
    }

    // ---- Strings of the value writer (FR-PDF-033, FR-PDF-370, FR-PDF-371) -----------------------------------------------------------------

    // Marks the encryption of a string: the byte 0xAA, then every byte XOR 0x55. Streams are not touched.
    private sealed class MarkingHook : IPdfEncryptionHook
    {
        public List<(int Object, byte[] Plain)> Strings { get; } = [];

        public void EncryptStreamData(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
        {
            plain.CopyTo(destination.GetSpan(plain.Length));
            destination.Advance(plain.Length);
        }

        public void EncryptString(int objectNumber, ReadOnlySpan<byte> plain, IBufferWriter<byte> destination)
        {
            Strings.Add((objectNumber, plain.ToArray()));
            Span<byte> span = destination.GetSpan(plain.Length + 1);
            span[0] = 0xAA;
            for (int index = 0; index < plain.Length; index++)
            {
                span[index + 1] = (byte)(plain[index] ^ 0x55);
            }

            destination.Advance(plain.Length + 1);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-033")]
    [Requirement("FR-PDF-370")]
    public void ValueWriter_EncryptsEveryStringOfAnOpenObjectAndWritesHexadecimal()
    {
        MarkingHook hook = new();
        DateTimeOffset date = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);

        var written = WrittenObjects.Capture(objects =>
        {
            objects.EncryptionHook = hook;
            for (int index = 0; index < 3; index++)
            {
                _ = objects.AllocateObjectNumber();
            }

            PdfValueWriter values = objects.BeginObject(3);
            values.BeginDictionary();
            values.WriteName("A");
            values.WriteLiteralString("ab(c"u8);
            values.WriteName("B");
            values.WriteTextString("\u00E9");
            values.WriteName("C");
            values.WriteTextString("\uD800");
            values.WriteName("D");
            values.WriteTextString("plain");
            values.WriteName("E");
            values.WriteDate(date, PdfDateForm.Pdf1);
            values.WriteName("F");
            values.WriteHexString([1, 2]);
            values.WriteName("G");
            values.WriteHexString([1, 2], encrypt: false);
            values.EndDictionary();
            objects.EndObject();

            // An object that is exempt, then one that is not, to see that the state is set at every BeginObject and cleared at every EndObject.
            PdfValueWriter exempt = objects.BeginObject(4, encryptStrings: false);
            exempt.BeginArray();
            exempt.WriteTextString("exempt");
            exempt.EndArray();
            objects.EndObject();

            PdfValueWriter again = objects.BeginObject(5);
            again.BeginArray();
            again.WriteTextString("x");
            again.EndArray();
            objects.EndObject();
        });

        Assert.AreEqual("<</A<AA34377D36>/B<AAABAA55BC>/C<AAABAAAAA8>/D<AA2539343C3B>/E<" + HexOfMarked("D:20260102030405Z"u8) + "/F<AA5457>/G<0102>>>", written[3]);
        Assert.AreEqual("[(exempt)]", written[4]);
        Assert.AreEqual("[<AA2D>]", written[5]);
        CollectionAssert.AreEqual(s_markedObjects, hook.Strings.Select(static s => s.Object).ToArray());
        CollectionAssert.AreEqual("D:20260102030405Z"u8.ToArray(), hook.Strings[4].Plain);
        CollectionAssert.AreEqual(new byte[] { 0xFE, 0xFF, 0x00, 0xE9 }, hook.Strings[1].Plain);
        CollectionAssert.AreEqual(new byte[] { 0xFE, 0xFF, 0xFF, 0xFD }, hook.Strings[2].Plain);
    }

    [TestMethod]
    [Requirement("FR-PDF-371")]
    public void StreamWriter_KeepsTheStringsOfAStreamThatIsNeverEncrypted()
    {
        MarkingHook hook = new();

        var written = WrittenObjects.Capture(objects =>
        {
            objects.EncryptionHook = hook;
            using PdfStreamWriter streams = new(objects);
            int encrypted = objects.AllocateObjectNumber();
            int clear = objects.AllocateObjectNumber();
            streams.Write(encrypted, "data"u8, PdfStreamFilter.None, 0, static (values, _) =>
            {
                values.WriteName("S");
                values.WriteTextString("id");
            });
            streams.Write(clear, "data"u8, PdfStreamFilter.None, 0, static (values, _) =>
            {
                values.WriteName("S");
                values.WriteTextString("id");
            }, encrypt: false);
        });

        Assert.StartsWith("<</S<AA3C31>/Length 4>>", written[3]);
        Assert.StartsWith("<</S(id)/Length 4>>", written[4]);
    }

    private static string HexOfMarked(ReadOnlySpan<byte> plain)
    {
        StringBuilder text = new("AA");
        foreach (byte value in plain)
        {
            _ = text.Append((value ^ 0x55).ToString("X2", CultureInfo.InvariantCulture));
        }

        return text.Append('>').ToString();
    }

    [GeneratedRegex(@"/Encrypt (\d+) 0 R", RegexOptions.CultureInvariant)]
    private static partial Regex EncryptReference();

    [GeneratedRegex(@"/Info (\d+) 0 R", RegexOptions.CultureInvariant)]
    private static partial Regex InfoReference();

    [GeneratedRegex(@"/Length (\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex LengthEntry();

    [GeneratedRegex(@"(\d+) 0 obj\n<<((?:(?!>>\nstream\n|endobj).)*?)>>\nstream\n", RegexOptions.Singleline | RegexOptions.CultureInvariant)]
    private static partial Regex StreamHeader();
}
