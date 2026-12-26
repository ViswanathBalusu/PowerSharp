// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Agent.TestKit;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Security;
using PowerSharp.Tests.Security.Signatures;
using PowerSharp.Vba;

namespace PowerSharp.Tests.Agent.Operations.Security;

/// <summary>The secrets and test certificates of a host, and the options that give them to a batch.</summary>
internal static class HostSecrets
{
    internal const string Phrase = "Canary-Phrase-41";
    internal const string OtherPhrase = "Other-Canary-52";

    internal static ApplyOptions Options { get; } = ApplyOptions.Default with { Secrets = new Secrets(), Certificates = new Certificates() };

    internal static ApplyOptions WithTimestamps { get; } = Options with { Timestamps = new Clock() };

    /// <summary>Describes the whole state of a deck after what the library looks up on demand was looked up, because a batch may be the first to ask for it.</summary>
    /// <param name="deck">The deck.</param>
    /// <returns>The dump of all its fields.</returns>
    internal static string Dump(Presentation deck)
    {
        _ = deck.Images.Count;
        _ = deck.ExistingSecurity?.Signatures.Verify();
        _ = VbaProjectAside.Read(deck, static project => project?.Modules.Sum(static module => module.SourceCode.Length), CancellationToken.None);
        return new DeckStateDump().Dump(deck);
    }

    private sealed class Secrets : ISecretProvider
    {
        public SecretValue? GetSecret(string reference)
        {
            return reference switch
            {
                "deck" => SecretValue.FromChars(Phrase),
                "other" => SecretValue.FromChars(OtherPhrase),
                "long" => SecretValue.FromChars(new string('x', 300)),
                _ => null,
            };
        }
    }

    private sealed class Certificates : ICertificateProvider
    {
        public X509Certificate2? GetCertificate(string reference)
        {
            X509Certificate2? held = reference switch
            {
                "rsa" or "public" => TestSignatureBuilder.RsaCertificate,
                "ec" => TestSignatureBuilder.EcCertificate(ECCurve.NamedCurves.nistP256),
                _ => null,
            };

            // The caller disposes what it gets, and the tests share theirs.
            return held is null ? null
                : reference == "public" ? X509CertificateLoader.LoadCertificate(held.RawData)
                : X509CertificateLoader.LoadPkcs12(held.Export(X509ContentType.Pkcs12, "t"), "t", X509KeyStorageFlags.Exportable);
        }
    }

    private sealed class Clock : ITimestampClient
    {
        public ValueTask<ReadOnlyMemory<byte>> GetTimestampTokenAsync(ReadOnlyMemory<byte> digest, HashAlgorithmName hash, CancellationToken cancellationToken)
        {
            throw new InvalidOperationException("Only a save asks for a time stamp.");
        }
    }
}
