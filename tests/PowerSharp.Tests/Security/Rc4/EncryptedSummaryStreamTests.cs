// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Formats.Ole;
using PowerSharp.Formats.Ppt;
using PowerSharp.Formats.Ppt.Document;
using PowerSharp.Formats.Ppt.Persist;
using PowerSharp.Formats.Ppt.Writer;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Testing;
using PowerSharp.Testing.Builders;
using PowerSharp.Tests.Formats.Ppt.Document;

namespace PowerSharp.Tests.Security.Rc4;

/// <summary>
/// Tests of <see cref="EncryptedSummaryStream"/> (T32.02.05, FR-SEC-076, FR-SEC-078, FR-SEC-007): the <c>EncryptedSummary</c> stream of an RC4 CryptoAPI
/// encrypted PPT decrypts into the property-set reader, is written as [MS-OFFCRYPTO] 2.3.5.4 specifies, follows <c>EncryptDocumentProperties</c>, and an
/// inspection without a password reads the plaintext property sets. The expected stream bytes are literals computed by an independent Python program
/// (hashlib and a separate RC4 that reproduces RFC 6229, <c>t320205_ref.py</c> with <c>t320203_ref.py</c>); the written-out reference of this file is
/// checked against them. No PowerPoint-written encrypted file is in the repository, so the layout is verified against the standard as the Python program
/// reads it and not against Office (see the remarks of <see cref="EncryptedSummaryStream"/> for the two points the standard leaves open).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-076")]
[Requirement("FR-SEC-078")]
[Requirement("FR-SEC-007")]
public sealed class EncryptedSummaryStreamTests
{
    private const string Password = "p\u00e4ssw\u00f6rd\u20ac";
    private const string SummaryName = "\u0005SummaryInformation";
    private const string DocumentSummaryName = "\u0005DocumentSummaryInformation";
    private const uint EncryptedToken = 0xF3D1C4DF;

    private static readonly byte[] s_salt = [.. Enumerable.Range(0x10, 16).Select(static i => (byte)i)];

    private static readonly string[] s_ps2224 = ["PS2224"];

    private static readonly byte[] s_summary = Hex("1f262d343b424950585f666d747b828991989fa6adb4bbc2cad1d8dfe6edf4fb030a11181f262d343c434a51585f666d757c838a91989fa6aeb5bcc3ca");
    private static readonly byte[] s_documentSummary = Hex("3e454c535a61686f777e858c939aa1a8b0b7bec5ccd3dae1e9f0f7fe050c131a222930373e");
    private static readonly byte[] s_extra = Hex("5d646b727980878e969da4abb2b9c0c7cfd6dde4ebf2f9");
    private static readonly byte[] s_storage = Hex("7c838a91989fa6adb5bcc3cad1d8dfe6eef5fc030a11181f272e353c434a515860676e757c838a9199a0a7aeb5bcc3cad2d9");

    private const string Standard40 = "fd19ae8aff26b09e883f83be4064f9cec7f34b0415b773b2bba4196b9f905994e72a6388d71d4e02df74ed083b1c0a5f9211032334d89febf314f0fe36159e524faf94e51a6bd13523a6988288f4ee410679884a76a9825a04635e9a268199da07e5693fe2c5962940d79519ae8a7326b09ea2ac2d6961cce23a2a3c86cd3724b15658fbd6575cf0dbf9ae7e85106d3a496bc85226721e879486e7680774ce8d6ef48f1a282695a34bcb3ec8e0f7b4ec0963bfc5d1d3523a5a5935891dec0c924d962792142633367631a691e947356cf9801316cc2a99ca7303456af815baecd8de711418b05ce49f99c1aa4f6a";
    private const string PlainHeader40 = "6a00000084000000883f83be4064f9cec7f34b0415b773b2bba4196b9f905994e72a6388d71d4e02df74ed083b1c0a5f9211032334d89febf314f0fe36159e524faf94e51a6bd13523a6988288f4ee410679884a76a9825a04635e9a268199da07e5693fe2c5962940d79519ae8a7326b09ea2ac2d6961cce23a2a3c86cd3724b15658fbd6575cf0dbf9ae7e85106d3a496bc85226721e879486e7680774ce8d6ef48f1a282695a34bcb3ec8e0f7b4ec0963bfc5d1d3523a5a5935891dec0c924d962792142633367631a691e947356cf9801316cc2a99ca7303456af815baecd8de711418b05ce49f99c1aa4f6a";
    private const string Standard128 = "85e76857fe29b06ef0c14563416bf93ef7aa4c2c399f62e2350cf880c2fb33bf45f4071b8437c441e6ef99da4dc755bd8b66e32e3ba98d9da8201794e1d24744dea18494895e234c5c5f26f024427d997b75206d61a0eca5d6f9f1cc076a5b58ba6102bca95d4c7c26fdede768577229b06e92f52a414de4f36aa49467266a4fdb7dfa25b2c40fda51ba97e5f1c21be11689d125c67f11f686f0bc5ce01e194ab7e21e14385706e5be5bca499e0d9080b0ffe441cb5ec2a5e58d473e2688bc25d8abc074528c064cfe9d8ca79db44fedd86500941a6aa6543601a04e947ad2263ce5e4f11404e30db8700ed49f1f";
    private const string PlainHeader128 = "6a00000084000000f0c14563416bf93ef7aa4c2c399f62e2350cf880c2fb33bf45f4071b8437c441e6ef99da4dc755bd8b66e32e3ba98d9da8201794e1d24744dea18494895e234c5c5f26f024427d997b75206d61a0eca5d6f9f1cc076a5b58ba6102bca95d4c7c26fdede768577229b06e92f52a414de4f36aa49467266a4fdb7dfa25b2c40fda51ba97e5f1c21be11689d125c67f11f686f0bc5ce01e194ab7e21e14385706e5be5bca499e0d9080b0ffe441cb5ec2a5e58d473e2688bc25d8abc074528c064cfe9d8ca79db44fedd86500941a6aa6543601a04e947ad2263ce5e4f11404e30db8700ed49f1f";
    private const string WithExtras128 = "5ce76857c629b06eb283032503a937e039688eeaff5d20ac6b42bac284bd711ce58a9e9dd83ee680bfdf3d3762132ffeaee7103f330ef9a4859a782744feeb1f022264bfd75ba0178f67051b53f91a2a1fa980345daa5ce90b74e8c3b1b4511c73e0288e74ece95f68041c349760062a0141897b63d4eff8086c670180ffbb43facbafe46e6de86580fe508965e41544ae384417a92d08cc196a510ba9728faf59261a31e3da4fa0a292738816997ec90b7f8aebe768577229b06eb8f52a414de4e56aa49467262a4ff07dfb25adc403da30bafae588c260e17889b625ac7f63f6ebf08e5ce01e1f4aaae21514385712e5be5bd2499e0d9380b8ffe441cb5ec2a5f28d5d3e2888a425d4abd774458c3b4cc39d9fa79fb450edd4651394176a86543701a84efb7a2e2651e5a0f16004890dcc7160d49f1fd31d9874b3308476149fb9ec7dee9e31ec4399e13b86735ae6732ea51d00da8cb66faffa81bc38116486a0bdf9e330a711c2ee2bbbb2fece";
    private const string Empty128 = "e7e768577e29b06eefe76857";

    // FFFE, version 0, system identifier 0x00020006, no CLSID, one section: FMTID_DocumentSummaryInformation at offset 48, then size 8 and no properties.
    private static readonly string s_placeholder = "feff0000" + "06000200" + new string('0', 32) + "01000000" + "02d5cdd59c2e1b10939708002b2cf9ae" + "30000000" + "0800000000000000";

    // ------------------------------------------------------------------ the written-out reference

    private static byte[] Rc4Reference(byte[] key, byte[] data)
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

        byte[] result = new byte[data.Length];
        int a = 0;
        int b = 0;
        for (int n = 0; n < data.Length; n++)
        {
            a = (a + 1) & 0xFF;
            b = (b + s[a]) & 0xFF;
            (s[a], s[b]) = (s[b], s[a]);
            result[n] = (byte)(data[n] ^ s[(s[a] + s[b]) & 0xFF]);
        }

        return result;
    }

#pragma warning disable CA5350 // [MS-OFFCRYPTO] 2.3.5.2 fixes RC4 CryptoAPI to SHA-1; the reference reproduces it.
    private static byte[] Sha1(byte[] data)
    {
        return SHA1.HashData(data);
    }
#pragma warning restore CA5350

    private static byte[] BaseHash()
    {
        return Sha1([.. s_salt, .. Encoding.Unicode.GetBytes(Password)]);
    }

    private static byte[] BlockKey(uint block, int bits)
    {
        byte[] blockBytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(blockBytes, block);
        byte[] digest = Sha1([.. BaseHash(), .. blockBytes]);
        byte[] key = digest[..(bits / 8)];
        return bits == 40 ? [.. key, .. new byte[11]] : key;
    }

    private sealed record Entry(string Name, bool IsStream, ushort Block, byte[] Plain);

    // Builds a stream from descriptors; the knobs let the damage tests state what the standard does not allow.
    private static byte[] BuildStream(int bits, Entry[] entries, bool encryptHeader = true, int? arrayOffsetDelta = null, uint? count = null)
    {
        var output = new List<byte>(new byte[8]);
        var descriptors = new List<byte>();
        descriptors.AddRange(BitConverter.GetBytes(count ?? (uint)entries.Length));
        foreach (Entry entry in entries)
        {
            descriptors.AddRange(BitConverter.GetBytes((uint)output.Count));
            descriptors.AddRange(BitConverter.GetBytes((uint)entry.Plain.Length));
            descriptors.AddRange(BitConverter.GetBytes(entry.Block));
            descriptors.Add((byte)entry.Name.Length);
            descriptors.Add((byte)(entry.IsStream ? 1 : 0));
            descriptors.AddRange(new byte[4]);
            descriptors.AddRange(Encoding.Unicode.GetBytes(entry.Name + "\0"));
            output.AddRange(Rc4Reference(BlockKey(entry.Block, bits), entry.Plain));
        }

        int arrayOffset = output.Count;
        output.AddRange(Rc4Reference(BlockKey(0, bits), [.. descriptors]));
        byte[] header = [.. BitConverter.GetBytes((uint)(arrayOffset + (arrayOffsetDelta ?? 0))), .. BitConverter.GetBytes((uint)descriptors.Count)];
        byte[] stored = encryptHeader ? Rc4Reference(BlockKey(0, bits), header) : header;
        byte[] result = [.. output];
        stored.CopyTo(result, 0);
        return result;
    }

    private static Entry[] PropertyEntries(ushort first = 0)
    {
        return [new(SummaryName, true, first, s_summary), new(DocumentSummaryName, true, (ushort)(first + 1), s_documentSummary)];
    }

    private static byte[] Hex(string text)
    {
        return Convert.FromHexString(text);
    }

    private static Rc4BaseHashKeys Keys(int bits)
    {
        return new Rc4BaseHashKeys(BaseHash(), bits);
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public DiagnosticsReporter Reporter => Scope.Diagnostics;

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    // ------------------------------------------------------------------ the reference itself

    [TestMethod]
    public void Reference_MatchesThePythonVectors()
    {
        CollectionAssert.AreEqual(Hex(Standard40), BuildStream(40, PropertyEntries()));
        CollectionAssert.AreEqual(Hex(PlainHeader40), BuildStream(40, PropertyEntries(), encryptHeader: false));
        CollectionAssert.AreEqual(Hex(Standard128), BuildStream(128, PropertyEntries()));
        CollectionAssert.AreEqual(Hex(PlainHeader128), BuildStream(128, PropertyEntries(), encryptHeader: false));
        CollectionAssert.AreEqual(
            Hex(WithExtras128),
            BuildStream(128, [new("Extra", true, 0, s_extra), new("Store", false, 1, s_storage), new(SummaryName, true, 2, s_summary), new(DocumentSummaryName, true, 3, s_documentSummary)]));
        CollectionAssert.AreEqual(Hex(Empty128), BuildStream(128, []));
    }

    // ------------------------------------------------------------------ writing (FR-SEC-076, FR-SEC-078)

    [TestMethod]
    [DataRow(40, Standard40)]
    [DataRow(128, Standard128)]
    public void Write_ProducesTheStreamTheStandardDescribes(int bits, string expected)
    {
        using Rc4BaseHashKeys keys = Keys(bits);

        byte[] written = EncryptedSummaryStream.Write(s_summary, s_documentSummary, keys);

        CollectionAssert.AreEqual(Hex(expected), written);
    }

    [TestMethod]
    public void Write_IsDeterministic()
    {
        using Rc4BaseHashKeys keys = Keys(128);

        CollectionAssert.AreEqual(EncryptedSummaryStream.Write(s_summary, s_documentSummary, keys), EncryptedSummaryStream.Write(s_summary, s_documentSummary, keys));
    }

    [TestMethod]
    public void Write_AnEmptyPropertySet_StillHasBothDescriptors()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        using var run = new Run();

        byte[] written = EncryptedSummaryStream.Write([], [], keys);
        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(written, keys, run.Reporter);

        Assert.IsNotNull(content);
        CollectionAssert.AreEqual(new[] { SummaryName, DocumentSummaryName }, content.Entries.Select(static e => e.Name).ToArray());
        Assert.IsTrue(content.Entries.All(static e => e.Data.Length == 0));
    }

    // ------------------------------------------------------------------ reading (FR-SEC-076)

    [TestMethod]
    [DataRow(40, Standard40)]
    [DataRow(128, Standard128)]
    public void Read_DecryptsTheTwoPropertySets(int bits, string stream)
    {
        using Rc4BaseHashKeys keys = Keys(bits);
        using var run = new Run();

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(Hex(stream), keys, run.Reporter);

        Assert.IsNotNull(content);
        CollectionAssert.AreEqual(s_summary, content.SummaryInformation.ToArray());
        CollectionAssert.AreEqual(s_documentSummary, content.DocumentSummaryInformation.ToArray());
        Assert.AreEqual(2, content.Entries.Count);
        Assert.AreEqual(0u, content.Entries[0].Block);
        Assert.AreEqual(1u, content.Entries[1].Block);
        Assert.IsTrue(content.Entries.All(static e => e.IsStream));
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    [DataRow(40, PlainHeader40)]
    [DataRow(128, PlainHeader128)]
    public void Read_AHeaderThatIsNotEncrypted_IsAccepted(int bits, string stream)
    {
        using Rc4BaseHashKeys keys = Keys(bits);
        using var run = new Run();

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(Hex(stream), keys, run.Reporter);

        Assert.IsNotNull(content);
        CollectionAssert.AreEqual(s_summary, content.SummaryInformation.ToArray());
        CollectionAssert.AreEqual(s_documentSummary, content.DocumentSummaryInformation.ToArray());
    }

    [TestMethod]
    public void Read_FurtherStreamsAndStorages_UseTheBlockOfTheirDescriptor()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        using var run = new Run();

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(Hex(WithExtras128), keys, run.Reporter);

        Assert.IsNotNull(content);
        Assert.AreEqual(4, content.Entries.Count);
        Assert.AreEqual("Extra", content.Entries[0].Name);
        CollectionAssert.AreEqual(s_extra, content.Entries[0].Data);
        Assert.AreEqual("Store", content.Entries[1].Name);
        Assert.IsFalse(content.Entries[1].IsStream, "fStream 0 is a storage.");
        CollectionAssert.AreEqual(s_storage, content.Entries[1].Data);
        Assert.AreEqual(2u, content.Entries[2].Block);
        CollectionAssert.AreEqual(s_summary, content.SummaryInformation.ToArray());
        CollectionAssert.AreEqual(s_documentSummary, content.DocumentSummaryInformation.ToArray());
    }

    [TestMethod]
    public void Read_NoDescriptors_GivesNoPropertySets()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        using var run = new Run();

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(Hex(Empty128), keys, run.Reporter);

        Assert.IsNotNull(content);
        Assert.AreEqual(0, content.Entries.Count);
        Assert.IsTrue(content.SummaryInformation.IsEmpty);
        Assert.IsTrue(content.DocumentSummaryInformation.IsEmpty);
    }

    [TestMethod]
    public void Read_AWrongKey_GivesNoUsablePropertySetsAndNoException()
    {
        using var wrong = new Rc4BaseHashKeys(Sha1([1, 2, 3]), 128);
        using var run = new Run();

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(Hex(Standard128), wrong, run.Reporter);

        Assert.IsTrue(content is null || content.Entries.All(e => !e.Data.AsSpan().SequenceEqual(s_summary)));
    }

    [TestMethod]
    public void Read_DamagedStreams_ReportPS2224AndNeverThrow()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        byte[] good = Hex(Standard128);
        (string Case, byte[] Stream)[] cases =
        [
            ("empty", []),
            ("shorter than a header and a count", good[..11]),
            ("array offset past the end", BuildStream(128, PropertyEntries(), arrayOffsetDelta: 1000)),
            ("count larger than the array", BuildStream(128, PropertyEntries(), count: 0x7FFF_FFFF)),
        ];

        foreach ((string name, byte[] stream) in cases)
        {
            using var run = new Run();

            Assert.IsNull(EncryptedSummaryStream.Read(stream, keys, run.Reporter), name);
            CollectionAssert.AreEqual(s_ps2224, run.Codes, name);
        }
    }

    [TestMethod]
    public void Read_AnEntryOutsideTheStream_IsSkippedAndTheOthersKept()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        using var run = new Run();
        byte[] stream = BuildStream(128, PropertyEntries());
        // The size of the first descriptor, at 4 bytes of count + 4 bytes of offset into the array, is made huge in the plaintext and the array re-encrypted.
        byte[] header = Rc4Reference(BlockKey(0, 128), stream[..8]);
        int arrayOffset = (int)BinaryPrimitives.ReadUInt32LittleEndian(header);
        int arraySize = (int)BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(4));
        byte[] array = Rc4Reference(BlockKey(0, 128), stream[arrayOffset..(arrayOffset + arraySize)]);
        BinaryPrimitives.WriteUInt32LittleEndian(array.AsSpan(8), 0x0100_0000);
        Rc4Reference(BlockKey(0, 128), array).CopyTo(stream, arrayOffset);

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(stream, keys, run.Reporter);

        Assert.IsNotNull(content);
        Assert.AreEqual(1, content.Entries.Count, "The oversized entry is skipped.");
        Assert.AreEqual(DocumentSummaryName, content.Entries[0].Name);
        CollectionAssert.AreEqual(s_ps2224, run.Codes);
    }

    [TestMethod]
    public void Read_EveryTruncationAndEveryByteFlip_NeverThrowsOrReadsOutside()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        using var run = new Run();
        byte[] good = Hex(Standard128);

        for (int length = 0; length < good.Length; length++)
        {
            _ = EncryptedSummaryStream.Read(good.AsMemory(0, length), keys, run.Reporter);
        }

        for (int i = 0; i < good.Length; i++)
        {
            byte[] flipped = (byte[])good.Clone();
            flipped[i] ^= 0xFF;
            _ = EncryptedSummaryStream.Read(flipped, keys, run.Reporter);
        }
    }

    [TestMethod]
    public void Read_ManyOverlappingDescriptors_DoNotMultiplyTheWork()
    {
        using Rc4BaseHashKeys keys = Keys(128);
        using var run = new Run();

        // 400 descriptors that all state the same 10,000 bytes of a stream of about 17,000: the first fits, the sum of the sizes then exceeds the stream.
        byte[] data = new byte[10_000];
        byte[] array = new byte[4 + (400 * 20)];
        BinaryPrimitives.WriteUInt32LittleEndian(array, 400);
        for (int i = 0; i < 400; i++)
        {
            Span<byte> d = array.AsSpan(4 + (i * 20));
            BinaryPrimitives.WriteUInt32LittleEndian(d, 8);
            BinaryPrimitives.WriteUInt32LittleEndian(d[4..], 10_000);
            d[10] = 1;
            d[11] = 1;
            d[16] = (byte)'a';
        }

        byte[] stream = new byte[8 + data.Length + array.Length];
        Rc4Reference(BlockKey(0, 128), data).CopyTo(stream, 8);
        Rc4Reference(BlockKey(0, 128), array).CopyTo(stream, 8 + data.Length);
        byte[] header = [.. BitConverter.GetBytes((uint)(8 + data.Length)), .. BitConverter.GetBytes((uint)array.Length)];
        Rc4Reference(BlockKey(0, 128), header).CopyTo(stream, 0);

        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(stream, keys, run.Reporter);

        Assert.IsNotNull(content);
        Assert.AreEqual(1, content.Entries.Count);
        Assert.IsTrue(run.Codes.Length >= 1 && run.Codes.All(static c => c == "PS2224"));
    }
    // ------------------------------------------------------------------ EncryptDocumentProperties (FR-SEC-078)

    private static PropertySetStreams RealStreams(Run run)
    {
        var properties = new DocumentProperties();
        properties.Core.Title = "Quarterly plan";
        properties.Core.Creator = "A. Author";
        properties.Extended.Company = "Contoso";
        properties.Extended.Slides = 3;
        return PropertySetBuilder.Build(properties, PropertySetBuilder.DefaultSourceCodePage, writeThumbnail: false, thumbnail: null, run.Reporter);
    }

    [TestMethod]
    public void Prepare_EncryptTrue_MovesThePropertiesIntoEncryptedSummaryAndLeavesAPlaceholder()
    {
        using var run = new Run();
        using Rc4BaseHashKeys keys = Keys(128);
        PropertySetStreams streams = RealStreams(run);

        PptSummaryOutput output = EncryptedSummaryStream.Prepare(streams, encryptDocumentProperties: true, keys, run.Reporter);

        Assert.IsTrue(output.PropertiesEncrypted);
        Assert.IsNull(output.SummaryInformation, "With encrypted properties the root has no SummaryInformation stream.");
        CollectionAssert.AreEqual(Hex(s_placeholder), output.DocumentSummaryInformation);
        Assert.IsNotNull(output.EncryptedSummary);
        CollectionAssert.AreEqual(EncryptedSummaryStream.Write(streams.SummaryInformation, streams.DocumentSummaryInformation, keys), output.EncryptedSummary);

        var target = new DocumentProperties();
        EncryptedSummaryContent? content = EncryptedSummaryStream.Read(output.EncryptedSummary, keys, run.Reporter);
        Assert.IsNotNull(content);
        PropertySetMapResult mapped = EncryptedSummaryStream.MapProperties(content, target, run.Reporter);
        Assert.IsTrue(mapped.Mapped >= 4);
        Assert.AreEqual("Quarterly plan", target.Core.Title);
        Assert.AreEqual("A. Author", target.Core.Creator);
        Assert.AreEqual("Contoso", target.Extended.Company);
        Assert.AreEqual(3, target.Extended.Slides);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Prepare_EncryptFalse_KeepsThePropertySetsAsTheyAreAndWritesNoEncryptedSummary()
    {
        using var run = new Run();
        PropertySetStreams streams = RealStreams(run);

        PptSummaryOutput output = EncryptedSummaryStream.Prepare(streams, encryptDocumentProperties: false, keys: null, run.Reporter);

        Assert.IsFalse(output.PropertiesEncrypted);
        Assert.IsNull(output.EncryptedSummary);
        CollectionAssert.AreEqual(streams.SummaryInformation, output.SummaryInformation);
        CollectionAssert.AreEqual(streams.DocumentSummaryInformation, output.DocumentSummaryInformation);
    }

    [TestMethod]
    public void Prepare_EncryptTrueWithoutKeys_IsAnArgumentError()
    {
        using var run = new Run();

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => EncryptedSummaryStream.Prepare(RealStreams(run), encryptDocumentProperties: true, keys: null, run.Reporter));
    }

    [TestMethod]
    public void ArePropertiesEncrypted_FollowsTheFDocPropsFlag()
    {
        Assert.IsTrue(EncryptedSummaryStream.ArePropertiesEncrypted(0x04));
        Assert.IsFalse(EncryptedSummaryStream.ArePropertiesEncrypted(0x04 | EncryptedSummaryStream.DocPropsFlag));
        Assert.AreEqual(0x08u, EncryptedSummaryStream.DocPropsFlag);
    }

    [TestMethod]
    public void Placeholder_IsAPropertySetWithOneSectionAndNoProperties()
    {
        using var run = new Run();

        byte[] placeholder = EncryptedSummaryStream.CreatePlaceholder(run.Reporter);
        OlePropertySetStream? read = PropertySetReader.Read(placeholder, DocumentSummaryName, run.Reporter, 100);

        CollectionAssert.AreEqual(Hex(s_placeholder), placeholder);
        Assert.IsNotNull(read);
        Assert.AreEqual(1, read.Sections.Count);
        Assert.AreEqual(PropertySetMapper.DocumentSummaryInformationFormatId, read.Sections[0].FormatId);
        Assert.AreEqual(0, read.Sections[0].Properties.Count);
        var target = new DocumentProperties();
        PropertySetMapResult mapped = PropertySetMapper.MapStream(placeholder, DocumentSummaryName, target, run.Reporter);
        Assert.AreEqual(0, mapped.Mapped + mapped.Preserved + mapped.Skipped);
        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    // ------------------------------------------------------------------ the decryptor of the session

    private static byte[] SessionBody(int bits)
    {
        byte[] verifier = [.. Enumerable.Range(0, 16).Select(static i => (byte)(i * 13 + 1))];
        byte[] encrypted = Rc4Reference(BlockKey(0, bits), [.. verifier, .. Sha1(verifier)]);
        byte[] csp = Encoding.Unicode.GetBytes("Microsoft Enhanced Cryptographic Provider v1.0\0");
        var body = new List<byte>();
        body.AddRange(PptRecords.U32(0x0002_0003, 0x04, (uint)(32 + csp.Length)));
        body.AddRange(PptRecords.U32(0x04, 0, 0x6801, 0x8004, (uint)bits, 1, 0, 0));
        body.AddRange(csp);
        body.AddRange(PptRecords.U32(16));
        body.AddRange(s_salt);
        body.AddRange(encrypted[..16]);
        body.AddRange(PptRecords.U32(20));
        body.AddRange(encrypted[16..]);
        return [.. body];
    }

    [TestMethod]
    [DataRow(40)]
    [DataRow(128)]
    public void Decryptor_DecryptsTheEncryptedSummaryWithTheKeysOfTheOpenSession(int bits)
    {
        using var run = new Run();
        using var secret = SecretValue.FromChars(Password.AsSpan());
        using var decryptor = new PptPersistDecryptor(new LoadOptions { Password = secret }, run.Scope);
        EncryptedContainerInfo scheme = EncryptedContainerDetector.ClassifyCryptSession(3, 2, 0x04);
        decryptor.OpenSession(new PptEncryptionSession(3, 0, new ReadOnlySequence<byte>(SessionBody(bits)), scheme));
        using Rc4BaseHashKeys keys = Keys(bits);
        byte[] stream = EncryptedSummaryStream.Write(s_summary, s_documentSummary, keys);

        EncryptedSummaryContent? content = decryptor.DecryptEncryptedSummary(stream);

        Assert.IsNotNull(content);
        CollectionAssert.AreEqual(s_summary, content.SummaryInformation.ToArray());
        CollectionAssert.AreEqual(s_documentSummary, content.DocumentSummaryInformation.ToArray());
    }

    // ------------------------------------------------------------------ Inspect without a password (FR-SEC-007)

    private static byte[] CurrentUser()
    {
        byte[] bytes = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 32);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), EncryptedToken);
        return bytes;
    }

    private static byte[] EncryptedPpt(PptSummaryOutput output)
    {
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        builder.Root.AddStream("Current User", CurrentUser());
        if (output.SummaryInformation is { } summary)
        {
            builder.Root.AddStream(SummaryName, summary);
        }

        builder.Root.AddStream(DocumentSummaryName, output.DocumentSummaryInformation);
        if (output.EncryptedSummary is { } encrypted)
        {
            builder.Root.AddStream("EncryptedSummary", encrypted);
        }

        return builder.Build();
    }

    [TestMethod]
    public void Inspect_PropertiesThatAreNotEncrypted_AreReadWithoutAPassword()
    {
        using var run = new Run();
        PptSummaryOutput output = EncryptedSummaryStream.Prepare(RealStreams(run), encryptDocumentProperties: false, keys: null, run.Reporter);
        using var source = new MemoryStream(EncryptedPpt(output));
        using var file = CompoundFile.Open(source, run.Scope);
        var target = new DocumentProperties();

        PptPlaintextProperties read = EncryptedSummaryStream.ReadPlaintextProperties(file, target, run.Reporter);
        source.Position = 0;
        SecurityInspection inspection = SecurityInspector.Inspect(source, run.Scope, "deck.ppt", new EncryptionServices());

        Assert.IsTrue(read.Readable);
        Assert.IsTrue(read.Result.Mapped >= 4);
        Assert.AreEqual("Quarterly plan", target.Core.Title);
        Assert.AreEqual("Contoso", target.Extended.Company);
        Assert.IsTrue(inspection.PropertiesReadable, "The inspector and the reader agree.");
        Assert.IsTrue(inspection.IsPasswordProtected);
    }

    [TestMethod]
    public void Inspect_EncryptedProperties_AreReportedUnavailableAndThePlaceholderIsNotMapped()
    {
        using var run = new Run();
        using Rc4BaseHashKeys keys = Keys(128);
        PptSummaryOutput output = EncryptedSummaryStream.Prepare(RealStreams(run), encryptDocumentProperties: true, keys, run.Reporter);
        using var source = new MemoryStream(EncryptedPpt(output));
        using var file = CompoundFile.Open(source, run.Scope);
        var target = new DocumentProperties();

        PptPlaintextProperties read = EncryptedSummaryStream.ReadPlaintextProperties(file, target, run.Reporter);
        source.Position = 0;
        SecurityInspection inspection = SecurityInspector.Inspect(source, run.Scope, "deck.ppt", new EncryptionServices());

        Assert.IsFalse(read.Readable);
        Assert.AreEqual(default(PropertySetMapResult), read.Result);
        Assert.IsNull(target.Core.Title);
        Assert.IsFalse(inspection.PropertiesReadable);
    }

    [TestMethod]
    public void Inspect_AnUnencryptedPpt_ReadsItsProperties()
    {
        using var run = new Run();
        PropertySetStreams streams = RealStreams(run);
        var builder = new CfbBuilder();
        builder.Root.AddStream("PowerPoint Document", new byte[6000]);
        builder.Root.AddStream(SummaryName, streams.SummaryInformation);
        builder.Root.AddStream(DocumentSummaryName, streams.DocumentSummaryInformation);
        using var source = new MemoryStream(builder.Build());
        using var file = CompoundFile.Open(source, run.Scope);
        var target = new DocumentProperties();

        PptPlaintextProperties read = EncryptedSummaryStream.ReadPlaintextProperties(file, target, run.Reporter);

        Assert.IsTrue(read.Readable);
        Assert.AreEqual("A. Author", target.Core.Creator);
    }
}
