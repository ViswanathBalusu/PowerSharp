// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;

namespace PowerSharp.Formats.Pptx.Writer;

/// <summary>Adds signatures to a finished package.</summary>
internal interface ISignatureSigner
{
    /// <summary>Writes the signed package.</summary>
    /// <param name="package">The finished package, readable and seekable, at its start.</param>
    /// <param name="requests">The signatures to add, in order.</param>
    /// <param name="options">The options of the archive.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="scope">The operation of the save.</param>
    void Sign(Stream package, IReadOnlyList<SignatureRequest> requests, ZipWriteOptions options, Stream output, OperationScope scope);
}

/// <summary>
/// The last stage of a save with queued signatures (T32.06.01, FR-SEC-140, FR-SEC-164): the package is written completely to a <see cref="PackageSpool"/>,
/// with every other save-time change made, and the signer reads those final bytes. Nothing is written to the output before the signer runs.
/// </summary>
internal static class SignatureStage
{
    /// <summary>
    /// Checks, before anything is written, that every certificate has a private key that can sign with the algorithm asked for, and that the texts of
    /// the request can be written.
    /// </summary>
    /// <param name="requests">The requests.</param>
    /// <exception cref="ArgumentException">A certificate has no accessible RSA or ECDSA private key, or a request cannot be carried out; the message names the certificate.</exception>
    internal static void RequireSignable(IReadOnlyList<SignatureRequest> requests)
    {
        foreach (SignatureRequest request in requests)
        {
            X509Certificate2 certificate = request.Certificate;
            bool usable;
            try
            {
                using RSA? rsa = certificate.GetRSAPrivateKey();
                using ECDsa? ecdsa = rsa is null ? certificate.GetECDsaPrivateKey() : null;
                usable = rsa is not null || ecdsa is not null;
            }
            catch (CryptographicException)
            {
                usable = false;
            }

            if (!usable)
            {
                throw new ArgumentException(FormattableString.Invariant(
                    $"The certificate '{certificate.Subject}' (thumbprint {certificate.Thumbprint}) has no accessible private key that can sign. Nothing was written."));
            }

            if (request.Level != XadesLevel.BaselineB && request.TimestampClient is null)
            {
                throw SignatureAlgorithmSelector.Refused(certificate, "is to sign with a time-stamp, and the request has no TimestampClient");
            }

            if (request.Level >= XadesLevel.BaselineLT && request.ValidationData is null)
            {
                throw SignatureAlgorithmSelector.Refused(certificate, "is to sign with validation data, and the request has no ValidationData");
            }

            _ = SignatureAlgorithmSelector.Select(certificate, request.Algorithm, request.Hash);
            OfficeObjectBuilder.Validate(request);
            XadesBuilder.Validate(request);
        }
    }

    /// <summary>Writes the package and hands it to the signer.</summary>
    /// <param name="signer">The signer.</param>
    /// <param name="requests">The requests.</param>
    /// <param name="writePackage">Writes the complete unsigned package.</param>
    /// <param name="options">The options of the archive.</param>
    /// <param name="blobs">The store whose policy says where the unsigned package may wait (FR-SEC-009).</param>
    /// <param name="output">The output of the save.</param>
    /// <param name="scope">The operation of the save.</param>
    internal static void Run(ISignatureSigner signer, IReadOnlyList<SignatureRequest> requests, Action<Stream> writePackage, ZipWriteOptions options, BlobStore blobs, Stream output, OperationScope scope)
    {
        using var spool = new PackageSpool(blobs);
        writePackage(spool);
        using Stream complete = spool.OpenRead();
        signer.Sign(complete, requests, options, output, scope);
    }
}
