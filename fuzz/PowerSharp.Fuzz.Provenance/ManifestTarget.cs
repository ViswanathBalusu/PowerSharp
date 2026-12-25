// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Fuzz.Provenance;

/// <summary>
/// C2PA manifests of unknown origin (T40.37.06, spec 40 FR-ENH-408): the input is read as JUMBF boxes, as CBOR, as an image, a PDF file or a package with a manifest and as the sidecar of another file.
/// Whatever the bytes are, the answer is a result with a reason; no exception may leave the API, not even one of PowerSharp.
/// </summary>
internal sealed class ManifestTarget : IFuzzTarget
{
    private const string Item = "powersharp/provenance/manifest.c2pa";

    private static readonly byte[] s_asset = Encoding.ASCII.GetBytes("the file beside the manifest");

    // A fixed time, so that the same input gives the same verdict about certificates.
    private static readonly ProvenanceVerifierOptions s_options = new() { TimeProvider = new FixedTime() };

    /// <summary>Creates the target.</summary>
    /// <param name="signed">Further seeds, such as files with a valid signature, whose keys are not the same in two runs.</param>
    public ManifestTarget(params IEnumerable<byte[]> signed)
    {
        ArgumentNullException.ThrowIfNull(signed);
        byte[] store = Store();
        Seeds =
        [
            store,
            Png(store),
            Jpeg(store),
            Pdf(store),
            Package(store),
            CborCodec.Encode(CborValue.CreateTextMap([new("alg", CborValue.FromText("sha256")), new("hash", CborValue.FromByteString(new byte[32]))])),
            .. signed.Select(static file => new ReadOnlyMemory<byte>(file)),
        ];
    }

    /// <inheritdoc />
    public string Name => "c2pa-manifest";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; }

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary { get; } =
        ["jumb", "jumd", "cbor", "json", "bfdb", "bidb", "caBX", "c2pa", "c2pa.claim.v2", "c2pa.assertions", "c2pa.signature", "c2pa.hash.data", "c2pa.actions.v2", "self#jumbf=", "exclusions", "sha256", "pad",
            "/C2PA_Manifest", "stream\n", "PK\u0001\u0002", "PK\u0003\u0004", "PK\u0005\u0006", Item];

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ReadOnlyMemory<byte> data = input.ToArray();
        try
        {
            bool isJumbf = JumbfReader.TryRead(data, null, out IReadOnlyList<JumbfBox> boxes, out string? boxError);
            bool isCbor = CborCodec.TryDecode(data, null, out _, out string? itemError);
            Require(isJumbf == (boxError is null), "JUMBF: an error and a result do not go together.");
            Require(isCbor == (itemError is null), "CBOR: an error and a result do not go together.");
            VerificationResult embedded = ProvenanceVerifier.Verify(data, s_options);
            VerificationResult sidecar = ProvenanceVerifier.VerifySidecar(s_asset, data, s_options);
            Check(embedded);
            Check(sidecar);
            using (var file = new MemoryStream(data.ToArray(), writable: false))
            {
                VerificationResult streamed = ProvenanceVerifier.VerifyStream(file, s_options);
                Require(streamed.Status == embedded.Status && streamed.Location == embedded.Location && streamed.Reason == embedded.Reason, "A stream gives another result than its bytes.");
            }

            string outcome = string.Concat(isJumbf ? "jumbf " : string.Empty, isCbor ? "cbor " : string.Empty, embedded.Location.ToString(), " ", embedded.Status.ToString());
            return new FuzzRunResult(isJumbf ? boxes.Count : 0, outcome, string.Join('|', outcome, embedded.Reason, sidecar.Status.ToString(), sidecar.Reason, boxError, itemError));
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or InvalidOperationException { Source: nameof(ManifestTarget) }))
        {
            // The oracle accepts the exceptions of PowerSharp; here every one is a finding.
            throw new InvalidOperationException("An exception left the API for reading manifests: " + exception.GetType().Name + ".", exception);
        }
    }

    private static void Check(VerificationResult result)
    {
        Require(Enum.IsDefined(result.Status), "The status is not defined.");
        Require(result.Status != ManifestStatus.Invalid || !string.IsNullOrWhiteSpace(result.Reason), "An invalid manifest has no reason.");
        Require(result.Status == ManifestStatus.Valid || result.Trust != SignerTrust.Trusted, "A signer is trusted without a valid manifest.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message) { Source = nameof(ManifestTarget) };
        }
    }

    // A whole store. Its signature is wrong, because a key has no place in a seed.
    private static byte[] Store()
    {
        var manifest = new ProvenanceManifest(
            SHA256.HashData(s_asset),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.TrainedAlgorithmicMedia, FixedTime.Now)])],
            "chart.png",
            new ClaimGeneratorInfo("Image maker", "2.0"));
        return new ManifestStoreWriter(new FixedTime()).Write(manifest);
    }

    private static byte[] Png(byte[] store)
    {
        return [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. Chunk("IHDR", [0, 0, 0, 1, 0, 0, 0, 1, 8, 0, 0, 0, 0]), .. Chunk("caBX", store), .. Chunk("IEND", [])];

        static byte[] Chunk(string type, byte[] data)
        {
            byte[] chunk = [0, 0, 0, 0, .. Encoding.ASCII.GetBytes(type), .. data, 0, 0, 0, 0];
            BinaryPrimitives.WriteInt32BigEndian(chunk, data.Length);
            BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(data.Length + 8), Crc(chunk.AsSpan(4, data.Length + 4)));
            return chunk;
        }
    }

    // The CRC-32 of PNG and ZIP.
    private static uint Crc(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in data)
        {
            crc ^= value;
            for (int bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
        }

        return ~crc;
    }

    // The store in two segments; both repeat its header.
    private static byte[] Jpeg(byte[] store)
    {
        int first = store.Length / 2;
        return [0xFF, 0xD8, .. Segment(1, store[8..first]), .. Segment(2, store[first..]), 0xFF, 0xD9];

        byte[] Segment(byte sequence, byte[] part)
        {
            int length = 2 + 8 + 8 + part.Length;
            return [0xFF, 0xEB, (byte)(length >> 8), (byte)length, 0x4A, 0x50, 0, 1, 0, 0, 0, sequence, .. store[..8], .. part];
        }
    }

    private static byte[] Pdf(byte[] store)
    {
        return [.. "%PDF-1.7\n1 0 obj\n<</Type/Filespec/AFRelationship/C2PA_Manifest/EF<</F 2 0 R>>>>\nendobj\n2 0 obj\n<</Length "u8, .. Encoding.ASCII.GetBytes(store.Length.ToString(CultureInfo.InvariantCulture)),
            .. ">>\nstream\n"u8, .. store, .. "\nendstream\nendobj\n%%EOF"u8];
    }

    // An archive with this one entry, stored.
    private static byte[] Package(byte[] store)
    {
        byte[] name = Encoding.ASCII.GetBytes(Item);
        byte[] fields = new byte[26];
        fields[0] = 20;
        BinaryPrimitives.WriteUInt32LittleEndian(fields.AsSpan(10), Crc(store));
        BinaryPrimitives.WriteInt32LittleEndian(fields.AsSpan(14), store.Length);
        BinaryPrimitives.WriteInt32LittleEndian(fields.AsSpan(18), store.Length);
        BinaryPrimitives.WriteInt32LittleEndian(fields.AsSpan(22), name.Length);
        byte[] local = [.. "PK\u0003\u0004"u8, .. fields, .. name, .. store];
        byte[] central = [.. "PK\u0001\u0002"u8, 20, 0, .. fields, .. new byte[14], .. name];
        byte[] end = [.. "PK\u0005\u0006"u8, 0, 0, 0, 0, 1, 0, 1, 0, .. new byte[10]];
        BinaryPrimitives.WriteInt32LittleEndian(end.AsSpan(12), central.Length);
        BinaryPrimitives.WriteInt32LittleEndian(end.AsSpan(16), local.Length);
        return [.. local, .. central, .. end];
    }

    private sealed class FixedTime : TimeProvider
    {
        internal static DateTimeOffset Now { get; } = new(2026, 12, 11, 9, 30, 15, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow()
        {
            return Now;
        }
    }
}
