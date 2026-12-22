// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Security;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Security;

/// <summary>Tests of <see cref="SecretReferenceResolver"/> (T32.14.02, FR-SEC-302, FR-SEC-304).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-302")]
public sealed class SecretReferenceResolverTests
{
    private sealed class Secrets : ISecretProvider
    {
        public SecretValue? GetSecret(string reference)
        {
            return reference == "deck" ? SecretValue.FromChars("canary-password") : null;
        }
    }

    private sealed class Certificates(Func<X509Certificate2> create) : ICertificateProvider
    {
        public X509Certificate2? GetCertificate(string reference)
        {
            return reference == "signer" ? create() : null;
        }
    }

    private static X509Certificate2 Certificate(bool withKey)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=PowerSharp Test", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        X509Certificate2 full = request.CreateSelfSigned(new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2030, 1, 1, 0, 0, 0, TimeSpan.Zero));
        if (withKey)
        {
            return full;
        }

        using (full)
        {
            return X509CertificateLoader.LoadCertificate(full.RawData);
        }
    }

    [TestMethod]
    public void KnownReferences_Resolve()
    {
        var resolver = new SecretReferenceResolver(new Secrets(), new Certificates(() => Certificate(withKey: true)));
        var context = new ValidationContext(Presentation.Create(), 0);

        using SecretValue? secret = resolver.ResolveSecret(context, "/secretRef", "deck");
        using X509Certificate2? certificate = resolver.ResolveCertificate(context, "/certificateRef", "signer", requirePrivateKey: true);

        Assert.IsNotNull(secret);
        Assert.IsNotNull(certificate);
        Assert.IsEmpty(context.Errors);
    }

    [TestMethod]
    [DataRow("canary-password")]
    [DataRow("")]
    [DataRow(null)]
    public void UnknownSecret_ReportsPsa3201WithoutTheValue(string? reference)
    {
        var resolver = new SecretReferenceResolver(new Secrets(), null);
        var context = new ValidationContext(Presentation.Create(), 0);

        Assert.IsNull(resolver.ResolveSecret(context, "/secretRef", reference));

        ValidationError error = context.Errors.Single();
        Assert.AreEqual("PSA3201", error.Code);
        Assert.EndsWith("/secretRef", error.JsonPointer);
        Assert.DoesNotContain("canary", error.ToString() + error.Found + error.Hint);
    }

    [TestMethod]
    public void UnknownCertificateOrMissingKey_ReportsPsa3202()
    {
        var context = new ValidationContext(Presentation.Create(), 0);
        var resolver = new SecretReferenceResolver(null, new Certificates(() => Certificate(withKey: false)));

        Assert.IsNull(resolver.ResolveCertificate(context, "/certificateRef", "nobody", requirePrivateKey: false));
        Assert.IsNull(resolver.ResolveCertificate(context, "/certificateRef", "signer", requirePrivateKey: true));
        using X509Certificate2? publicOnly = resolver.ResolveCertificate(context, "/certificateRef", "signer", requirePrivateKey: false);
        Assert.IsNull(new SecretReferenceResolver(null, null).ResolveCertificate(context, "/certificateRef", "signer", requirePrivateKey: false));

        Assert.IsNotNull(publicOnly);
        Assert.HasCount(3, context.Errors);
        Assert.IsTrue(context.Errors.All(static e => e.Code == "PSA3202"));
    }

    [TestMethod]
    [DataRow("""{ "op": "setPassword", "secretRef": "deck" }""", true)]
    [DataRow("""{ "op": "setPassword", "secretRef": "deck", "password": "canary" }""", false)]
    [DataRow("""{ "op": "setPassword", "password": "canary" }""", false)]
    [DataRow("""{ "op": "setPassword", "secretRef": "" }""", false)]
    public void ParameterSchema_RejectsLiteralSecretsAndExtraProperties(string json, bool valid)
    {
        JsonElement schema = SecretReferenceResolver.ParameterSchema("setPassword", secretRef: true, certificateRef: false);
        using var document = JsonDocument.Parse(json);

        Assert.AreEqual(valid, JsonSchemaValidator.Create(schema).Validate(document.RootElement).IsValid);
    }

    [TestMethod]
    public void CommittedOperationSchema_HasNoLiteralSecretMember()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "schemas", "agent", "deck-operation.schema.json");
        using var document = JsonDocument.Parse(File.ReadAllBytes(path));
        List<string> found = [];
        Walk(document.RootElement, found);

        Assert.IsEmpty(found, "Operations take secrets by reference only (FR-SEC-302): " + string.Join(", ", found));
    }

    private static void Walk(JsonElement element, List<string> found)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in element.EnumerateArray())
            {
                Walk(item, found);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (property.NameEquals("properties") && property.Value.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty member in property.Value.EnumerateObject())
                    {
                        string name = member.Name;
                        bool secretName = name.Contains("password", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("privateKey", StringComparison.OrdinalIgnoreCase)
                            || name.Contains("passphrase", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("secret", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("certificate", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("pfx", StringComparison.OrdinalIgnoreCase);
                        if (secretName)
                        {
                            found.Add(name);
                        }
                    }
                }

                Walk(property.Value, found);
            }
        }
    }
}
