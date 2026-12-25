// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Benchmarks.DocumentModel;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Security;

namespace PowerSharp.Benchmarks.Security;

/// <summary>
/// Times what protects a presentation against the budgets of spec 32 (T32.15.04): the derivation of the key from the password (NFR-SEC-001), encryption and decryption
/// of the package (NFR-SEC-002) and the verification of a signature (NFR-SEC-004).
/// </summary>
/// <remarks>
/// The benchmarks go through the public API, so each measures more than its budget names: a derivation also reads the container, a decryption also checks the integrity,
/// stores the package and loads the deck, and a verification also builds the chain of a self-signed certificate. The bound of the plaintext in memory (NFR-SEC-003) is a
/// property of the reader and not a time; <c>EncryptedPackageReaderTests</c> decrypts 200 MiB for it.
/// </remarks>
public static class SecurityBenchmarks
{
    /// <summary>The time budget of a derivation with SHA-512 and 100,000 iterations, in milliseconds (NFR-SEC-001).</summary>
    public const double KeyDerivationBudgetMilliseconds = 80;

    /// <summary>The throughput budget of encryption and decryption, in megabytes per second (NFR-SEC-002).</summary>
    public const double ThroughputBudget = 300;

    /// <summary>The time budget of the verification of one signature over 100 parts, in milliseconds (NFR-SEC-004).</summary>
    public const double VerificationBudgetMilliseconds = 50;

    private const string Password = "benchmark";

    /// <summary>Times a password that is refused: the key is derived and nothing is decrypted.</summary>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <param name="spinCount">The iterations.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult DeriveKey(int runs = 5, int spinCount = 100_000)
    {
        using var password = SecretValue.FromChars(Password);
        using var wrong = SecretValue.FromChars("another");
        byte[] package;
        using (var presentation = Presentation.Create())
        {
            package = Protect(presentation, password, spinCount);
        }

        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () => package,
            input =>
            {
                try
                {
                    Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx, Password = wrong }).Dispose();
                }
                catch (InvalidPasswordException)
                {
                    return;
                }

                throw new InvalidOperationException("A wrong password opened the presentation.");
            });
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-SEC-001 key derivation, SHA-512, {spinCount} iterations"), milliseconds, bytes, KeyDerivationBudgetMilliseconds, 0);
    }

    /// <summary>Times loading an encrypted presentation that is nearly all media.</summary>
    /// <param name="megabytes">The size of the media, which does not compress.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Decrypt(int megabytes = 64, int runs = 5)
    {
        using var password = SecretValue.FromChars(Password);
        byte[] package;
        using (Presentation presentation = MediaDeck(megabytes))
        {
            package = Protect(presentation, password, 10_000);
        }

        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () => package,
            input => Presentation.Load(input, new LoadOptions { Format = DocumentFormat.Pptx, Password = password }).Dispose());
        return Throughput("decryption", megabytes, milliseconds, bytes);
    }

    /// <summary>Times saving a presentation that is nearly all media with a password, less the time of the same save without one.</summary>
    /// <param name="megabytes">The size of the media, which does not compress.</param>
    /// <param name="runs">The measured runs of each save; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult Encrypt(int megabytes = 64, int runs = 5)
    {
        using var password = SecretValue.FromChars(Password);
        using Presentation presentation = MediaDeck(megabytes);
        using var output = new MemoryStream((megabytes + 4) * 1_000_000);
        (double plain, _) = BudgetResult.Best(runs, () => Rewind(output), stream => presentation.Save(stream, DocumentFormat.Pptx), dispose: false);
        presentation.Security.SetPassword(password, new EncryptionSettings { SpinCount = 10_000 });
        (double encrypted, long bytes) = BudgetResult.Best(runs, () => Rewind(output), stream => presentation.Save(stream, DocumentFormat.Pptx), dispose: false);
        return Throughput("encryption", megabytes, Math.Max(encrypted - plain, 0), bytes);
    }

    /// <summary>Times the verification of one signature.</summary>
    /// <param name="parts">The least number of parts that the signature covers.</param>
    /// <param name="runs">The measured runs; the fastest is the result.</param>
    /// <returns>The time and the bytes.</returns>
    public static BudgetResult VerifySignature(int parts = 100, int runs = 5)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=PowerSharp Benchmark", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using X509Certificate2 certificate = request.CreateSelfSigned(new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2060, 1, 1, 0, 0, 0, TimeSpan.Zero));
        using var output = new MemoryStream();
        using (var presentation = Presentation.Create())
        {
            for (int slide = 0; slide < parts; slide++)
            {
                _ = presentation.Slides.Add(presentation.Layouts[0]);
            }

            presentation.Security.Signatures.Add(new SignatureRequest(certificate));
            presentation.Save(output, DocumentFormat.Pptx);
        }

        // A trust store of its own: nothing is downloaded and the store of the machine is not read.
        var policy = new X509ChainPolicy { TrustMode = X509ChainTrustMode.CustomRootTrust, RevocationMode = X509RevocationMode.NoCheck, DisableCertificateDownloads = true };
        policy.CustomTrustStore.Add(certificate);
        var options = new VerificationOptions { ChainPolicy = policy };
        using var signed = Presentation.Load(output.ToArray());
        int covered = 0;
        (double milliseconds, long bytes) = BudgetResult.Best(
            runs,
            () => signed,
            input =>
            {
                DigitalSignature signature = input.Security.Signatures.Verify(options)[0];
                if (signature.Validity != SignatureValidity.Valid)
                {
                    throw new InvalidOperationException("The signature is " + signature.Validity + ".");
                }

                covered = signature.CoveredParts.Count;
            },
            dispose: false);
        if (covered < parts)
        {
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The signature covers {covered} parts."));
        }

        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-SEC-004 verification of a signature over {covered} parts"), milliseconds, bytes, VerificationBudgetMilliseconds, 0);
    }

    private static BudgetResult Throughput(string name, int megabytes, double milliseconds, long bytes)
    {
        return new BudgetResult(
            string.Create(CultureInfo.InvariantCulture, $"NFR-SEC-002 {name} of {megabytes} MB, {megabytes * 1000 / Math.Max(milliseconds, 0.001):0} MB/s"),
            milliseconds,
            bytes,
            megabytes * 1000 / ThroughputBudget,
            0);
    }

    private static MemoryStream Rewind(MemoryStream stream)
    {
        stream.SetLength(0);
        return stream;
    }

    private static byte[] Protect(Presentation presentation, SecretValue password, int spinCount)
    {
        presentation.Security.SetPassword(password, new EncryptionSettings { SpinCount = spinCount });
        using var output = new MemoryStream();
        presentation.Save(output, DocumentFormat.Pptx);
        return output.ToArray();
    }

    private static Presentation MediaDeck(int megabytes)
    {
        byte[] media = new byte[megabytes * 1_000_000];
        uint state = 2463534242;
        for (int i = 0; i + 4 <= media.Length; i += 4)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            BitConverter.TryWriteBytes(media.AsSpan(i, 4), state);
        }

        // The start of an MP4 file, so that the media has a type.
        ((ReadOnlySpan<byte>)[0, 0, 0, 16, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'m', (byte)'p', (byte)'4', (byte)'2', 0, 0, 0, 0]).CopyTo(media);
        var presentation = Presentation.Create();
        Slide slide = presentation.Slides.Add(presentation.Layouts[0]);
        _ = slide.Shapes.Shapes.AddVideo(media, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(4), Length.FromInches(3)), "video/mp4");
        return presentation;
    }
}
