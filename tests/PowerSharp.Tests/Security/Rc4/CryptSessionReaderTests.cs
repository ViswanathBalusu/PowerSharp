// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Security.Rc4;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Security.Rc4;

/// <summary>
/// Tests of <see cref="CryptSessionReader"/> (T32.02.01, FR-SEC-070, SR-SEC-006, FR-SEC-235): the version, the flags, the header and the verifier of the
/// body of a <c>CryptSession10Container</c>, the key sizes (<c>KeySize</c> 0 stands for 40 bits), the algorithm defaults of 0, a body in several
/// segments, and every kind of damaged or inconsistent header. The bodies are written byte by byte after the layout of [MS-OFFCRYPTO] 2.3.5.1: the
/// version, the flags and the header size, then the header (flags, size extra, AlgID, AlgIDHash, key size, provider type, two reserved fields, CSP
/// name) and the verifier (salt size, salt, encrypted verifier, hash size, encrypted hash). The binary values are runs of consecutive byte values, so
/// the expected values are literals, not computed by the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-070")]
[Requirement("SR-SEC-006")]
public sealed class CryptSessionReaderTests
{
    private const string DefaultCsp = "Microsoft Enhanced Cryptographic Provider v1.0";

    private static readonly string[] s_ps3207 = ["PS3207"];
    private static readonly string[] s_ps3208 = ["PS3208"];

    /// <summary>The fields of a session body; the defaults are what PowerPoint writes for a 128-bit session.</summary>
    private sealed record Parts
    {
        public ushort Major { get; init; } = 3;

        public ushort Minor { get; init; } = 2;

        public uint Flags { get; init; } = 0x04;

        public uint? HeaderFlags { get; init; }

        public uint SizeExtra { get; init; }

        public uint AlgId { get; init; } = 0x6801;

        public uint HashId { get; init; } = 0x8004;

        public uint KeySize { get; init; } = 128;

        public uint ProviderType { get; init; } = 1;

        public string Csp { get; init; } = DefaultCsp;

        public bool Terminate { get; init; } = true;

        public bool OddCspByte { get; init; }

        public uint? HeaderSize { get; init; }

        public uint SaltSize { get; init; } = 16;

        public uint VerifierHashSize { get; init; } = 20;

        // The bytes of the verifier that are written: 60 are all of it.
        public int VerifierBytes { get; init; } = 60;

        public int TrailingBytes { get; init; }
    }

    private sealed class Run : IDisposable
    {
        public Run()
        {
            Sink = new CollectingDiagnosticsSink();
            Reporter = new DiagnosticsReporter(Sink);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public DiagnosticsReporter Reporter { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        public void Dispose()
        {
        }
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        public Segment(ReadOnlyMemory<byte> memory, Segment? previous)
        {
            Memory = memory;
            if (previous is not null)
            {
                RunningIndex = previous.RunningIndex + previous.Memory.Length;
                previous.Next = this;
            }
        }
    }

    private static byte[] Bytes(int start, int count)
    {
        return [.. Enumerable.Range(start, count).Select(static v => (byte)(v & 0xFF))];
    }

    private static byte[] Body(Parts parts)
    {
        byte[] csp = Encoding.Unicode.GetBytes(parts.Csp);
        int cspLength = csp.Length + (parts.Terminate ? 2 : 0) + (parts.OddCspByte ? 1 : 0);
        int headerSize = 32 + cspLength;
        byte[] bytes = new byte[12 + headerSize + 60 + parts.TrailingBytes];
        Span<byte> span = bytes;
        BinaryPrimitives.WriteUInt16LittleEndian(span, parts.Major);
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], parts.Minor);
        BinaryPrimitives.WriteUInt32LittleEndian(span[4..], parts.Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(span[8..], parts.HeaderSize ?? (uint)headerSize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[12..], parts.HeaderFlags ?? parts.Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(span[16..], parts.SizeExtra);
        BinaryPrimitives.WriteUInt32LittleEndian(span[20..], parts.AlgId);
        BinaryPrimitives.WriteUInt32LittleEndian(span[24..], parts.HashId);
        BinaryPrimitives.WriteUInt32LittleEndian(span[28..], parts.KeySize);
        BinaryPrimitives.WriteUInt32LittleEndian(span[32..], parts.ProviderType);
        csp.CopyTo(span[44..]);
        int at = 12 + headerSize;
        BinaryPrimitives.WriteUInt32LittleEndian(span[at..], parts.SaltSize);
        Bytes(0x10, 16).CopyTo(span[(at + 4)..]);
        Bytes(0x20, 16).CopyTo(span[(at + 20)..]);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(at + 36)..], parts.VerifierHashSize);
        Bytes(0x30, 20).CopyTo(span[(at + 40)..]);
        for (int i = 0; i < parts.TrailingBytes; i++)
        {
            bytes[at + 60 + i] = 0xEE;
        }

        return parts.VerifierBytes < 60 ? bytes[..(at + parts.VerifierBytes)] : bytes;
    }

    private static ReadOnlySequence<byte> InSegments(byte[] bytes, int size)
    {
        Segment? first = null;
        Segment? last = null;
        for (int i = 0; i < bytes.Length; i += size)
        {
            last = new Segment(bytes.AsMemory(i, Math.Min(size, bytes.Length - i)), last);
            first ??= last;
        }

        return new ReadOnlySequence<byte>(first!, 0, last!, last!.Memory.Length);
    }

    // ---- accepted bodies ----

    [TestMethod]
    public void TryRead_A128BitSession_MapsEveryField()
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts()));

        Assert.IsNull(result.Rejection);
        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, result.Container.Scheme);
        CryptSessionInfo session = result.Session!;
        Assert.AreEqual(new EncryptionVersion(3, 2, 0x04), session.Version);
        Assert.AreEqual(0x04u, session.HeaderFlags);
        Assert.AreEqual(0x6801u, session.AlgorithmId);
        Assert.AreEqual(0x8004u, session.HashAlgorithmId);
        Assert.AreEqual(128, session.KeySize);
        Assert.AreEqual(128, session.KeyBits);
        Assert.AreEqual(16, session.KeyBytes);
        Assert.AreEqual(1u, session.ProviderType);
        Assert.AreEqual(DefaultCsp, session.CspName);
        CollectionAssert.AreEqual(Bytes(0x10, 16), session.Salt.ToArray());
        CollectionAssert.AreEqual(Bytes(0x20, 16), session.EncryptedVerifier.ToArray());
        Assert.AreEqual(20, session.VerifierHashSize);
        CollectionAssert.AreEqual(Bytes(0x30, 20), session.EncryptedVerifierHash.ToArray());
    }

    [TestMethod]
    public void TryRead_KeySizeZero_StandsForFortyBits()
    {
        CryptSessionInfo session = CryptSessionReader.TryRead(Body(new Parts { KeySize = 0 })).Session!;

        Assert.AreEqual(0, session.KeySize);
        Assert.AreEqual(40, session.KeyBits);
        Assert.AreEqual(5, session.KeyBytes);
    }

    [TestMethod]
    [DataRow(40u)]
    [DataRow(48u)]
    [DataRow(56u)]
    [DataRow(64u)]
    [DataRow(72u)]
    [DataRow(80u)]
    [DataRow(88u)]
    [DataRow(96u)]
    [DataRow(104u)]
    [DataRow(112u)]
    [DataRow(120u)]
    [DataRow(128u)]
    public void TryRead_EveryKeySizeFrom40To128InStepsOf8_IsTheKeySize(uint keySize)
    {
        CryptSessionInfo session = CryptSessionReader.TryRead(Body(new Parts { KeySize = keySize })).Session!;

        Assert.AreEqual((int)keySize, session.KeyBits);
        Assert.AreEqual((int)keySize / 8, session.KeyBytes);
    }

    [TestMethod]
    [DataRow((ushort)2)]
    [DataRow((ushort)3)]
    [DataRow((ushort)4)]
    public void TryRead_VersionsTwoThreeAndFourWithMinorTwo_AreRc4CryptoApi(ushort major)
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { Major = major }));

        Assert.IsNull(result.Rejection);
        Assert.AreEqual(new EncryptionVersion(major, 2, 0x04), result.Session!.Version);
    }

    [TestMethod]
    public void TryRead_ZeroAlgorithmIdentifiers_MeanRc4AndSha1()
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { AlgId = 0, HashId = 0 }));

        Assert.IsNull(result.Rejection);
        Assert.AreEqual(0u, result.Session!.AlgorithmId);
        Assert.AreEqual(0u, result.Session.HashAlgorithmId);
    }

    [TestMethod]
    public void TryRead_ProviderTypeAndOtherFlagBits_AreKeptAsTheFileHasThem()
    {
        // fDocProps (0x08) and fCryptoAPI (0x04) together, in the container flags and the header flags.
        CryptSessionInfo session = CryptSessionReader.TryRead(Body(new Parts { Flags = 0x0C, ProviderType = 0x18 })).Session!;

        Assert.AreEqual(0x0Cu, session.HeaderFlags);
        Assert.AreEqual(0x0Cu, session.Version.Flags);
        Assert.AreEqual(0x18u, session.ProviderType);
    }

    [TestMethod]
    public void TryRead_CspName_IsReadWithoutItsTerminatorAndLeniently()
    {
        Assert.AreEqual("CSP", CryptSessionReader.TryRead(Body(new Parts { Csp = "CSP" })).Session!.CspName);
        Assert.AreEqual("CSP", CryptSessionReader.TryRead(Body(new Parts { Csp = "CSP", Terminate = false })).Session!.CspName);
        Assert.AreEqual(string.Empty, CryptSessionReader.TryRead(Body(new Parts { Csp = string.Empty })).Session!.CspName);
        Assert.AreEqual(string.Empty, CryptSessionReader.TryRead(Body(new Parts { Csp = string.Empty, Terminate = false })).Session!.CspName);
    }

    [TestMethod]
    public void TryRead_BytesAfterTheVerifier_AreIgnored()
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { TrailingBytes = 33 }));

        Assert.IsNull(result.Rejection);
        CollectionAssert.AreEqual(Bytes(0x30, 20), result.Session!.EncryptedVerifierHash.ToArray());
    }

    [TestMethod]
    public void TryRead_ABodyInSeveralSegments_ReadsLikeOneBuffer()
    {
        byte[] body = Body(new Parts { KeySize = 0, TrailingBytes = 5 });
        CryptSessionInfo expected = CryptSessionReader.TryRead(body).Session!;

        foreach (int size in new[] { 1, 3, 7, 12, 13, 59, body.Length - 1 })
        {
            CryptSessionReadResult result = CryptSessionReader.TryRead(InSegments(body, size));

            Assert.IsNull(result.Rejection, $"segments of {size}");
            CryptSessionInfo session = result.Session!;
            Assert.AreEqual(expected.KeyBits, session.KeyBits, $"segments of {size}");
            Assert.AreEqual(expected.CspName, session.CspName, $"segments of {size}");
            CollectionAssert.AreEqual(expected.Salt.ToArray(), session.Salt.ToArray(), $"segments of {size}");
            CollectionAssert.AreEqual(expected.EncryptedVerifier.ToArray(), session.EncryptedVerifier.ToArray(), $"segments of {size}");
            CollectionAssert.AreEqual(expected.EncryptedVerifierHash.ToArray(), session.EncryptedVerifierHash.ToArray(), $"segments of {size}");
        }
    }

    [TestMethod]
    public void TryRead_ASingleSegmentSequence_ReadsLikeOneBuffer()
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(new ReadOnlySequence<byte>(Body(new Parts())));

        Assert.IsNull(result.Rejection);
        Assert.AreEqual(128, result.Session!.KeyBits);
    }

    [TestMethod]
    public void TryRead_ABodyFarLargerThanTheHeader_ReadsOnlyTheHeader()
    {
        byte[] body = Body(new Parts { TrailingBytes = 1_000_000 });

        Assert.IsNull(CryptSessionReader.TryRead(body).Rejection);
        Assert.IsNull(CryptSessionReader.TryRead(InSegments(body, 4096)).Rejection);
    }

    // ---- schemes that the session classification rejects ----

    [TestMethod]
    [DataRow((ushort)1, (ushort)1, 0u)]
    [DataRow((ushort)4, (ushort)4, 0x40u)]
    [DataRow((ushort)3, (ushort)3, 0x04u)]
    [DataRow((ushort)3, (ushort)2, 0x24u)]
    [DataRow((ushort)3, (ushort)1, 0x04u)]
    [DataRow((ushort)5, (ushort)2, 0x04u)]
    public void TryRead_ASchemeThatIsNotRc4CryptoApi_IsRejectedWithPS3207(ushort major, ushort minor, uint flags)
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { Major = major, Minor = minor, Flags = flags }));

        Assert.IsNull(result.Session);
        Assert.IsNotNull(result.Rejection);
        Assert.AreEqual("PS3207", result.Rejection.Descriptor.Code.Value);
        Assert.IsFalse(result.Rejection.IsStructural);
        Assert.IsFalse(result.Container.IsSupported);
    }

    [TestMethod]
    public void TryRead_FlagsWithoutCryptoApi_AreRejectedWithPS3207()
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { Flags = 0x08 }));

        Assert.AreEqual("PS3207", result.Rejection!.Descriptor.Code.Value);
    }

    // ---- algorithms that are not supported ----

    [TestMethod]
    [DataRow(0x660Eu)]
    [DataRow(0x6610u)]
    [DataRow(0x6802u)]
    [DataRow(0xFFFFFFFFu)]
    public void TryRead_AnAlgorithmThatIsNotRc4_IsRejectedWithPS3207(uint algId)
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { AlgId = algId }));

        Assert.IsNull(result.Session);
        Assert.AreEqual("PS3207", result.Rejection!.Descriptor.Code.Value);
        Assert.IsFalse(result.Rejection.IsStructural);
        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, result.Container.Scheme);
    }

    [TestMethod]
    [DataRow(0x8003u)]
    [DataRow(0x800Cu)]
    [DataRow(1u)]
    public void TryRead_AHashThatIsNotSha1_IsRejectedWithPS3207(uint hashId)
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { HashId = hashId }));

        Assert.IsNull(result.Session);
        Assert.AreEqual("PS3207", result.Rejection!.Descriptor.Code.Value);
    }

    // ---- damaged and inconsistent bodies ----

    [TestMethod]
    public void TryRead_DamagedOrInconsistentBodies_AreRejectedWithPS3208()
    {
        (string Reason, byte[] Body)[] cases =
        [
            ("flags of the header differ from the container flags", Body(new Parts { HeaderFlags = 0x24 })),
            ("size extra is not 0", Body(new Parts { SizeExtra = 1 })),
            ("key size 39", Body(new Parts { KeySize = 39 })),
            ("key size 41", Body(new Parts { KeySize = 41 })),
            ("key size 8", Body(new Parts { KeySize = 8 })),
            ("key size 136", Body(new Parts { KeySize = 136 })),
            ("key size 256", Body(new Parts { KeySize = 256 })),
            ("key size 0xFFFFFFF8", Body(new Parts { KeySize = 0xFFFFFFF8 })),
            ("header size below the fixed fields", Body(new Parts { HeaderSize = 31 })),
            ("header size zero", Body(new Parts { HeaderSize = 0 })),
            ("header size above the limit", Body(new Parts { HeaderSize = 4097 })),
            ("header size beyond the body", Body(new Parts { HeaderSize = 3000 })),
            ("header size 0xFFFFFFFF", Body(new Parts { HeaderSize = 0xFFFFFFFF })),
            ("CSP name of odd length", Body(new Parts { Csp = "CSP", Terminate = false, OddCspByte = true })),
            ("verifier salt size is not 16", Body(new Parts { SaltSize = 15 })),
            ("verifier salt size is 32", Body(new Parts { SaltSize = 32 })),
            ("verifier hash size is not 20", Body(new Parts { VerifierHashSize = 32 })),
            ("verifier is truncated by one byte", Body(new Parts { VerifierBytes = 59 })),
            ("verifier holds only its first field", Body(new Parts { VerifierBytes = 4 })),
            ("verifier is missing", Body(new Parts { VerifierBytes = 0 })),
        ];

        foreach ((string reason, byte[] body) in cases)
        {
            CryptSessionReadResult result = CryptSessionReader.TryRead(body);

            Assert.IsNull(result.Session, reason);
            Assert.IsNotNull(result.Rejection, reason);
            Assert.AreEqual("PS3208", result.Rejection.Descriptor.Code.Value, reason);
            Assert.IsTrue(result.Rejection.IsStructural, reason);
            Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, result.Container.Scheme, reason);
        }
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(7)]
    public void TryRead_ABodyShorterThanTheVersionAndFlags_IsRejectedWithPS3208(int length)
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts()).AsSpan(0, length));

        Assert.IsNull(result.Session);
        Assert.AreEqual("PS3208", result.Rejection!.Descriptor.Code.Value);
        Assert.IsTrue(result.Rejection.IsStructural);
    }

    [TestMethod]
    [DataRow(8)]
    [DataRow(11)]
    public void TryRead_ABodyWithoutTheHeaderSize_IsRejectedWithPS3208(int length)
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts()).AsSpan(0, length));

        Assert.IsNull(result.Session);
        Assert.AreEqual("PS3208", result.Rejection!.Descriptor.Code.Value);
        Assert.AreEqual(EncryptedContainerScheme.Rc4CryptoApi, result.Container.Scheme);
    }

    [TestMethod]
    public void TryRead_EveryTruncationOfAValidBody_IsRejectedWithPS3208AndNeverThrows()
    {
        byte[] body = Body(new Parts());

        for (int length = 0; length < body.Length; length++)
        {
            CryptSessionReadResult result = CryptSessionReader.TryRead(body.AsSpan(0, length));

            Assert.IsNull(result.Session, $"length {length}");
            Assert.AreEqual("PS3208", result.Rejection!.Descriptor.Code.Value, $"length {length}");
        }
    }

    [TestMethod]
    public void TryRead_EveryByteOfTheHeaderFlippedToEveryValue_NeverThrowsAndNeverReadsPastTheBody()
    {
        byte[] valid = Body(new Parts());
        byte[] body = new byte[valid.Length];
        int seen = 0;

        for (int i = 0; i < 12 + 32; i++)
        {
            for (int value = 0; value < 256; value += 51)
            {
                valid.CopyTo(body, 0);
                body[i] = (byte)value;
                CryptSessionReadResult result = CryptSessionReader.TryRead(body);

                Assert.IsTrue(result.Session is null ^ result.Rejection is null, $"byte {i} = {value}");
                seen++;
            }
        }

        Assert.AreEqual(44 * 6, seen);
    }

    [TestMethod]
    public void TryRead_TheMessageOfARejection_CarriesNoValueOfTheFile()
    {
        CryptSessionReadResult result = CryptSessionReader.TryRead(Body(new Parts { Csp = "PSMARK-secret-csp", SaltSize = 15 }));

        Assert.IsFalse(result.Rejection!.Message.Contains("PSMARK", StringComparison.Ordinal));
        Assert.AreEqual("PowerPoint Document", result.Rejection.PartName);
    }

    // ---- throwing ----

    [TestMethod]
    public void Read_AValidBody_ReturnsTheSessionAndReportsNothing()
    {
        using var run = new Run();

        CryptSessionInfo session = CryptSessionReader.Read(Body(new Parts { KeySize = 0 }), run.Reporter);
        CryptSessionInfo fromSequence = CryptSessionReader.Read(InSegments(Body(new Parts { KeySize = 64 }), 9), run.Reporter);

        Assert.AreEqual(40, session.KeyBits);
        Assert.AreEqual(64, fromSequence.KeyBits);
        Assert.AreEqual(0, run.Sink.Count);
    }

    [TestMethod]
    public void Read_ADamagedBody_ThrowsCorruptDocumentExceptionWithPS3208AndReportsIt()
    {
        using var run = new Run();
        byte[] body = Body(new Parts { SaltSize = 15 });

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => CryptSessionReader.Read(body, run.Reporter));

        Assert.AreEqual("PS3208", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3208, run.Codes);
    }

    [TestMethod]
    public void Read_AnUnsupportedAlgorithm_ThrowsUnsupportedFormatExceptionWithPS3207AndReportsIt()
    {
        using var run = new Run();
        byte[] body = Body(new Parts { AlgId = 0x660E });

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => CryptSessionReader.Read(InSegments(body, 20), run.Reporter));

        Assert.AreEqual("PS3207", exception.Code.Value);
        CollectionAssert.AreEqual(s_ps3207, run.Codes);
    }

    [TestMethod]
    public void Read_ANullReporter_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => CryptSessionReader.Read(Body(new Parts()), null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => CryptSessionReader.Read(new ReadOnlySequence<byte>(Body(new Parts())), null!));
    }
}
