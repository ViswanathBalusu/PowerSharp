// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;

namespace PowerSharp.Formats.Pptx.Writer;

/// <summary>Adds signatures to a finished package.</summary>
internal interface ISignatureSigner
{
    /// <summary>Writes the signed package.</summary>
    /// <param name="package">The finished package, readable and seekable, at its start.</param>
    /// <param name="requests">The signatures to add, in order.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="scope">The operation of the save.</param>
    void Sign(Stream package, IReadOnlyList<SignatureRequest> requests, Stream output, OperationScope scope);
}

/// <summary>
/// The last stage of a save with queued signatures (T32.06.01, FR-SEC-140, FR-SEC-164): the package is written completely to a temporary file,
/// with every other save-time change made, and the signer reads those final bytes. Nothing is written to the output before the signer runs.
/// </summary>
internal static class SignatureStage
{
    /// <summary>Checks, before anything is written, that every certificate has a private key that can sign.</summary>
    /// <param name="requests">The requests.</param>
    /// <exception cref="ArgumentException">A certificate has no accessible RSA or ECDSA private key; the message names it.</exception>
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
        }
    }

    /// <summary>Writes the package and hands it to the signer.</summary>
    /// <param name="signer">The signer.</param>
    /// <param name="requests">The requests.</param>
    /// <param name="writePackage">Writes the complete unsigned package.</param>
    /// <param name="output">The output of the save.</param>
    /// <param name="scope">The operation of the save.</param>
    internal static void Run(ISignatureSigner signer, IReadOnlyList<SignatureRequest> requests, Action<Stream> writePackage, Stream output, OperationScope scope)
    {
        using FileStream complete = scope.TemporaryFiles.Create();
        writePackage(complete);
        complete.Position = 0;
        signer.Sign(complete, requests, output, scope);
    }
}
