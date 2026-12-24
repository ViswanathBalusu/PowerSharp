using System.Formats.Cbor;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Tests.Binding;

/// <summary>Tests of the data hash binding and the time-stamp hook (T40.22.05, FR-ENH-167).</summary>
[TestClass]
public sealed class DataHashBindingTests
{
    private const int Offset = 100;
    private const int Reserved = 4096;
    private const int SuffixLength = 300;

    private static readonly DateTimeOffset s_clock = new(2026, 12, 11, 9, 30, 15, TimeSpan.Zero);
    private static readonly ClaimGeneratorInfo s_generator = new("PowerSharp", "1.2.3");
    private static readonly Lazy<X509Certificate2> s_certificate = new(CreateCertificate);

    [TestMethod]
    public void Placeholder_HasExactlyTheReservedSize_AndIsWellFormed()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());

        byte[] placeholder = binding.CreatePlaceholder();

        Assert.HasCount(Reserved, placeholder);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(placeholder, out DataHashAssertion? assertion));
        Assert.IsTrue(assertion.Hash.Span.SequenceEqual(new byte[32]), "the placeholder holds an all-zero hash");
    }

    [TestMethod]
    public void Exclusion_IsExactlyTheReservedRange_AndTheAssertionRecordsIt()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());
        byte[] output = CreateOutput(binding);

        byte[] store = binding.Complete(output);

        Assert.AreEqual(Offset, binding.Exclusion.Start);
        Assert.AreEqual(Reserved, binding.Exclusion.Length);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));
        DataHashRange range = Assert.ContainsSingle(assertion.Exclusions);
        Assert.AreEqual(Offset, range.Start);
        Assert.AreEqual(Reserved, range.Length);
        Assert.AreEqual("sha256", assertion.Algorithm);
        Assert.AreEqual(DataHashBinding.DefaultName, assertion.Name);

        // The assertion box as written: the C2PA field names and a zero-filled pad.
        CborValue content = ReadHashAssertionContent(store);
        Assert.IsTrue(content.TryGetValue("pad", out CborValue? pad));
        Assert.IsTrue(pad.ByteStringValue.Span.IndexOfAnyExcept((byte)0) < 0);

        // The hash is the SHA-256 of the bytes before and after the range, and nothing else.
        byte[] expected = SHA256.HashData([.. output[..Offset], .. output[(Offset + Reserved)..]]);
        Assert.IsTrue(assertion.Hash.Span.SequenceEqual(expected));
    }

    [TestMethod]
    public void Verify_RecomputesTheHash_AndPasses_ForSpanAndStream()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());
        byte[] output = CreateOutput(binding);
        byte[] store = binding.Complete(output);
        store.CopyTo(output, Offset);

        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));

        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(output));
        using var stream = new MemoryStream(output);
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(stream));
        using var forwardOnly = new ForwardOnlyStream(output);
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(forwardOnly));
    }

    [TestMethod]
    public void Complete_FromStream_GivesTheSameStoreAsFromTheBuffer()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());
        byte[] output = CreateOutput(binding);

        byte[] fromSpan = binding.Complete(output);
        using var stream = new MemoryStream(output);
        byte[] fromStream = binding.Complete(stream);
        using var forwardOnly = new ForwardOnlyStream(output);
        byte[] fromForwardOnly = binding.Complete(forwardOnly);

        CollectionAssert.AreEqual(fromSpan, fromStream);
        CollectionAssert.AreEqual(fromSpan, fromForwardOnly);
    }

    [TestMethod]
    public void Verify_AfterTamperingOutsideTheRange_Fails()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());
        byte[] output = CreateOutput(binding);
        byte[] store = binding.Complete(output);
        store.CopyTo(output, Offset);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));

        // The first byte, the byte just before the range, the byte just after it and the last byte: every one counts.
        foreach (int position in new[] { 0, Offset - 1, Offset + Reserved, output.Length - 1 })
        {
            byte[] tampered = [.. output];
            tampered[position] ^= 0x01;

            Assert.AreEqual(DataHashStatus.HashMismatch, assertion.Verify(tampered), $"byte {position}");
            using var stream = new MemoryStream(tampered);
            Assert.AreEqual(DataHashStatus.HashMismatch, assertion.Verify(stream), $"byte {position} (stream)");
        }

        // Appending or removing bytes at the end changes the hash too (and cutting into the range is not a valid file).
        Assert.AreEqual(DataHashStatus.HashMismatch, assertion.Verify([.. output, 0]));
        Assert.AreEqual(DataHashStatus.HashMismatch, assertion.Verify(output.AsSpan(0, output.Length - 1)));
        Assert.AreEqual(DataHashStatus.InvalidExclusions, assertion.Verify(output.AsSpan(0, Offset + Reserved - 1)));
    }

    [TestMethod]
    public void Tampering_InsideTheRange_LeavesTheDataHashValid_ButBreaksTheSignature()
    {
        var signer = new X509ProvenanceSigner(s_certificate.Value);
        DataHashBinding binding = CreateBinding(signer);
        byte[] output = CreateOutput(binding);
        byte[] store = binding.Complete(output);
        store.CopyTo(output, Offset);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(output));
        Assert.IsTrue(VerifyClaimSignature(output.AsSpan(Offset, Reserved).ToArray()), "the untouched store verifies");

        // Flip one byte inside the claim: the hash binding does not look there, the claim signature does.
        (byte[] claim, _) = ReadActive(store);
        int claimStart = output.AsSpan().IndexOf(claim);
        Assert.IsGreaterThanOrEqualTo(Offset, claimStart);
        byte[] tampered = [.. output];
        tampered[claimStart + (claim.Length / 2)] ^= 0x01;

        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(tampered));
        Assert.IsFalse(VerifyClaimSignature(tampered.AsSpan(Offset, Reserved).ToArray()));
    }

    [TestMethod]
    public void Complete_FillsExactlyTheReservedSize_ForEverySizeIncludingTheCborLengthGaps()
    {
        // A pad of 24 bytes takes 26 bytes in CBOR, so no pad takes 25; the same at 255/256, and a pad entry is never
        // smaller than 5 bytes. Walk over a range of sizes to meet every one of these cases.
        IProvenanceSigner signer = CreateFakeSigner();
        int minimum = FindMinimumReservedSize(signer);

        for (int size = minimum; size < minimum + 320; size++)
        {
            DataHashBinding binding = CreateBinding(signer, reserved: size);
            byte[] output = CreateOutput(binding);

            byte[] placeholder = binding.CreatePlaceholder();
            byte[] store = binding.Complete(output);
            store.CopyTo(output, Offset);

            Assert.HasCount(size, placeholder, $"placeholder for {size}");
            Assert.HasCount(size, store, $"store for {size}");
            Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion), $"parse {size}");
            Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(output), $"verify {size}");
        }
    }

    [TestMethod]
    public void Complete_WithAReservationThatIsTooSmall_FailsClearly()
    {
        IProvenanceSigner signer = CreateFakeSigner();
        int minimum = FindMinimumReservedSize(signer);

        DataHashBinding tooSmall = CreateBinding(signer, reserved: minimum - 1);
        byte[] output = CreateOutput(CreateBinding(signer));

        InvalidOperationException fromPlaceholder = Assert.ThrowsExactly<InvalidOperationException>(() => tooSmall.CreatePlaceholder());
        InvalidOperationException fromComplete = Assert.ThrowsExactly<InvalidOperationException>(() => tooSmall.Complete(output));
        foreach (InvalidOperationException ex in new[] { fromPlaceholder, fromComplete })
        {
            StringAssert.Contains(ex.Message, "reserved", StringComparison.Ordinal);
            StringAssert.Contains(ex.Message, minimum.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
        }
    }

    [TestMethod]
    public void Complete_WithFixedClockAndSigner_IsDeterministic()
    {
        byte[] first = Run();
        byte[] second = Run();

        CollectionAssert.AreEqual(first, second);

        byte[] Run()
        {
            DataHashBinding binding = CreateBinding(CreateFakeSigner(), timestampClient: new FakeTimestampClient());
            return binding.Complete(CreateOutput(binding));
        }
    }

    // The store is built more than once. An action without a time gets that of the signature, however long the signature takes.
    [TestMethod]
    public void Complete_WhileTheClockGoesOn_UsesOneTime()
    {
        var manifest = new ProvenanceManifest(
            SHA256.HashData([7]), [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation)])], "deck.pdf", s_generator);
        var options = new DataHashBindingOptions { TimeProvider = new RunningTimeProvider(s_clock) };
        var binding = new DataHashBinding(manifest, CreateFakeSigner(), Offset, Reserved, options);
        byte[] output = CreateOutput(binding);

        byte[] store = binding.Complete(output);

        store.CopyTo(output, Offset);
        Assert.HasCount(Reserved, store);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(output));
    }

    [TestMethod]
    public void TimestampClient_AddsTheTokenToTheUnprotectedHeader_AsSigTst2()
    {
        var client = new FakeTimestampClient();
        DataHashBinding binding = CreateBinding(CreateFakeSigner(), timestampClient: client);
        byte[] output = CreateOutput(binding);

        byte[] store = binding.Complete(output);

        Assert.HasCount(Reserved, store);
        TimestampRequest request = Assert.ContainsSingle(client.Requests);
        (byte[] claim, CborValue cose) = ReadActive(store);
        IReadOnlyList<CborValue> items = cose.TagContent.Items;
        Assert.IsTrue(items[1].TryGetValue("sigTst2", out CborValue? container));
        Assert.IsTrue(container.TryGetValue("tstTokens", out CborValue? tokens));
        CborValue token = Assert.ContainsSingle(tokens.Items);
        Assert.IsTrue(token.TryGetValue("val", out CborValue? value));
        CollectionAssert.AreEqual(FakeTimestampClient.Token, value.ByteStringValue.ToArray());
        Assert.IsFalse(items[1].TryGetValue("sigTst", out _), "the deprecated version 1 header is not written");

        // The stamped value: SHA-256 of the Sig_structure with context "CounterSignature" over the serialized signature bstr.
        byte[] protectedHeader = items[0].ByteStringValue.ToArray();
        byte[] signature = items[3].ByteStringValue.ToArray();
        var signatureBstr = new CborWriter(CborConformanceMode.Ctap2Canonical);
        signatureBstr.WriteByteString(signature);
        var structure = new CborWriter(CborConformanceMode.Ctap2Canonical);
        structure.WriteStartArray(4);
        structure.WriteTextString("CounterSignature");
        structure.WriteByteString(protectedHeader);
        structure.WriteByteString([]);
        structure.WriteByteString(signatureBstr.Encode());
        structure.WriteEndArray();
        Assert.AreEqual(HashAlgorithmName.SHA256, request.HashAlgorithm);
        Assert.AreEqual("2.16.840.1.101.3.4.2.1", request.HashAlgorithmOid);
        CollectionAssert.AreEqual(SHA256.HashData(structure.Encode()), request.MessageImprint.ToArray());
        Assert.IsGreaterThan(0, claim.Length);
    }

    [TestMethod]
    public void WithoutATimestampClient_TheSignatureHasNoTimestampHeader()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());
        byte[] store = binding.Complete(CreateOutput(binding));

        (_, CborValue cose) = ReadActive(store);

        Assert.IsFalse(cose.TagContent.Items[1].TryGetValue("sigTst2", out _));
        Assert.IsFalse(cose.TagContent.Items[1].TryGetValue("sigTst", out _));
        Assert.AreEqual(CborKind.Null, cose.TagContent.Items[2].Kind, "the claim is the detached payload");
    }

    [TestMethod]
    public void TimestampClient_IsNotCalled_ForThePlaceholder()
    {
        var client = new FakeTimestampClient();
        DataHashBinding binding = CreateBinding(CreateFakeSigner(), timestampClient: client);

        _ = binding.CreatePlaceholder();

        Assert.IsEmpty(client.Requests);
    }

    [TestMethod]
    [DataRow(ProvenanceSigningAlgorithm.ES384, 96)]
    [DataRow(ProvenanceSigningAlgorithm.ES512, 132)]
    [DataRow(ProvenanceSigningAlgorithm.PS384, 256)]
    public void TimestampRequest_UsesTheHashOfTheSignatureAlgorithm(ProvenanceSigningAlgorithm algorithm, int signatureLength)
    {
        var client = new FakeTimestampClient();
        IProvenanceSigner signer = CreateFakeSigner(algorithm, signatureLength);
        DataHashBinding binding = CreateBinding(signer, timestampClient: client);

        _ = binding.Complete(CreateOutput(binding));

        TimestampRequest request = Assert.ContainsSingle(client.Requests);
        (HashAlgorithmName name, int length) = algorithm switch
        {
            ProvenanceSigningAlgorithm.ES384 or ProvenanceSigningAlgorithm.PS384 => (HashAlgorithmName.SHA384, 48),
            _ => (HashAlgorithmName.SHA512, 64),
        };
        Assert.AreEqual(name, request.HashAlgorithm);
        Assert.AreEqual(length, request.MessageImprint.Length);
    }

    [TestMethod]
    public void TimestampClient_ReturningNoDerSequence_IsRejected()
    {
        foreach (byte[] token in new byte[][] { [], [0x30], [0x04, 0x01, 0x00] })
        {
            DataHashBinding binding = CreateBinding(CreateFakeSigner(), timestampClient: new FakeTimestampClient(token));

            _ = Assert.ThrowsExactly<InvalidOperationException>(() => binding.Complete(CreateOutput(binding)));
        }
    }

    [TestMethod]
    public void CreateClaimSigner_WithAClient_TimestampsTheSignature()
    {
        var client = new FakeTimestampClient();
        ClaimSigner signer = CoseSign1.CreateClaimSigner(CreateFakeSigner(), client);

        byte[] cose = signer("a claim"u8);

        CborValue decoded = CborCodec.Decode(cose);
        Assert.IsTrue(decoded.TagContent.Items[1].TryGetValue("sigTst2", out _));
        _ = Assert.ContainsSingle(client.Requests);
        Assert.IsFalse(CborCodec.Decode(CoseSign1.CreateClaimSigner(CreateFakeSigner())("a claim"u8)).TagContent.Items[1].TryGetValue("sigTst2", out _));
    }

    [TestMethod]
    public void Binding_WithIngredientManifest_FillsOnlyTheActiveManifest()
    {
        ProvenanceManifest manifest = CreateManifestWithIngredient();
        IProvenanceSigner signer = CreateFakeSigner();
        var client = new FakeTimestampClient();
        var binding = new DataHashBinding(manifest, signer, Offset, 8000, new DataHashBindingOptions { TimeProvider = new FixedTimeProvider(s_clock), TimestampClient = client });
        byte[] output = CreateOutput(binding);

        byte[] store = binding.Complete(output);
        store.CopyTo(output, Offset);

        Assert.HasCount(8000, store);
        JumbfBox root = JumbfReader.ReadSingle(store);
        Assert.HasCount(2, root.Children);
        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(output));

        // The ingredient manifest has no data hash assertion of its own and carries no pad.
        Assert.IsFalse(root.Children[0].TryGetChildByLabel("c2pa.assertions", out JumbfBox ingredientAssertions)
            && ingredientAssertions.TryGetChildByLabel(DataHashBinding.AssertionLabel, out _));
        Assert.IsTrue(ReadCose(root.Children[1]).TagContent.Items[1].TryGetValue("pad", out _));
        Assert.IsFalse(ReadCose(root.Children[0]).TagContent.Items[1].TryGetValue("pad", out _));
    }

    [TestMethod]
    public void Exclusion_CanCoverTheWrapperOfTheEmbeddingFormat()
    {
        // A format that wraps the store (APP11 headers in JPEG, for example) excludes the wrapper as well.
        const int WrapperBefore = 8;
        const int WrapperAfter = 4;
        var options = new DataHashBindingOptions
        {
            TimeProvider = new FixedTimeProvider(s_clock),
            Exclusion = new DataHashRange(Offset - WrapperBefore, Reserved + WrapperBefore + WrapperAfter),
        };
        var binding = new DataHashBinding(CreateManifest(), CreateFakeSigner(), Offset, Reserved, options);
        byte[] output = CreateOutput(binding);

        byte[] store = binding.Complete(output);
        store.CopyTo(output, Offset);

        Assert.IsTrue(DataHashAssertion.TryReadFromManifestStore(store, out DataHashAssertion? assertion));
        Assert.AreEqual(Offset - WrapperBefore, Assert.ContainsSingle(assertion.Exclusions).Start);
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(output));
        byte[] wrapperTampered = [.. output];
        wrapperTampered[Offset - 1] ^= 0xFF;
        wrapperTampered[Offset + Reserved + 1] ^= 0xFF;
        Assert.AreEqual(DataHashStatus.Valid, assertion.Verify(wrapperTampered));
        byte[] outsideTampered = [.. output];
        outsideTampered[Offset - WrapperBefore - 1] ^= 0xFF;
        Assert.AreEqual(DataHashStatus.HashMismatch, assertion.Verify(outsideTampered));
    }

    [TestMethod]
    public void Constructor_RejectsWhatCannotWork()
    {
        ProvenanceManifest manifest = CreateManifest();
        IProvenanceSigner signer = CreateFakeSigner();
        ProvenanceManifest withBinding = new(
            SHA256.HashData([1]),
            [new CborAssertion(DataHashBinding.AssertionLabel, CborValue.CreateTextMap([]))],
            "x");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new DataHashBinding(null!, signer, 0, 100));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new DataHashBinding(manifest, null!, 0, 100));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DataHashBinding(manifest, signer, -1, 100));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new DataHashBinding(manifest, signer, 0, 0));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DataHashBinding(withBinding, signer, 0, 100));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DataHashBinding(manifest, signer, 50, 100, new DataHashBindingOptions { Exclusion = new DataHashRange(60, 100) }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DataHashBinding(manifest, signer, 50, 100, new DataHashBindingOptions { Exclusion = new DataHashRange(50, 99) }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new DataHashBinding(manifest, signer, 50, 100, new DataHashBindingOptions { Name = string.Empty }));
    }

    [TestMethod]
    public void ComputeHash_OfAnOutputThatEndsBeforeTheRange_Fails()
    {
        DataHashBinding binding = CreateBinding(CreateFakeSigner());

        _ = Assert.ThrowsExactly<ArgumentException>(() => binding.ComputeHash(new byte[Offset + Reserved - 1]));
        using var stream = new MemoryStream(new byte[Offset + Reserved - 1]);
        _ = Assert.ThrowsExactly<ArgumentException>(() => binding.ComputeHash(stream));
        _ = Assert.ThrowsExactly<ArgumentException>(() => binding.Complete(new byte[10]));
    }

    [TestMethod]
    public void Verify_ReportsUnsupportedAlgorithmsAndBadExclusions()
    {
        byte[] asset = new byte[100];
        DataHashAssertion Parse(string? algorithm, params (long Start, long Length)[] ranges)
        {
            List<KeyValuePair<string, CborValue>> entries =
            [
                new("exclusions", CborValue.CreateArray(ranges.Select(r => CborValue.CreateTextMap(
                [
                    new("start", CborValue.FromInteger(r.Start)),
                    new("length", CborValue.FromInteger(r.Length)),
                ])))),
                new("hash", CborValue.FromByteString(SHA256.HashData(asset))),
                new("pad", CborValue.FromByteString(ReadOnlyMemory<byte>.Empty)),
            ];
            if (algorithm is not null)
            {
                entries.Add(new("alg", CborValue.FromText(algorithm)));
            }

            Assert.IsTrue(DataHashAssertion.TryParse(CborValue.CreateTextMap(entries), out DataHashAssertion? parsed));
            return parsed;
        }

        Assert.AreEqual(DataHashStatus.Valid, Parse("sha256").Verify(asset), "no exclusions at all");
        Assert.AreEqual(DataHashStatus.UnsupportedAlgorithm, Parse(null).Verify(asset), "there is no default algorithm");
        Assert.AreEqual(DataHashStatus.UnsupportedAlgorithm, Parse("md5").Verify(asset));
        Assert.AreEqual(DataHashStatus.InvalidExclusions, Parse("sha256", (10, 20), (25, 5)).Verify(asset), "overlap");
        Assert.AreEqual(DataHashStatus.InvalidExclusions, Parse("sha256", (30, 5), (10, 5)).Verify(asset), "out of order");
        Assert.AreEqual(DataHashStatus.InvalidExclusions, Parse("sha256", (90, 20)).Verify(asset), "beyond the end");
        using var stream = new MemoryStream(asset);
        Assert.AreEqual(DataHashStatus.InvalidExclusions, Parse("sha256", (90, 20)).Verify(stream), "beyond the end (stream)");

        // Several ranges, in order, are hashed around: the digest of the rest.
        byte[] multi = [.. Enumerable.Range(0, 100).Select(static i => (byte)i)];
        byte[] rest = [.. multi[..10], .. multi[20..40], .. multi[50..]];
        var content = CborValue.CreateTextMap(
        [
            new("exclusions", CborValue.CreateArray(
            [
                CborValue.CreateTextMap([new("start", CborValue.FromInteger(10)), new("length", CborValue.FromInteger(10))]),
                CborValue.CreateTextMap([new("start", CborValue.FromInteger(40)), new("length", CborValue.FromInteger(10))]),
            ])),
            new("alg", CborValue.FromText("sha256")),
            new("hash", CborValue.FromByteString(SHA256.HashData(rest))),
            new("pad", CborValue.FromByteString(ReadOnlyMemory<byte>.Empty)),
        ]);
        Assert.IsTrue(DataHashAssertion.TryParse(content, out DataHashAssertion? multiple));
        Assert.AreEqual(DataHashStatus.Valid, multiple.Verify(multi));
        using var multiStream = new MemoryStream(multi);
        Assert.AreEqual(DataHashStatus.Valid, multiple.Verify(multiStream));
    }

    [TestMethod]
    public void TryParse_RejectsMalformedAssertions()
    {
        Assert.IsFalse(DataHashAssertion.TryParse(CborValue.FromText("x"), out _));
        Assert.IsFalse(DataHashAssertion.TryParse(CborValue.CreateTextMap([new("alg", CborValue.FromText("sha256"))]), out _), "no hash");
        Assert.IsFalse(DataHashAssertion.TryParse(
            CborValue.CreateTextMap(
            [
                new("hash", CborValue.FromByteString(new byte[32])),
                new("exclusions", CborValue.CreateArray([CborValue.CreateTextMap([new("start", CborValue.FromInteger(-1)), new("length", CborValue.FromInteger(1))])])),
            ]),
            out _));
        Assert.IsFalse(DataHashAssertion.TryReadFromManifestStore(new byte[] { 1, 2, 3 }, out _));
        byte[] withoutBinding = new ManifestStoreWriter(new FixedTimeProvider(s_clock)).Write(CreateManifest());
        Assert.IsFalse(DataHashAssertion.TryReadFromManifestStore(withoutBinding, out _), "a store without a data hash assertion");
    }

    private static int FindMinimumReservedSize(IProvenanceSigner signer)
    {
        // The store without padding: ask for a large reservation, then take what the unpadded store needs.
        for (int size = 500; size < 4000; size++)
        {
            DataHashBinding binding = CreateBinding(signer, reserved: size);
            try
            {
                _ = binding.CreatePlaceholder();
                _ = binding.Complete(CreateOutput(binding));
                return size;
            }
            catch (InvalidOperationException)
            {
            }
        }

        throw new InvalidOperationException("no size fits");
    }

    private static DataHashBinding CreateBinding(IProvenanceSigner signer, int reserved = Reserved, ITimestampClient? timestampClient = null)
    {
        return new DataHashBinding(
            CreateManifest(),
            signer,
            Offset,
            reserved,
            new DataHashBindingOptions { TimeProvider = new FixedTimeProvider(s_clock), TimestampClient = timestampClient });
    }

    private static ProvenanceManifest CreateManifest()
    {
        return new ProvenanceManifest(
            SHA256.HashData([7]),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock)])],
            "deck.pdf",
            s_generator);
    }

    private static ProvenanceManifest CreateManifestWithIngredient()
    {
        var parentManifest = new ProvenanceManifest(
            SHA256.HashData([20]),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock.AddDays(-1))])],
            "original.pptx",
            s_generator);
        var ingredient = new IngredientAssertion(IngredientRelationship.ParentOf) { Manifest = parentManifest };
        return new ProvenanceManifest(
            SHA256.HashData([21]),
            [new ActionsAssertion([ManifestAction.Opened(ingredient, s_clock), ManifestAction.Edited(DigitalSourceTypes.HumanEdits, s_clock.AddMinutes(1))]), ingredient],
            "deck.pdf",
            s_generator);
    }

    /// <summary>An output of a made-up format: 100 bytes, the reserved range with the placeholder, and 300 more bytes.</summary>
    private static byte[] CreateOutput(DataHashBinding binding)
    {
        byte[] placeholder = binding.CreatePlaceholder();
        int end = (int)binding.Exclusion.End;
        byte[] output = new byte[end + SuffixLength];
        for (int i = 0; i < output.Length; i++)
        {
            output[i] = (byte)((i * 31) + 7);
        }

        placeholder.CopyTo(output, (int)binding.ManifestOffset);
        return output;
    }

    private static FakeSigner CreateFakeSigner(ProvenanceSigningAlgorithm algorithm = ProvenanceSigningAlgorithm.ES256, int signatureLength = 64)
    {
        // A "certificate" is only checked for the DER SEQUENCE tag; the signature is a function of the data, so output is reproducible.
        byte[] certificate = [0x30, 0x0A, .. new byte[10]];
        return new FakeSigner(algorithm, [certificate], data =>
        {
            byte[] digest = SHA512.HashData(data);
            byte[] signature = new byte[signatureLength];
            for (int i = 0; i < signature.Length; i++)
            {
                signature[i] = digest[i % digest.Length];
            }

            return signature;
        });
    }

    private static CborValue ReadHashAssertionContent(byte[] store)
    {
        JumbfBox root = JumbfReader.ReadSingle(store);
        Assert.IsTrue(root.Children[^1].TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        Assert.IsTrue(assertions.TryGetChildByLabel(DataHashBinding.AssertionLabel, out JumbfBox box));
        Assert.IsTrue(box.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox cbor));
        return CborCodec.Decode(cbor.Payload);
    }

    private static (byte[] Claim, CborValue Cose) ReadActive(byte[] store)
    {
        JumbfBox active = JumbfReader.ReadSingle(store).Children[^1];
        Assert.IsTrue(active.TryGetChildByLabel(Claim.Label, out JumbfBox claimBox));
        Assert.IsTrue(claimBox.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox claim));
        return (claim.Payload.ToArray(), ReadCose(active));
    }

    private static CborValue ReadCose(JumbfBox manifest)
    {
        Assert.IsTrue(manifest.TryGetChildByLabel("c2pa.signature", out JumbfBox signatureBox));
        Assert.IsTrue(signatureBox.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox cbor));
        return CborCodec.Decode(cbor.Payload);
    }

    private static bool VerifyClaimSignature(byte[] store)
    {
        (byte[] claim, CborValue cose) = ReadActive(store);
        IReadOnlyList<CborValue> items = cose.TagContent.Items;
        var writer = new CborWriter(CborConformanceMode.Ctap2Canonical);
        writer.WriteStartArray(4);
        writer.WriteTextString("Signature1");
        writer.WriteByteString(items[0].ByteStringValue.Span);
        writer.WriteByteString([]);
        writer.WriteByteString(claim);
        writer.WriteEndArray();
        using ECDsa key = s_certificate.Value.GetECDsaPublicKey()!;
        return key.VerifyData(writer.Encode(), items[3].ByteStringValue.Span, HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    }

    private static X509Certificate2 CreateCertificate()
    {
        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var request = new CertificateRequest("CN=PowerSharp binding test", key, HashAlgorithmName.SHA256);
        return request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30));
    }

    private sealed class FakeTimestampClient(byte[]? token = null) : ITimestampClient
    {
        public static readonly byte[] Token = [0x30, 0x26, .. Enumerable.Range(1, 38).Select(static i => (byte)i)];

        public List<TimestampRequest> Requests { get; } = [];

        public byte[] GetTimestampToken(TimestampRequest request)
        {
            Requests.Add(request);
            return token ?? Token;
        }
    }

    private sealed class FakeSigner(ProvenanceSigningAlgorithm algorithm, ReadOnlyMemory<byte>[] chain, Func<byte[], byte[]> sign) : IProvenanceSigner
    {
        public ProvenanceSigningAlgorithm Algorithm { get; } = algorithm;

        public IReadOnlyList<ReadOnlyMemory<byte>> CertificateChain { get; } = chain;

        public byte[] Sign(ReadOnlySpan<byte> data)
        {
            return sign(data.ToArray());
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now.ToUniversalTime();
        }
    }

    // Every look at this clock is a second later than the one before.
    private sealed class RunningTimeProvider(DateTimeOffset start) : TimeProvider
    {
        private int _seconds;

        public override DateTimeOffset GetUtcNow()
        {
            return start.AddSeconds(_seconds++);
        }
    }

    /// <summary>A readable, non-seekable stream.</summary>
    private sealed class ForwardOnlyStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            return _inner.Read(buffer, offset, count);
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
