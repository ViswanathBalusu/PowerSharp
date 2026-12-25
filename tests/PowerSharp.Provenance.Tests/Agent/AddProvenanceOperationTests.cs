// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Provenance.Agent;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Pptx;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Tests.Pptx;
using PowerSharp.Provenance.Tests.Verification;
using PowerSharp.Provenance.Verification;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Provenance.Tests.Agent;

/// <summary>Tests of the operation <c>addProvenance</c> (T40.23.05, FR-ENH-160, FR-ENH-403, FR-ENH-900).</summary>
[TestClass]
[Requirement("FR-ENH-160")]
public sealed class AddProvenanceOperationTests
{
    private const string Request =
        """{"ops":[{"op":"addProvenance","credential":"press-office","title":"Plan","assertions":[{"kind":"created","digitalSourceType":"compositeWithTrainedAlgorithmicMedia","description":"A model drafted the text."},{"kind":"edited","digitalSourceType":"humanEdits"},{"kind":"author","name":"Example Ltd","isOrganization":true}]}]}""";

    private static readonly ProvenanceVerifierOptions s_trusting = new() { TrustAnchors = [SignedImages.Root.RawData] };

    [TestMethod]
    public void ASavedDeck_IsSigned()
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);

        ApplyResult result = Apply(deck, Request);
        byte[] first = Save(deck);
        byte[] second = Save(deck);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, result.ToJson(OperationRegistry.Core));
        foreach (byte[] file in new[] { first, second })
        {
            VerificationResult check = ProvenanceVerifier.Verify(file, s_trusting);
            Assert.AreEqual(ManifestStatus.Valid, check.Status, check.Reason);
            Assert.AreEqual(ManifestLocation.Pptx, check.Location);
            Assert.AreEqual(SignerTrust.Trusted, check.Trust);
            Assert.AreEqual("Plan", check.Title);
            Assert.IsTrue(check.IsAiGenerated);
            CollectionAssert.AreEqual(
                (string[])[DigitalSourceTypes.CompositeWithTrainedAlgorithmicMedia, DigitalSourceTypes.HumanEdits], check.DigitalSourceTypes.ToArray());
        }
    }

    [TestMethod]
    [Requirement("FR-ENH-403")]
    public void TheCredential_IsNowhereInTheFileOrTheResult()
    {
        using var deck = Presentation.Create();
        ApplyResult result = Apply(deck, Request);

        Dictionary<string, byte[]> parts = ProvenancePartTests.Read(Save(deck));

        Assert.IsFalse(parts.Values.Any(static part => part.AsSpan().IndexOf("press-office"u8) >= 0));
        Assert.DoesNotContain("Test signer", result.ToJson(OperationRegistry.Core));
    }

    [TestMethod]
    public void WithoutACredential_ItFails()
    {
        using var deck = Presentation.Create();
        long version = deck.Version;

        ApplyResult none = Apply(deck, Request, ProvenanceCredentials.None);
        ApplyResult other = Apply(deck, Request.Replace("press-office", "a secret that was told", StringComparison.Ordinal));

        Assert.AreEqual(ApplyStatus.Rejected, none.Status);
        Assert.AreEqual("PSA4009", none.Errors.Single().Code);
        Assert.AreEqual("/ops/0/credential", none.Errors.Single().JsonPointer);
        Assert.AreEqual("PSA4009", other.Errors.Single().Code);
        CollectionAssert.AreEqual((string[])["press-office"], other.Errors.Single().Expected.ToArray());
        Assert.DoesNotContain("a secret", other.ToJson(OperationRegistry.Core), "What stands there can be a secret.");
        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(Save(deck)).Status);
    }

    [TestMethod]
    public void ADryRun_AndAnUndo_LeaveTheDeckUnsigned()
    {
        using var deck = Presentation.Create();

        ApplyResult dry = Apply(deck, Request.Insert(1, "\"dryRun\":true,"));
        Assert.AreNotEqual(ApplyStatus.Rejected, dry.Status, dry.ToJson(OperationRegistry.Core));
        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(Save(deck)).Status);

        // A batch that fails later takes the first operation back.
        ApplyResult failed = Apply(deck, Request[..^2] + ",{\"op\":\"deleteSlide\",\"slides\":[\"slide:9999\"]}]}");
        Assert.AreNotEqual(ApplyStatus.Applied, failed.Status);
        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(Save(deck)).Status);
    }

    [TestMethod]
    [DataRow("""[]""", "/ops/0/assertions")]
    [DataRow("""[{"kind":"created"}]""", "/ops/0/assertions/0/digitalSourceType")]
    [DataRow("""[{"kind":"author"}]""", "/ops/0/assertions/0/name")]
    [DataRow("""[{"kind":"edited"},{"kind":"created","digitalSourceType":"digitalCreation"}]""", "/ops/0/assertions/1/kind")]
    [DataRow("""[{"kind":"edited","name":"Someone"}]""", "/ops/0/assertions/0")]
    [DataRow("""[{"kind":"signed"}]""", "/ops/0/assertions/0/kind")]
    public void AStatementThatSaysNothing_IsRefused(string assertions, string place)
    {
        using var deck = Presentation.Create();

        ApplyResult result = Apply(deck, """{"ops":[{"op":"addProvenance","credential":"press-office","assertions":""" + assertions + "}]}");

        Assert.AreEqual(ApplyStatus.Rejected, result.Status);
        Assert.AreEqual(place, result.Errors[0].JsonPointer, result.ToJson(OperationRegistry.Core));
    }

    [TestMethod]
    public void AnEditedDeck_NamesWhatItWasOpenedFrom()
    {
        byte[] signed = SaveSigned(Request);
        using var deck = Presentation.Load(new MemoryStream(signed));
        _ = deck.Slides.Add(deck.Layouts[0]);
        _ = Apply(deck, """{"ops":[{"op":"addProvenance","credential":"press-office","assertions":[{"kind":"edited"}]}]}""");

        byte[] saved = Save(deck);

        Assert.AreEqual(ManifestStatus.Valid, ProvenanceVerifier.Verify(saved, s_trusting).Status);
        using var stream = new MemoryStream(saved);
        Assert.IsTrue(ProvenancePart.TryRead(stream, null, out byte[]? store, out _));
        Assert.HasCount(2, ManifestStoreWriter.ReadManifests(store, JumbfReaderOptions.Default));
    }

    [TestMethod]
    public void TheTool_SaysWhatHoldsForTheDeck()
    {
        byte[] signed = SaveSigned(Request);
        using var deck = Presentation.Load(new MemoryStream(signed));

        JsonElement valid = JsonElement.Parse(ReadProvenanceTool.Run(deck, s_trusting)).GetProperty("deck");
        Assert.AreEqual("valid", valid.GetProperty("status").GetString());
        Assert.AreEqual("trusted", valid.GetProperty("trust").GetString());
        Assert.AreEqual("Plan", valid.GetProperty("title").GetString());
        Assert.IsTrue(valid.GetProperty("aiGenerated").GetBoolean());
        Assert.IsFalse(valid.TryGetProperty("signsOnSave", out _));

        // A deck without changes is saved with the same bytes, so its manifest still holds.
        byte[] copy = Save(deck);
        CollectionAssert.AreEqual(signed, copy);

        // A save of an edited deck that is not signed again keeps the old manifest, which is not that of the new bytes.
        _ = deck.Slides.Add(deck.Layouts[0]);
        using var changed = Presentation.Load(new MemoryStream(Save(deck)));
        Assert.AreEqual("invalid", JsonElement.Parse(ReadProvenanceTool.Run(changed, s_trusting)).GetProperty("deck").GetProperty("status").GetString());

        _ = Apply(changed, Request);
        Assert.IsTrue(JsonElement.Parse(ReadProvenanceTool.Run(changed, s_trusting)).GetProperty("deck").GetProperty("signsOnSave").GetBoolean());
        string view = changed.Describe(new DescribeOptions(DetailLevel.Full)
        {
            Contributors = new ProvenanceDeckViewContributor(s_trusting).WithDefaults(),
        }).ToJson();
        Assert.Contains("""provenance":{"manifest":true,"status":"invalid","signsOnSave":true}""", view);
    }

    [TestMethod]
    public void AnEncryptedDeck_IsSignedInside()
    {
        using var deck = Presentation.Create();
        _ = Apply(deck, Request);
        using var password = SecretValue.FromChars("a test password");
        deck.Security.SetPassword(password);

        byte[] file = Save(deck);
        using var loaded = Presentation.Load(new MemoryStream(file), new LoadOptions { Password = password });

        Assert.AreEqual(ManifestStatus.None, ProvenanceVerifier.Verify(file).Status, "Nobody sees the manifest without the password.");
        Assert.AreEqual("valid", JsonElement.Parse(ReadProvenanceTool.Run(loaded, s_trusting)).GetProperty("deck").GetProperty("status").GetString());
    }

    [TestMethod]
    public void TheSchema_FitsTheOperation()
    {
        OperationDescriptor descriptor = new ProvenanceOperationModule(ProvenanceCredentials.None).Operations.Single();
        JsonElement schema = descriptor.GetSchema();
        JsonElement statement = schema.GetProperty("properties").GetProperty("assertions").GetProperty("items").GetProperty("properties");

        CollectionAssert.AreEquivalent(
            Enum.GetNames<ProvenanceStatementKind>().Select(JsonNamingPolicy.CamelCase.ConvertName).ToArray(),
            statement.GetProperty("kind").GetProperty("enum").EnumerateArray().Select(static item => item.GetString()!).ToArray());
        CollectionAssert.AreEquivalent(
            Enum.GetNames<ProvenanceSourceType>().Select(JsonNamingPolicy.CamelCase.ConvertName).ToArray(),
            statement.GetProperty("digitalSourceType").GetProperty("enum").EnumerateArray().Where(static item => item.ValueKind == JsonValueKind.String).Select(static item => item.GetString()!).ToArray());
        CollectionAssert.AreEquivalent(
            typeof(ProvenanceStatement).GetProperties().Select(static property => JsonNamingPolicy.CamelCase.ConvertName(property.Name)).ToArray(),
            statement.EnumerateObject().Select(static property => property.Name).ToArray());
        Assert.AreEqual(OperationFlags.Idempotent, descriptor.Flags);
    }

    [TestMethod]
    public void Handles_AreNamesAndNoSecrets()
    {
        IProvenanceSigner signer = SignedImages.Signer();
        foreach (string handle in new[] { string.Empty, "two words", "-----BEGIN", new string('a', 101), "ä" })
        {
            _ = Assert.ThrowsExactly<ArgumentException>(() => new ProvenanceCredentials([new(handle, signer)]), handle);
        }

        _ = Assert.ThrowsExactly<ArgumentException>(() => new ProvenanceCredentials([new("a", signer), new("a", signer)]));
        CollectionAssert.AreEqual((string[])["a", "b"], new ProvenanceCredentials([new("b", signer), new("a", signer)]).Handles.ToArray());
    }

    private static byte[] SaveSigned(string request)
    {
        using var deck = Presentation.Create();
        _ = deck.Slides.Add(deck.Layouts[0]);
        Assert.AreEqual(ApplyStatus.Applied, Apply(deck, request).Status);
        return Save(deck);
    }

    private static ApplyResult Apply(Presentation deck, string request, ProvenanceCredentials? credentials = null)
    {
        credentials ??= new ProvenanceCredentials([new("press-office", SignedImages.Signer())]);
        OperationRegistry registry = new OperationRegistryBuilder().AddCore().Add(new ProvenanceOperationModule(credentials)).Build();
        return new OperationEngine(registry).ApplyJson(deck, Encoding.UTF8.GetBytes(request));
    }

    private static byte[] Save(Presentation deck)
    {
        using var output = new MemoryStream();
        deck.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }
}
