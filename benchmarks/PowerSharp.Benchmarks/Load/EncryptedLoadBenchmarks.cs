// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Bench;
using PowerSharp.Benchmarks.Harness;
using PowerSharp.CorpusGen;
using PowerSharp.Security;

namespace PowerSharp.Benchmarks.Load;

/// <summary>
/// T35.04.03: opening an agile-encrypted M deck (NFR-NFR-009). The added time is this median less that of <c>load.pptx.M</c>. The salts are
/// random, so the registered input is the deck before encryption.
/// </summary>
internal static class EncryptedLoadBenchmarks
{
    private const string Password = "benchmark";

    public static IEnumerable<IBenchmark> Create()
    {
        var deck = Input.Deck(SizeClass.M);
        yield return new Case<EncryptedDeck>(
            () => deck.Describe("load.pptx.encrypted.M", "load", "NFR-NFR-009"),
            () => Encrypt(deck.Bytes),
            static state =>
            {
                using var presentation = Presentation.Load(state.Bytes, new LoadOptions { Format = DocumentFormat.Pptx, Password = state.Password });
            });
    }

    private static EncryptedDeck Encrypt(byte[] plain)
    {
        var password = SecretValue.FromChars(Password);
        using var presentation = Presentation.Load(plain);
        presentation.Security.SetPassword(password);
        return new EncryptedDeck(CorpusGenerator.Save(presentation, DocumentFormat.Pptx), password);
    }

    private sealed record EncryptedDeck(byte[] Bytes, SecretValue Password) : IDisposable
    {
        public void Dispose()
        {
            Password.Dispose();
        }
    }
}
