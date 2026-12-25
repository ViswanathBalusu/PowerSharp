// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>The signatures of a loaded binary file for the signature list of its presentation (T32.09.05): first the XML signatures (FR-SEC-170), then those of the CryptoAPI (FR-SEC-171).</summary>
internal static class BinarySignatures
{
    /// <summary>Gives what verifies the signatures of a kept file each time it is called. The signatures cover the streams as they are in the file, so an encrypted one is not decrypted.</summary>
    /// <param name="blobs">The store of the presentation.</param>
    /// <param name="file">The file as it was loaded.</param>
    /// <param name="load">The options of the load, for the limits and the clock.</param>
    /// <returns>The verifier.</returns>
    internal static Func<VerificationOptions?, IReadOnlyList<DigitalSignature>> CreateVerifier(BlobStore blobs, BlobId file, LoadOptions load)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        ArgumentNullException.ThrowIfNull(load);
        return options =>
        {
            // The load reported what is wrong with the file already.
            using var scope = new OperationScope(load.Limits, new DiagnosticsReporter(DiagnosticsSinks.Null), timeProvider: load.TimeProvider);
            using Stream stream = blobs.Get(file).OpenRead();
            using var compound = CompoundFile.Open(stream, scope);
            return [.. BinaryXmlSignatureReader.Verify(compound.Root, options, scope), .. CryptoApiSignatureReader.Verify(compound.Root, options, scope)];
        };
    }
}
