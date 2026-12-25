// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Signing;

/// <summary>Signs a finished file at the level of the options (spec 27 section 6.16).</summary>
/// <param name="options">The options.</param>
/// <param name="signingTime">The signing time.</param>
/// <param name="file">The file.</param>
/// <param name="reporter">Receives <c>PS2738</c>, or <see langword="null"/>.</param>
internal sealed class PdfDocumentSigner(PdfSignatureOptions options, DateTimeOffset signingTime, PackageSpool file, DiagnosticsReporter? reporter)
{
    /// <summary>Signs the file.</summary>
    /// <param name="revision">The file as it was written.</param>
    /// <param name="places">The places of the signature.</param>
    /// <param name="fields">The writer of the fields.</param>
    /// <param name="ct">A token that cancels the work.</param>
    /// <returns>The file with its signatures.</returns>
    public async ValueTask<ByteRangePatcher> SignAsync(PdfRevision revision, SignaturePlaceholder places, SignatureFieldWriter fields, CancellationToken ct)
    {
        HashAlgorithmName hash = options.Digest;
        var patcher = new ByteRangePatcher(file);
        patcher.PatchRange(places);
        byte[] digest = patcher.Hash(places, hash, ct);
        (byte[] cms, byte[] signature) = await PadesCmsBuilder.SignAsync(options.Signer, digest, hash, ct).ConfigureAwait(false);
        byte[]? token = null;
        if (options.Level >= PadesLevel.BT)
        {
            token = await SignatureTimestamper.GetTokenAsync(options, CryptographicOperations.HashData(hash, signature), signingTime, ct).ConfigureAwait(false);
            cms = PadesCmsBuilder.AddTimestamp(cms, token);
        }

        patcher.PatchContents(places, cms, reporter);
        if (options.Level >= PadesLevel.BLT)
        {
            List<PdfValidationData> data = await GetValidationDataAsync(token!, ct).ConfigureAwait(false);
            revision = DssIncrementalUpdate.Append(file, revision, data, Identify(digest, 1));
        }

        if (options.Level == PadesLevel.BLTA)
        {
            (_, SignaturePlaceholder stamp) = DocumentTimestampUpdate.Append(file, revision, fields, Identify(digest, 2));
            patcher.PatchRange(stamp);
            byte[] document = patcher.Hash(stamp, hash, ct);
            patcher.PatchContents(stamp, await SignatureTimestamper.GetTokenAsync(options, document, signingTime, ct).ConfigureAwait(false), reporter);
        }

        return patcher;
    }

    // The second half of the file identifier changes with the file: the digest of the signed bytes and the number of the update.
    private static byte[] Identify(byte[] digest, byte update)
    {
        return SHA256.HashData([.. digest, update])[..PdfFileStructure.FileIdentifierLength];
    }

    // ETSI EN 319 142-1 section 6.3: B-LT has the data for the certificates of the signature and of its time-stamp.
    private async ValueTask<List<PdfValidationData>> GetValidationDataAsync(byte[] token, CancellationToken ct)
    {
        var data = new List<PdfValidationData>();
        await AddAsync(data, options.Signer.Certificates, ct).ConfigureAwait(false);
        var stamp = new SignedCms();
        stamp.Decode(token);
        X509Certificate2Collection certificates = stamp.Certificates;
        try
        {
            var chain = new List<X509Certificate2>(certificates.Count);
            using X509Certificate2? authority = stamp.SignerInfos[0].Certificate;
            foreach (X509Certificate2 certificate in certificates)
            {
                chain.Insert(certificate.Equals(authority) ? 0 : chain.Count, certificate);
            }

            await AddAsync(data, chain, ct).ConfigureAwait(false);
        }
        finally
        {
            foreach (X509Certificate2 certificate in certificates)
            {
                certificate.Dispose();
            }
        }

        return data;
    }

    // The certificates themselves are always in the store; the callback adds those of the issuers.
    private async ValueTask AddAsync(List<PdfValidationData> data, IReadOnlyList<X509Certificate2> chain, CancellationToken ct)
    {
        data.Add(new PdfValidationData([.. chain.Select(static certificate => certificate.RawData)], [], []));
        PdfValidationData? found = await options.ValidationData!(chain, ct).ConfigureAwait(false);
        if (found is not null)
        {
            data.Add(found);
        }
    }
}
