// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>One <c>CertificateInfo</c> structure of a CryptoAPI signature ([MS-OFFCRYPTO] 2.5.1.2).</summary>
/// <param name="HashAlgorithm">The <c>AlgIDHash</c>; MD5 is 0x00008003.</param>
/// <param name="SignTime">The eight bytes of <c>SignTime</c> as stored: the high and then the low half ([MS-OFFCRYPTO] 2.5.1.1).</param>
/// <param name="Signature">The signature as stored, little-endian.</param>
/// <param name="Certificate">The DER certificate.</param>
internal sealed record CryptoApiCertificateInfo(uint HashAlgorithm, byte[] SignTime, byte[] Signature, byte[] Certificate);

/// <summary>
/// Reads and verifies the CryptoAPI signatures of a binary document (T32.09.02, FR-SEC-171): the <c>_signatures</c> stream of the root storage
/// ([MS-OFFCRYPTO] 2.5.1).
/// </summary>
/// <remarks>
/// <para>
/// The hash is that of section 2.5.1.5: MD5 over the storages and streams of the file, and then over that hash and the signing time. The signature
/// is RSA with the encoding of RFC 3447 section 9.2, stored little-endian. A document protected as section 2.2 describes is reported as unsupported.
/// MD5 is always reported as a weak algorithm and fails when weak algorithms are not allowed (<see cref="VerificationOptions.AllowSha1"/>; the
/// specification of the options names only SHA-1, open question).
/// </para>
/// <para>
/// Open questions: the string order "that skips any nonprintable characters" is taken as the ordinal order of the names without their control
/// characters, and the time stamp is hashed in the layout of a <c>FILETIME</c> (low half first), not as stored. The intermediate certificate
/// store of the structure ([MS-OSHARED] 2.3.9.1) is skipped; chains are built with the certificates of the options.
/// </para>
/// </remarks>
internal static class CryptoApiSignatureReader
{
    /// <summary>The name of the signature stream.</summary>
    internal const string StreamName = "_signatures";

    private const uint Md5AlgorithmId = 0x8003;
    private const int MaxSignatureBytes = 2048;
    private const int FixedInfoBytes = 48;
    private const string DrmContent = "\u0009DRMContent";

    private static readonly HashSet<string> s_excludedStorages = new(StringComparer.Ordinal) { "\u0006DataSpaces", "\u0005Bagaaqy23kudbhchAaq5u2chNd" };
    private static readonly HashSet<string> s_excludedStreams = new(StringComparer.Ordinal) { StreamName, DrmContent };

    /// <summary>Verifies the CryptoAPI signatures of a compound file.</summary>
    /// <param name="root">The root storage.</param>
    /// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>One signature for each certificate information; empty when there is no signature stream.</returns>
    /// <exception cref="ResourceLimitExceededException">The stream is larger, or holds more signatures, than the security limits allow.</exception>
    internal static IReadOnlyList<DigitalSignature> Verify(CfbStorage root, VerificationOptions? options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(scope);
        CfbStreamEntry? stream = null;
        bool isProtected = false;
        foreach (CfbEntry entry in root.Entries)
        {
            if (entry is CfbStreamEntry candidate)
            {
                stream = string.Equals(candidate.Name, StreamName, StringComparison.OrdinalIgnoreCase) ? candidate : stream;
                isProtected |= string.Equals(candidate.Name, DrmContent, StringComparison.OrdinalIgnoreCase);
            }
        }

        if (stream is null)
        {
            return [];
        }

        if (stream.Length > SecurityLimits.MaxSignaturePartBytes)
        {
            scope.Diagnostics.ThrowLimitExceeded(
                new LimitId(SignatureReadLimits.MaxPartBytesName), SecurityLimits.MaxSignaturePartBytes, stream.Length, new DiagnosticLocation(PartName: StreamName));
        }

        var bytes = new MemoryStream();
        using (Stream content = stream.OpenRead())
        {
            content.CopyTo(bytes);
        }

        if (Read(bytes.ToArray()) is not { } infos)
        {
            return [new DigitalSignature(SignatureKind.BinaryCryptoApi, null, SignatureValidity.Invalid, [new SignatureProblem(SignatureProblemKind.MalformedSignature, null)])];
        }

        VerificationOptions effective = options ?? new VerificationOptions();
        DateTimeOffset verificationTime = effective.VerificationTime ?? scope.TimeProvider.GetUtcNow();
        var covered = new List<string>();
        byte[] documentHash = HashDocument(root, covered, scope);
        covered.Sort(StringComparer.Ordinal);
        var results = new List<DigitalSignature>(infos.Count);
        foreach (CryptoApiCertificateInfo info in infos)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            results.Add(VerifyOne(info, documentHash, covered, isProtected, effective, verificationTime));
        }

        return results;
    }

    /// <summary>Reads the CryptoAPI Digital Signature structure ([MS-OFFCRYPTO] 2.5.1.3).</summary>
    /// <param name="data">The stream.</param>
    /// <returns>The certificate informations, or <see langword="null"/> when the structure is damaged, empty or larger than the limits allow.</returns>
    internal static IReadOnlyList<CryptoApiCertificateInfo>? Read(ReadOnlySpan<byte> data)
    {
        // CertificateSize, the intermediate certificate store, Reserved.
        if (data.Length < 4)
        {
            return null;
        }

        uint storeSize = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if (storeSize > (uint)(data.Length - 4) || data.Length - 4 - (int)storeSize < 4)
        {
            return null;
        }

        data = data[(4 + (int)storeSize)..];
        if (BinaryPrimitives.ReadUInt32LittleEndian(data) != 0)
        {
            return null;
        }

        data = data[4..];
        var infos = new List<CryptoApiCertificateInfo>();
        while (data.Length >= 4)
        {
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(data);
            data = data[4..];
            if (size == 0)
            {
                // EndMarker.
                return infos.Count > 0 ? infos : null;
            }

            if (size > (uint)data.Length || infos.Count >= SecurityLimits.MaxSignaturesPerPackage || ReadInfo(data[..(int)size]) is not { } info)
            {
                return null;
            }

            infos.Add(info);
            data = data[(int)size..];
        }

        return null;
    }

    // The remainder of a CertificateInfo after its size.
    private static CryptoApiCertificateInfo? ReadInfo(ReadOnlySpan<byte> info)
    {
        if (info.Length < FixedInfoBytes)
        {
            return null;
        }

        long signer = BinaryPrimitives.ReadUInt32LittleEndian(info);
        long issuer = BinaryPrimitives.ReadUInt32LittleEndian(info[4..]);
        byte[] signTime = info.Slice(16, 8).ToArray();
        uint algorithm = BinaryPrimitives.ReadUInt32LittleEndian(info[24..]);
        long signature = BinaryPrimitives.ReadUInt32LittleEndian(info[28..]);
        long certificate = BinaryPrimitives.ReadUInt32LittleEndian(info[32..]);
        long version = BinaryPrimitives.ReadUInt32LittleEndian(info[36..]);
        long serial = BinaryPrimitives.ReadUInt32LittleEndian(info[40..]);
        long blob = BinaryPrimitives.ReadUInt32LittleEndian(info[44..]);
        if (info.Length < FixedInfoBytes + 4)
        {
            return null;
        }

        long reserved = BinaryPrimitives.ReadUInt32LittleEndian(info[48..]);

        // The two names are UTF-16 with a terminating null that their lengths do not count.
        long names = ((signer + 1) * 2) + ((issuer + 1) * 2);
        long start = FixedInfoBytes + 4 + names;
        if (version != 0
            || reserved != 0
            || signature is 0 or > MaxSignatureBytes
            || certificate is 0 or > SecurityLimits.MaxCertificateBytes
            || start + signature + certificate + serial + blob > info.Length)
        {
            return null;
        }

        return new CryptoApiCertificateInfo(
            algorithm, signTime, info.Slice((int)start, (int)signature).ToArray(), info.Slice((int)(start + signature), (int)certificate).ToArray());
    }

    // [MS-OFFCRYPTO] 2.5.1.5, GenerateSignatureHash: the class identifier of a storage, its streams by name and content, then its storages.
#pragma warning disable CA5351 // The format defines MD5; the signature is reported as weak.
    private static byte[] HashDocument(CfbStorage root, List<string> covered, OperationScope scope)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        bool isPpt = false;
        foreach (CfbEntry entry in root.Entries)
        {
            isPpt |= entry is CfbStreamEntry && string.Equals(entry.Name, "PowerPoint Document", StringComparison.Ordinal);
        }

        byte[] buffer = new byte[81_920];
        var pending = new Stack<(CfbStorage Storage, string? Name, string Path)>();
        pending.Push((root, null, string.Empty));
        Span<byte> classId = stackalloc byte[16];
        while (pending.Count > 0)
        {
            scope.Cancellation.ThrowIfCancellationRequested();
            (CfbStorage storage, string? name, string path) = pending.Pop();
            if (name is not null)
            {
                hash.AppendData(Encoding.Unicode.GetBytes(name));
            }

            _ = storage.ClassId.TryWriteBytes(classId);
            hash.AppendData(classId);
            var streams = new List<CfbStreamEntry>();
            var storages = new List<CfbStorage>();
            foreach (CfbEntry entry in storage.Entries)
            {
                if (entry is CfbStorage child && !s_excludedStorages.Contains(child.Name))
                {
                    storages.Add(child);
                }
                else if (entry is CfbStreamEntry stream && !s_excludedStreams.Contains(stream.Name))
                {
                    streams.Add(stream);
                }
            }

            streams.Sort(static (left, right) => CompareNames(left.Name, right.Name));
            storages.Sort(static (left, right) => CompareNames(left.Name, right.Name));
            foreach (CfbStreamEntry stream in streams)
            {
                covered.Add(path + stream.Name);
                hash.AppendData(Encoding.Unicode.GetBytes(stream.Name));
                if (isPpt && string.Equals(stream.Name, "Current User", StringComparison.Ordinal))
                {
                    continue;
                }

                using Stream content = stream.OpenRead();
                int read;
                while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
                {
                    hash.AppendData(buffer, 0, read);
                }
            }

            for (int i = storages.Count - 1; i >= 0; i--)
            {
                pending.Push((storages[i], storages[i].Name, path + storages[i].Name + "/"));
            }
        }

        return hash.GetHashAndReset();
    }

    private static DigitalSignature VerifyOne(
        CryptoApiCertificateInfo info,
        byte[] documentHash,
        List<string> covered,
        bool isProtected,
        VerificationOptions options,
        DateTimeOffset verificationTime)
    {
        var problems = new SignatureVerifier.ProblemList();
        var outcome = new SignatureVerifier.Outcome();
        X509Certificate2? certificate = null;
        try
        {
            certificate = X509CertificateLoader.LoadCertificate(info.Certificate);
        }
        catch (CryptographicException)
        {
            outcome.Fail(problems, SignatureProblemKind.MalformedSignature);
        }

        if (certificate is not null)
        {
            using RSA? key = certificate.GetRSAPublicKey();
            if (isProtected || key is null || info.HashAlgorithm != Md5AlgorithmId)
            {
                outcome.Unsupport(problems);
            }
            else
            {
                // Hfinal = H(Hdata + TimeStamp); the FILETIME has the low half first.
                byte[] signed = [.. documentHash, .. info.SignTime.AsSpan(4), .. info.SignTime.AsSpan(0, 4)];
                byte[] signature = [.. info.Signature];
                Array.Reverse(signature);
                if (!key.VerifyHash(MD5.HashData(signed), signature, HashAlgorithmName.MD5, RSASignaturePadding.Pkcs1))
                {
                    outcome.Fail(problems, SignatureProblemKind.SignatureValueInvalid);
                }

                if (options.AllowSha1)
                {
                    problems.Add(SignatureProblemKind.WeakAlgorithm);
                }
                else
                {
                    outcome.Fail(problems, SignatureProblemKind.WeakAlgorithm);
                }
            }

            SignatureVerifier.CheckChain(SignatureVerifier.EvaluateChain(certificate, options.ChainPolicy, verificationTime, []), problems, outcome);
        }

        SignatureProblem[] found = problems.ToArray();
        long time = ((long)BinaryPrimitives.ReadUInt32LittleEndian(info.SignTime) << 32) | BinaryPrimitives.ReadUInt32LittleEndian(info.SignTime.AsSpan(4));
        return new DigitalSignature(SignatureKind.BinaryCryptoApi, null, SignatureVerifier.Resolve(outcome.Validity, found), found)
        {
            Certificate = certificate,
            SigningTime = time > 0 && time <= DateTime.MaxValue.ToFileTimeUtc() ? DateTimeOffset.FromFileTime(time).ToUniversalTime() : null,
            SignatureAlgorithm = "RSA",
            DigestAlgorithm = "MD5",
            CoveredParts = covered,
            CoversDocument = !outcome.Failed && !outcome.Unsupported,
        };
    }
#pragma warning restore CA5351

    private static int CompareNames(string left, string right)
    {
        int order = string.CompareOrdinal(Printable(left), Printable(right));
        return order != 0 ? order : string.CompareOrdinal(left, right);
    }

    private static string Printable(string name)
    {
        var printable = new StringBuilder(name.Length);
        foreach (char character in name)
        {
            if (!char.IsControl(character))
            {
                printable.Append(character);
            }
        }

        return printable.ToString();
    }
}
