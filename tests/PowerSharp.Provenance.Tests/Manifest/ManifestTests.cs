using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PowerSharp.Provenance.Cbor;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;

namespace PowerSharp.Provenance.Tests.Manifest;

/// <summary>Tests of the C2PA manifest model and manifest store writer (T40.22.03, FR-ENH-160).</summary>
[TestClass]
public sealed class ManifestTests
{
    private static readonly DateTimeOffset s_clock = new(2026, 12, 11, 9, 30, 15, 987, TimeSpan.FromHours(2));
    private static readonly ClaimGeneratorInfo s_generator = new("PowerSharp", "1.2.3");

    private static readonly string[] s_expectedUrls =
    [
        "self#jumbf=c2pa.assertions/c2pa.actions.v2",
        "self#jumbf=c2pa.assertions/c2pa.ingredient.v3",
        "self#jumbf=c2pa.assertions/stds.schema-org.CreativeWork",
    ];

    private static readonly string?[] s_expectedLabels = ["c2pa.actions.v2", "c2pa.ingredient.v3", "c2pa.ingredient.v3__1", "c2pa.ingredient.v3__2"];

    [TestMethod]
    public void BuildStore_SimpleManifest_MatchesTheStructureSnapshot()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();
        byte[] bytes = CreateWriter().Write(manifest);

        // Read back from the bytes, not from the in-memory tree, so the snapshot is what a reader sees.
        JumbfBox store = JumbfReader.ReadSingle(bytes);

        string expected = string.Join(
            "\n",
            "jumb[c2pa] 'c2pa'",
            "  jumb[c2ma] '" + manifest.Label + "'",
            "    jumb[c2as] 'c2pa.assertions'",
            "      jumb[cbor] 'c2pa.actions.v2'",
            "        cbor",
            "      jumb[json] 'stds.schema-org.CreativeWork'",
            "        json",
            "    jumb[c2cl] 'c2pa.claim.v2'",
            "      cbor",
            "    jumb[c2cs] 'c2pa.signature'",
            "      cbor",
            string.Empty);
        Assert.AreEqual(expected, RenderTree(store));
    }

    [TestMethod]
    public void BuildStore_SuperboxDescriptions_AreRequestableAndUseTheC2paContentTypes()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();
        JumbfBox store = JumbfReader.ReadSingle(CreateWriter().Write(manifest));

        Assert.AreEqual(new Guid("63327061-0011-0010-8000-00AA00389B71"), store.Description!.TypeUuid);
        Assert.IsTrue(store.Description.Requestable);
        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.AreEqual(new Guid("63326D61-0011-0010-8000-00AA00389B71"), manifestBox.Description!.TypeUuid);
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertionStore));
        Assert.AreEqual(new Guid("63326173-0011-0010-8000-00AA00389B71"), assertionStore.Description!.TypeUuid);
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.claim.v2", out JumbfBox claim));
        Assert.AreEqual(new Guid("6332636C-0011-0010-8000-00AA00389B71"), claim.Description!.TypeUuid);
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.signature", out JumbfBox signature));
        Assert.AreEqual(new Guid("63326373-0011-0010-8000-00AA00389B71"), signature.Description!.TypeUuid);
        Assert.IsTrue(assertionStore.TryGetChildByLabel("c2pa.actions.v2", out JumbfBox actions));
        Assert.AreEqual(JumbfContentTypes.Cbor, actions.Description!.TypeUuid);
        Assert.IsTrue(assertionStore.TryGetChildByLabel("stds.schema-org.CreativeWork", out JumbfBox work));
        Assert.AreEqual(JumbfContentTypes.Json, work.Description!.TypeUuid);
    }

    [TestMethod]
    public void Write_WithFixedClockAndSigner_IsDeterministic()
    {
        byte[] first = CreateWriter().Write(CreateNestedManifest());
        byte[] second = CreateWriter().Write(CreateNestedManifest());

        CollectionAssert.AreEqual(first, second);

        // Golden digest: a change in the box layout, CBOR keys, derivation of identifiers or hashing shows up here.
        Assert.AreEqual(GoldenNestedStoreSha256, Convert.ToHexString(SHA256.HashData(first)));
    }

    [TestMethod]
    public void Write_ActionsWithoutATime_UseTheInjectedClock()
    {
        ProvenanceManifest manifest = new(
            Hash(7),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation)])],
            claimGenerator: s_generator);

        byte[] at0 = new ManifestStoreWriter(new FixedTimeProvider(s_clock), FixedSigner).Write(manifest);
        byte[] at1 = new ManifestStoreWriter(new FixedTimeProvider(s_clock.AddSeconds(1)), FixedSigner).Write(manifest);

        CollectionAssert.AreNotEqual(at0, at1);
        CborValue action = ReadActions(at0, manifest.Label)[0];
        Assert.IsTrue(action.TryGetValue("when", out CborValue? when));
        Assert.AreEqual(CborKind.Tag, when.Kind);
        Assert.AreEqual(0UL, when.TagNumber);
        Assert.AreEqual("2026-12-11T07:30:15Z", when.TagContent.TextValue);
    }

    [TestMethod]
    public void Claim_HasTheV2FieldsAndTheGeneratorInfo()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();
        CborValue claim = ReadClaim(CreateWriter().Write(manifest), manifest.Label);

        Assert.AreEqual(manifest.InstanceId, Text(claim, "instanceID"));
        Assert.AreEqual("self#jumbf=c2pa.signature", Text(claim, "signature"));
        Assert.AreEqual("sha256", Text(claim, "alg"));
        Assert.AreEqual("deck.pdf", Text(claim, "dc:title"));
        Assert.IsTrue(claim.TryGetValue("claim_generator_info", out CborValue? info));
        Assert.AreEqual("PowerSharp", Text(info, "name"));
        Assert.AreEqual("1.2.3", Text(info, "version"));
        Assert.IsFalse(claim.TryGetValue("claim_generator", out _), "v2 claims carry claim_generator_info only");
        Assert.IsFalse(claim.TryGetValue("assertions", out _), "v2 claims list created_assertions, not assertions");
        Assert.IsTrue(claim.TryGetValue("created_assertions", out CborValue? created));
        Assert.HasCount(2, created.Items);
        Assert.AreEqual("PowerSharp/1.2.3", s_generator.UserAgent);
    }

    [TestMethod]
    public void DefaultClaimGenerator_IsPowerSharpAndTheAssemblyVersion()
    {
        Version? version = typeof(ClaimGeneratorInfo).Assembly.GetName().Version;

        Assert.AreEqual("PowerSharp", ClaimGeneratorInfo.Default.Name);
        Assert.AreEqual(version?.ToString(3), ClaimGeneratorInfo.Default.Version);
        Assert.AreEqual("PowerSharp/" + version?.ToString(3), ClaimGeneratorInfo.Default.UserAgent);
        Assert.AreSame(ClaimGeneratorInfo.Default, new ProvenanceManifest(Hash(1)).ClaimGenerator);
    }

    [TestMethod]
    public void Claim_AssertionReferences_AreSha256OfTheSuperboxContentsComputedFromRawBytes()
    {
        ProvenanceManifest manifest = CreateNestedManifest();
        byte[] bytes = CreateWriter().Write(manifest);
        CborValue claim = ReadClaim(bytes, manifest.Label);

        Assert.IsTrue(claim.TryGetValue("created_assertions", out CborValue? created));
        Assert.HasCount(3, created.Items);
        foreach (CborValue reference in created.Items)
        {
            AssertHashedUriMatchesRawBytes(bytes, manifest.Label, reference);
        }

        string[] urls = [.. created.Items.Select(static r => Text(r, "url"))];
        CollectionAssert.AreEqual(s_expectedUrls, urls);
    }

    [TestMethod]
    public void Claim_HashCoversTheDescriptionBoxButNotTheSuperboxHeader()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();
        byte[] bytes = CreateWriter().Write(manifest);
        CborValue claim = ReadClaim(bytes, manifest.Label);
        Assert.IsTrue(claim.TryGetValue("created_assertions", out CborValue? created));
        Assert.IsTrue(created.Items[0].TryGetValue("hash", out CborValue? hash));

        Assert.IsTrue(TryFindRaw(bytes, 0, bytes.Length, ["c2pa", manifest.Label, "c2pa.assertions", "c2pa.actions.v2"], 0, out int start, out int end));
        byte[] withHeader = SHA256.HashData(bytes.AsSpan(start - 8, end - start + 8));
        byte[] contents = SHA256.HashData(bytes.AsSpan(start, end - start));

        CollectionAssert.AreEqual(contents, hash.ByteStringValue.ToArray());
        CollectionAssert.AreNotEqual(withHeader, hash.ByteStringValue.ToArray());

        // The contents start with the description box.
        Assert.AreEqual(JumbfBoxTypes.Description, BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(start + 4)));
    }

    [TestMethod]
    public void Ingredient_WithItsOwnManifest_IsStoredBeforeTheActiveManifestAndReferencedByHash()
    {
        ProvenanceManifest manifest = CreateNestedManifest(out ProvenanceManifest ingredientManifest);
        byte[] bytes = CreateWriter().Write(manifest);
        JumbfBox store = JumbfReader.ReadSingle(bytes);

        // Ingredient manifest first, the active manifest last.
        Assert.HasCount(2, store.Children);
        Assert.AreEqual(ingredientManifest.Label, store.Children[0].Label);
        Assert.AreEqual(manifest.Label, store.Children[1].Label);
        Assert.AreNotEqual(manifest.Label, ingredientManifest.Label);

        // The ingredient manifest is complete and signed on its own.
        JumbfBox nested = store.Children[0];
        Assert.IsTrue(nested.TryGetChildByLabel("c2pa.assertions", out _));
        Assert.IsTrue(nested.TryGetChildByLabel("c2pa.claim.v2", out _));
        Assert.IsTrue(nested.TryGetChildByLabel("c2pa.signature", out _));
        CborValue nestedClaim = ReadClaim(bytes, ingredientManifest.Label);
        Assert.AreEqual(ingredientManifest.InstanceId, Text(nestedClaim, "instanceID"));

        // The ingredient assertion points at it by URI and hash, and at its claim signature.
        CborValue ingredient = ReadAssertion(bytes, manifest.Label, "c2pa.ingredient.v3");
        Assert.AreEqual("parentOf", Text(ingredient, "relationship"));
        Assert.AreEqual("original.pptx", Text(ingredient, "dc:title"), "the title falls back to the manifest's");
        Assert.AreEqual("application/vnd.openxmlformats-officedocument.presentationml.presentation", Text(ingredient, "dc:format"));
        Assert.AreEqual(ingredientManifest.InstanceId, Text(ingredient, "instanceID"));
        Assert.IsTrue(ingredient.TryGetValue("activeManifest", out CborValue? active));
        Assert.AreEqual("self#jumbf=/c2pa/" + ingredientManifest.Label, Text(active, "url"));
        AssertHashedUriMatchesRawBytes(bytes, manifest.Label, active);
        Assert.IsTrue(ingredient.TryGetValue("claimSignature", out CborValue? signature));
        Assert.AreEqual("self#jumbf=/c2pa/" + ingredientManifest.Label + "/c2pa.signature", Text(signature, "url"));
        AssertHashedUriMatchesRawBytes(bytes, manifest.Label, signature);
    }

    [TestMethod]
    public void Actions_CreatedAndEdited_CarryDigitalSourceTypeAndSoftwareAgent()
    {
        var ai = new ClaimGeneratorInfo("Slide Model", "9");
        ProvenanceManifest manifest = new(
            Hash(3),
            [
                new ActionsAssertion(
                [
                    ManifestAction.Created(DigitalSourceTypes.TrainedAlgorithmicMedia, s_clock, ai, "Generated slide"),
                    ManifestAction.Edited(DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia, s_clock.AddMinutes(5)),
                ]),
            ],
            claimGenerator: s_generator);

        IReadOnlyList<CborValue> actions = ReadActions(CreateWriter().Write(manifest), manifest.Label);

        Assert.HasCount(2, actions);
        Assert.AreEqual("c2pa.created", Text(actions[0], "action"));
        Assert.AreEqual("http://cv.iptc.org/newscodes/digitalsourcetype/trainedAlgorithmicMedia", Text(actions[0], "digitalSourceType"));
        Assert.AreEqual("Generated slide", Text(actions[0], "description"));
        Assert.IsTrue(actions[0].TryGetValue("softwareAgent", out CborValue? agent));
        Assert.AreEqual("Slide Model", Text(agent, "name"));
        Assert.AreEqual("c2pa.edited", Text(actions[1], "action"));
        Assert.AreEqual("http://cv.iptc.org/newscodes/digitalsourcetype/compositeWithTrainedAlgorithmicMedia", Text(actions[1], "digitalSourceType"));
        Assert.IsTrue(actions[1].TryGetValue("softwareAgent", out CborValue? defaultAgent));
        Assert.AreEqual("PowerSharp", Text(defaultAgent, "name"), "an action without an agent names the claim generator");
        Assert.IsTrue(actions[1].TryGetValue("when", out CborValue? when));
        Assert.AreEqual("2026-12-11T07:35:15Z", when.TagContent.TextValue);
    }

    [TestMethod]
    public void Actions_OpenedWithIngredient_ReferencesTheIngredientAssertionByHash()
    {
        ProvenanceManifest manifest = CreateNestedManifest();
        byte[] bytes = CreateWriter().Write(manifest);

        IReadOnlyList<CborValue> actions = ReadActions(bytes, manifest.Label);

        Assert.AreEqual("c2pa.opened", Text(actions[0], "action"));
        Assert.IsTrue(actions[0].TryGetValue("parameters", out CborValue? parameters));
        Assert.IsTrue(parameters.TryGetValue("ingredients", out CborValue? ingredients));
        Assert.HasCount(1, ingredients.Items);
        Assert.AreEqual("self#jumbf=c2pa.assertions/c2pa.ingredient.v3", Text(ingredients.Items[0], "url"));
        AssertHashedUriMatchesRawBytes(bytes, manifest.Label, ingredients.Items[0]);
    }

    [TestMethod]
    public void CreativeWork_WhenSupplied_IsJsonLdWithTheAuthor()
    {
        ProvenanceManifest manifest = new(
            Hash(4),
            [
                new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock)]),
                new CreativeWorkAssertion([new CreativeWorkAuthor("Jane \"JD\" Doe", identifier: "https://example.test/jane"), new CreativeWorkAuthor("Example Corp", isOrganization: true)]),
            ],
            claimGenerator: s_generator);
        JumbfBox store = JumbfReader.ReadSingle(CreateWriter().Write(manifest));

        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        Assert.IsTrue(assertions.TryGetChildByLabel("stds.schema-org.CreativeWork", out JumbfBox work));
        Assert.IsTrue(work.TryGetChild(JumbfBoxTypes.Json, out JumbfBox json));
        using var document = JsonDocument.Parse(json.Payload);
        JsonElement root = document.RootElement;
        Assert.AreEqual("http://schema.org/", root.GetProperty("@context").GetString());
        Assert.AreEqual("CreativeWork", root.GetProperty("@type").GetString());
        JsonElement authors = root.GetProperty("author");
        Assert.AreEqual(2, authors.GetArrayLength());
        Assert.AreEqual("Person", authors[0].GetProperty("@type").GetString());
        Assert.AreEqual("Jane \"JD\" Doe", authors[0].GetProperty("name").GetString());
        Assert.AreEqual("https://example.test/jane", authors[0].GetProperty("identifier").GetString());
        Assert.AreEqual("Organization", authors[1].GetProperty("@type").GetString());
        Assert.IsFalse(authors[1].TryGetProperty("identifier", out _));
    }

    [TestMethod]
    public void CreativeWork_WhenNotSupplied_IsAbsent()
    {
        ProvenanceManifest manifest = new(
            Hash(5),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock)])],
            claimGenerator: s_generator);
        JumbfBox store = JumbfReader.ReadSingle(CreateWriter().Write(manifest));

        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        Assert.IsFalse(assertions.TryGetChildByLabel("stds.schema-org.CreativeWork", out _));
        Assert.HasCount(1, assertions.Children);
    }

    [TestMethod]
    public void Identifiers_AreDerivedFromTheInputs()
    {
        ProvenanceManifest a = new(Hash(1), title: "deck", claimGenerator: s_generator);
        ProvenanceManifest same = new(Hash(1), title: "deck", claimGenerator: s_generator);
        ProvenanceManifest otherContent = new(Hash(2), title: "deck", claimGenerator: s_generator);
        ProvenanceManifest otherTitle = new(Hash(1), title: "other", claimGenerator: s_generator);
        ProvenanceManifest otherGenerator = new(Hash(1), title: "deck", claimGenerator: new ClaimGeneratorInfo("PowerSharp", "1.2.4"));
        ProvenanceManifest withAssertion = new(
            Hash(1),
            [new CborAssertion("com.example.note", CborValue.FromText("x"))],
            "deck",
            s_generator);

        Assert.AreEqual(a.InstanceId, same.InstanceId);
        Assert.AreEqual(a.Label, same.Label);
        foreach (ProvenanceManifest other in new[] { otherContent, otherTitle, otherGenerator, withAssertion })
        {
            Assert.AreNotEqual(a.InstanceId, other.InstanceId);
            Assert.AreNotEqual(a.Label, other.Label);
        }

        // Formats: xmp:iid:<lower-case uuid>, urn:c2pa:<upper-case uuid>, both laid out as version 4 UUIDs.
        StringAssert.Matches(a.InstanceId, new System.Text.RegularExpressions.Regex("^xmp:iid:[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$"));
        StringAssert.Matches(a.Label, new System.Text.RegularExpressions.Regex("^urn:c2pa:[0-9A-F]{8}-[0-9A-F]{4}-4[0-9A-F]{3}-[89AB][0-9A-F]{3}-[0-9A-F]{12}$"));
        Assert.AreNotEqual(a.InstanceId["xmp:iid:".Length..].ToUpperInvariant(), a.Label["urn:c2pa:".Length..]);
    }

    [TestMethod]
    public void Signer_ReceivesExactlyTheStoredClaim_AndItsResultIsStored()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();
        List<byte[]> seen = [];
        var writer = new ManifestStoreWriter(
            new FixedTimeProvider(s_clock),
            claim =>
            {
                seen.Add(claim.ToArray());
                return FixedSigner(claim);
            });

        JumbfBox store = JumbfReader.ReadSingle(writer.Write(manifest));

        Assert.HasCount(1, seen);
        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.claim.v2", out JumbfBox claimBox));
        CollectionAssert.AreEqual(claimBox.Children[0].Payload.ToArray(), seen[0]);
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.signature", out JumbfBox signatureBox));
        CollectionAssert.AreEqual(FixedSigner(seen[0]), signatureBox.Children[0].Payload.ToArray());
        CborValue cose = CborCodec.Decode(signatureBox.Children[0].Payload);
        Assert.AreEqual(18UL, cose.TagNumber);
        Assert.AreEqual(CborKind.Null, cose.TagContent.Items[2].Kind, "the claim is the detached payload");
    }

    [TestMethod]
    public void Signer_IsCalledForIngredientManifestsToo()
    {
        int calls = 0;
        var writer = new ManifestStoreWriter(
            new FixedTimeProvider(s_clock),
            claim =>
            {
                calls++;
                return FixedSigner(claim);
            });

        _ = writer.Write(CreateNestedManifest());

        Assert.AreEqual(2, calls);
    }

    [TestMethod]
    public void NoSigner_WritesAPlaceholderCoseSign1OfTheReservedSize()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();
        byte[] bytes = new ManifestStoreWriter(new FixedTimeProvider(s_clock), placeholderSignatureSize: 96).Write(manifest);
        JumbfBox store = JumbfReader.ReadSingle(bytes);

        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.signature", out JumbfBox signatureBox));
        CborValue cose = CborCodec.Decode(signatureBox.Children[0].Payload);
        Assert.AreEqual(18UL, cose.TagNumber);
        Assert.HasCount(4, cose.TagContent.Items);
        Assert.AreEqual(96, cose.TagContent.Items[3].ByteStringValue.Length);
        Assert.IsTrue(cose.TagContent.Items[3].ByteStringValue.Span.IndexOfAnyExcept((byte)0) < 0);
    }

    [TestMethod]
    public void Signer_ReturningSomethingOtherThanCoseSign1_IsRejected()
    {
        ProvenanceManifest manifest = CreateSimpleManifest();

        byte[][] bad =
        [
            [0xFF],
            CborCodec.Encode(CborValue.FromText("not cose")),
            CborCodec.Encode(CborValue.CreateTag(17, CborValue.CreateArray([CborValue.FromByteString(default), CborValue.CreateMap([]), CborValue.Null, CborValue.FromByteString(new byte[] { 1 })]))),
            CborCodec.Encode(CborValue.CreateTag(18, CborValue.CreateArray([CborValue.FromByteString(default), CborValue.CreateMap([]), CborValue.FromByteString(new byte[] { 1 }), CborValue.FromByteString(new byte[] { 1 })]))),
        ];
        foreach (byte[] result in bad)
        {
            var writer = new ManifestStoreWriter(new FixedTimeProvider(s_clock), _ => result);
            _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.Write(manifest));
        }
    }

    [TestMethod]
    public void RepeatedAssertionLabels_GetMultipleInstanceSuffixes()
    {
        var first = new IngredientAssertion(IngredientRelationship.ComponentOf, "a.png");
        var second = new IngredientAssertion(IngredientRelationship.ComponentOf, "b.png");
        var third = new IngredientAssertion(IngredientRelationship.InputTo, "c.png");
        ProvenanceManifest manifest = new(
            Hash(6),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.Composite, s_clock)]), first, second, third],
            claimGenerator: s_generator);

        JumbfBox store = JumbfReader.ReadSingle(CreateWriter().Write(manifest));

        Assert.IsTrue(store.TryGetChildByLabel(manifest.Label, out JumbfBox manifestBox));
        Assert.IsTrue(manifestBox.TryGetChildByLabel("c2pa.assertions", out JumbfBox assertions));
        string?[] labels = [.. assertions.Children.Select(static c => c.Label)];
        CollectionAssert.AreEqual(s_expectedLabels, labels);

        byte[] bytes = CreateWriter().Write(manifest);
        Assert.AreEqual("componentOf", Text(ReadAssertion(bytes, manifest.Label, "c2pa.ingredient.v3"), "relationship"));
        Assert.AreEqual("componentOf", Text(ReadAssertion(bytes, manifest.Label, "c2pa.ingredient.v3__1"), "relationship"));
        Assert.AreEqual("inputTo", Text(ReadAssertion(bytes, manifest.Label, "c2pa.ingredient.v3__2"), "relationship"));
    }

    [TestMethod]
    public void CborAssertion_IsStoredUnderItsLabel()
    {
        var value = CborValue.CreateTextMap([new("exclusions", CborValue.CreateArray([CborValue.FromInteger(5)]))]);
        ProvenanceManifest manifest = new(
            Hash(8),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock)]), new CborAssertion("c2pa.hash.data", value)],
            claimGenerator: s_generator);
        byte[] bytes = CreateWriter().Write(manifest);

        CborValue read = ReadAssertion(bytes, manifest.Label, "c2pa.hash.data");

        CollectionAssert.AreEqual(CborCodec.Encode(value), CborCodec.Encode(read));
        CborValue claim = ReadClaim(bytes, manifest.Label);
        Assert.IsTrue(claim.TryGetValue("created_assertions", out CborValue? created));
        Assert.AreEqual("self#jumbf=c2pa.assertions/c2pa.hash.data", Text(created.Items[1], "url"));
    }

    [TestMethod]
    public void SharedIngredientManifest_IsStoredOnce()
    {
        ProvenanceManifest shared = new(
            Hash(9),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCapture, s_clock)])],
            "photo.jpg",
            s_generator);
        var one = new IngredientAssertion(IngredientRelationship.ComponentOf) { Manifest = shared };
        var two = new IngredientAssertion(IngredientRelationship.ComponentOf) { Manifest = shared };
        ProvenanceManifest manifest = new(
            Hash(10),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.Composite, s_clock)]), one, two],
            claimGenerator: s_generator);

        JumbfBox store = JumbfReader.ReadSingle(CreateWriter().Write(manifest));

        Assert.HasCount(2, store.Children);
    }

    [TestMethod]
    public void Validation_RejectsManifestsThatBreakTheActionRules()
    {
        var ingredient = new IngredientAssertion(IngredientRelationship.ParentOf);
        ManifestStoreWriter writer = CreateWriter();

        // The first action must be created or opened.
        AssertRejected(writer, new ActionsAssertion([ManifestAction.Edited()]));

        // created or opened only as the very first action.
        AssertRejected(writer, new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation), ManifestAction.Created(DigitalSourceTypes.DigitalCreation)]));
        AssertRejected(
            writer,
            new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation)]),
            new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation)]));

        // created needs a digital source type; opened and placed need an ingredient.
        AssertRejected(writer, new ActionsAssertion([new ManifestAction(ManifestAction.CreatedName)]));
        AssertRejected(writer, new ActionsAssertion([new ManifestAction(ManifestAction.OpenedName)]));
        AssertRejected(writer, new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation), new ManifestAction(ManifestAction.PlacedName)]));

        // An action may only refer to ingredient assertions of the same manifest.
        AssertRejected(writer, new ActionsAssertion([ManifestAction.Opened(ingredient)]));
    }

    [TestMethod]
    public void Validation_RejectsBadArguments()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ProvenanceManifest(new byte[31]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new HashedUri("self#jumbf=x", new byte[3]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ActionsAssertion([]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new CreativeWorkAssertion([]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new CborAssertion("a/b", CborValue.Null));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new ClaimGeneratorInfo(string.Empty));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new IngredientAssertion((IngredientRelationship)9));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ManifestStoreWriter(placeholderSignatureSize: -1));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => CreateWriter().BuildStore(null!));
    }

    [TestMethod]
    public void WrittenStore_SurvivesAJumbfRoundTripByteForByte()
    {
        byte[] bytes = CreateWriter().Write(CreateNestedManifest());

        byte[] again = JumbfWriter.Write(JumbfReader.ReadSingle(bytes));

        CollectionAssert.AreEqual(bytes, again);
    }

    // SHA-256 of the store written for CreateNestedManifest(); update deliberately when the layout changes on purpose.
    private const string GoldenNestedStoreSha256 = "2221EE6E36CA4462BA8D44AFFE0A2FC47BD34DF49D7D6E19CF8BCE082739AAC2";

    private static ManifestStoreWriter CreateWriter()
    {
        return new ManifestStoreWriter(new FixedTimeProvider(s_clock), FixedSigner);
    }

    /// <summary>A signer for tests: a COSE_Sign1 (tag 18) with ES256 in the protected header, no payload and a digest in place of a signature.</summary>
    private static byte[] FixedSigner(ReadOnlySpan<byte> claim)
    {
        byte[] digest = SHA256.HashData(claim);
        byte[] signature = [.. digest, .. digest];
        return CborCodec.Encode(CborValue.CreateTag(
            18,
            CborValue.CreateArray(
            [
                CborValue.FromByteString(new byte[] { 0xA1, 0x01, 0x26 }),
                CborValue.CreateMap([]),
                CborValue.Null,
                CborValue.FromByteString(signature),
            ])));
    }

    private static byte[] Hash(byte seed)
    {
        return SHA256.HashData([seed]);
    }

    private static ProvenanceManifest CreateSimpleManifest()
    {
        return new ProvenanceManifest(
            Hash(1),
            [
                new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock)]),
                new CreativeWorkAssertion([new CreativeWorkAuthor("Jane Doe")]),
            ],
            "deck.pdf",
            s_generator);
    }

    private static ProvenanceManifest CreateNestedManifest()
    {
        return CreateNestedManifest(out _);
    }

    private static ProvenanceManifest CreateNestedManifest(out ProvenanceManifest ingredientManifest)
    {
        ingredientManifest = new ProvenanceManifest(
            Hash(20),
            [new ActionsAssertion([ManifestAction.Created(DigitalSourceTypes.DigitalCreation, s_clock.AddDays(-1))])],
            "original.pptx",
            s_generator);
        var ingredient = new IngredientAssertion(
            IngredientRelationship.ParentOf,
            format: "application/vnd.openxmlformats-officedocument.presentationml.presentation")
        {
            Manifest = ingredientManifest,
        };
        return new ProvenanceManifest(
            Hash(21),
            [
                new ActionsAssertion(
                [
                    ManifestAction.Opened(ingredient, s_clock),
                    ManifestAction.Edited(DigitalSourceTypes.HumanEdits, s_clock.AddMinutes(1)),
                ]),
                ingredient,
                new CreativeWorkAssertion([new CreativeWorkAuthor("Jane Doe")]),
            ],
            "deck.pdf",
            s_generator);
    }

    private static void AssertRejected(ManifestStoreWriter writer, params ManifestAssertion[] assertions)
    {
        ProvenanceManifest manifest = new(Hash(30), assertions, claimGenerator: s_generator);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BuildStore(manifest));
    }

    private static string Text(CborValue map, string key)
    {
        Assert.IsTrue(map.TryGetValue(key, out CborValue? value), "missing key " + key);
        return value.TextValue;
    }

    private static CborValue ReadCborBox(byte[] bytes, params string[] path)
    {
        JumbfBox box = JumbfReader.ReadSingle(bytes);
        Assert.AreEqual(path[0], box.Label);
        foreach (string label in path.Skip(1))
        {
            Assert.IsTrue(box.TryGetChildByLabel(label, out JumbfBox child), "missing box " + label);
            box = child;
        }

        Assert.IsTrue(box.TryGetChild(JumbfBoxTypes.Cbor, out JumbfBox cbor));
        return CborCodec.Decode(cbor.Payload);
    }

    private static CborValue ReadClaim(byte[] bytes, string manifestLabel)
    {
        return ReadCborBox(bytes, "c2pa", manifestLabel, "c2pa.claim.v2");
    }

    private static CborValue ReadAssertion(byte[] bytes, string manifestLabel, string assertionLabel)
    {
        return ReadCborBox(bytes, "c2pa", manifestLabel, "c2pa.assertions", assertionLabel);
    }

    private static IReadOnlyList<CborValue> ReadActions(byte[] bytes, string manifestLabel)
    {
        CborValue actions = ReadAssertion(bytes, manifestLabel, "c2pa.actions.v2");
        Assert.IsTrue(actions.TryGetValue("actions", out CborValue? list));
        return list.Items;
    }

    private static string RenderTree(JumbfBox root)
    {
        StringBuilder text = new();
        Render(root, 0, text);
        return text.ToString();
    }

    private static void Render(JumbfBox box, int depth, StringBuilder text)
    {
        text.Append(' ', depth * 2);
        if (box.IsSuperbox)
        {
            Guid type = box.Description!.TypeUuid;
            string name = type == C2paContentTypes.ManifestStore ? "c2pa"
                : type == C2paContentTypes.Manifest ? "c2ma"
                : type == C2paContentTypes.AssertionStore ? "c2as"
                : type == C2paContentTypes.Claim ? "c2cl"
                : type == C2paContentTypes.ClaimSignature ? "c2cs"
                : type == JumbfContentTypes.Cbor ? "cbor"
                : type == JumbfContentTypes.Json ? "json"
                : type.ToString("D");
            text.Append("jumb[").Append(name).Append("] '").Append(box.Label).Append("'\n");
            foreach (JumbfBox child in box.Children)
            {
                Render(child, depth + 1, text);
            }
        }
        else
        {
            text.Append(JumbfBoxTypes.ToText(box.Type)).Append('\n');
        }
    }

    private static string[] ResolveUri(string uri, string manifestLabel)
    {
        const string Prefix = "self#jumbf=";
        Assert.StartsWith(Prefix, uri);
        string path = uri[Prefix.Length..];
        return path.StartsWith('/')
            ? path[1..].Split('/')
            : ["c2pa", manifestLabel, .. path.Split('/')];
    }

    /// <summary>Checks that the hash in a hashed-uri map is the SHA-256 of the raw bytes inside the named superbox, found by walking box headers.</summary>
    private static void AssertHashedUriMatchesRawBytes(byte[] bytes, string manifestLabel, CborValue hashedUri)
    {
        string url = Text(hashedUri, "url");
        Assert.IsTrue(hashedUri.TryGetValue("hash", out CborValue? hash));
        Assert.IsTrue(TryFindRaw(bytes, 0, bytes.Length, ResolveUri(url, manifestLabel), 0, out int start, out int end), "no box for " + url);
        CollectionAssert.AreEqual(SHA256.HashData(bytes.AsSpan(start, end - start)), hash.ByteStringValue.ToArray(), url);
    }

    /// <summary>
    /// Finds a superbox by label path in serialized bytes using only box headers (4-byte length, 4-byte type, no extended
    /// lengths) and returns the range of its contents: everything after its own 8-byte header.
    /// </summary>
    private static bool TryFindRaw(byte[] data, int start, int end, string[] path, int index, out int contentStart, out int contentEnd)
    {
        int position = start;
        while (position < end)
        {
            int length = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position)));
            uint type = BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(position + 4));
            int boxEnd = position + length;
            if (type == JumbfBoxTypes.Superbox)
            {
                int description = position + 8;
                int descriptionLength = checked((int)BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(description)));
                int labelStart = description + 8 + 16 + 1;
                int labelEnd = Array.IndexOf(data, (byte)0, labelStart);
                string label = Encoding.UTF8.GetString(data, labelStart, labelEnd - labelStart);
                if (label == path[index])
                {
                    if (index == path.Length - 1)
                    {
                        contentStart = position + 8;
                        contentEnd = boxEnd;
                        return true;
                    }

                    if (TryFindRaw(data, description + descriptionLength, boxEnd, path, index + 1, out contentStart, out contentEnd))
                    {
                        return true;
                    }
                }
            }

            position = boxEnd;
        }

        contentStart = 0;
        contentEnd = 0;
        return false;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow()
        {
            return now.ToUniversalTime();
        }
    }
}
