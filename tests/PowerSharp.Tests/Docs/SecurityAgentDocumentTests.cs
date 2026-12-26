// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Security;
using PowerSharp.Security;
using PowerSharp.Testing;
using PowerSharp.Tests.Diagnostics;
using PowerSharp.Tests.Security.Signatures;

namespace PowerSharp.Tests.Docs;

/// <summary>What <c>docs/ai/security-operations.md</c> says about the security operations, secret references and codes holds (T32.16.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SEC-306")]
public sealed partial class SecurityAgentDocumentTests
{
    [TestMethod]
    public void EveryExample_AppliesWithTheNamesOfAHost()
    {
        string[] examples = [.. Example().Matches(Page()).Select(static match => match.Groups[1].Value)];
        using var deck = Presentation.Create();
        ApplyOptions options = ApplyOptions.Default with { Secrets = new Secrets(), Certificates = new Certificates() };

        foreach (string example in examples)
        {
            RequestReadResult request = RequestReader.Read("{\"ops\":[" + example + "]}", OperationRegistry.Core);
            Assert.IsEmpty(request.Errors, example);

            ApplyResult result = deck.Apply(request.Request!.Operations, options);

            Assert.AreEqual(ApplyStatus.Applied, result.Status, example + " " + string.Join("; ", result.Errors));
        }
    }

    [TestMethod]
    public void EveryOperationOfTheModule_HasAnExample_AndEveryDestructiveOneIsNamed()
    {
        string page = Page();
        foreach (OperationDescriptor operation in SecurityOperationModule.Instance.Operations)
        {
            Assert.Contains("\"op\": \"" + operation.Name + "\"", page);
            if (operation.IsDestructive)
            {
                Assert.Contains("`" + operation.Name + "`", page[page.IndexOf("## Approvals", StringComparison.Ordinal)..]);
            }
        }
    }

    [TestMethod]
    public void EveryCodeOfTheSecurityRanges_HasARow()
    {
        string page = Page();
        for (int number = 3201; number <= 3207; number++)
        {
            Assert.Contains("| `PSA" + number + "` |", page);
        }

        for (int number = 3201; number <= 3206; number++)
        {
            Assert.Contains("| `PSL" + number + "` |", page);
        }
    }

    private static string Page()
    {
        return File.ReadAllText(RepositoryFiles.Path("docs/ai/security-operations.md")).ReplaceLineEndings("\n");
    }

    [GeneratedRegex("```json\n(.*?)\n```", RegexOptions.CultureInvariant)]
    private static partial Regex Example();

    private sealed class Secrets : ISecretProvider
    {
        public SecretValue? GetSecret(string reference)
        {
            return reference is "deck-password" or "edit-password" ? SecretValue.FromChars("Canary-Phrase-41") : null;
        }
    }

    private sealed class Certificates : ICertificateProvider
    {
        public X509Certificate2? GetCertificate(string reference)
        {
            // The caller disposes what it gets, and the tests share theirs.
            return reference == "team-certificate"
                ? X509CertificateLoader.LoadPkcs12(TestSignatureBuilder.RsaCertificate.Export(X509ContentType.Pkcs12, "t"), "t", X509KeyStorageFlags.Exportable)
                : null;
        }
    }
}
