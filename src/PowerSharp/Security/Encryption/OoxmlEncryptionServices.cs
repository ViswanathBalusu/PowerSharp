// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The decryptor services of OOXML packages that agile and standard encryption protect (spec 32 sections 4.2 and 4.3): the verifier of the password of
/// <c>EncryptionInfo</c>, which <see cref="EncryptionServices.BuiltIn"/> lists so that <see cref="SecurityInspector.CheckPassword(Stream, OperationScope, string?, SecretValue, IEncryptionServices?)"/>
/// and the loader reach it (T32.01.02, T32.01.03).
/// </summary>
/// <remarks>
/// <see cref="Describe"/> answers <see langword="null"/>: the inspector describes the OOXML schemes from the descriptor itself. <see cref="OpenVerifier"/>
/// reads the <c>EncryptionInfo</c> stream, within the limit of <see cref="EncryptionInfoReader.MaxEncryptionInfoBytes"/>, with
/// <see cref="EncryptionInfoReader"/> and opens the verifier of the scheme. It reads no byte of <c>EncryptedPackage</c> (FR-SEC-004).
/// </remarks>
internal sealed class OoxmlEncryptionServices : IEncryptionServices
{
    private const string EncryptionInfoName = "EncryptionInfo";

    /// <inheritdoc/>
    public EncryptionDescription? Describe(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        return null;
    }

    /// <inheritdoc/>
    /// <exception cref="UnsupportedFormatException">The scheme or an algorithm is not supported (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The <c>EncryptionInfo</c> is missing or damaged (PS3208).</exception>
    public IPasswordVerifier? OpenVerifier(EncryptedContainerInfo container, Stream source, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(scope);
        if (container.Scheme is not (EncryptedContainerScheme.Agile or EncryptedContainerScheme.Standard))
        {
            return null;
        }

        EncryptionInfoReadResult result = ReadEncryptionInfo(source, scope);
        if (result.Agile is { } agile)
        {
            return new AgilePasswordVerifier(agile, scope);
        }

        return result.Standard is { } standard
            ? new StandardPasswordVerifier(standard, scope)
            : null;
    }

    private static EncryptionInfoReadResult ReadEncryptionInfo(Stream source, OperationScope scope)
    {
        long start = source.Position;
        try
        {
            source.Position = 0;
            using var file = CompoundFile.Open(source, scope);
            CfbStreamEntry entry = file.Root.GetStream(EncryptionInfoName)
                ?? throw AgileKeyDerivation.Fail(scope, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "The compound file has no EncryptionInfo stream.", structural: true);

            // One byte more than the limit is read, so that the reader rejects a stream that is too large without the stream being read to its end.
            int count = (int)Math.Min(entry.Length, EncryptionInfoReader.MaxEncryptionInfoBytes + 1L);
            byte[] bytes = new byte[count];
            using Stream stream = entry.OpenRead();
            int read = stream.ReadAtLeast(bytes, count, throwOnEndOfStream: false);
            return EncryptionInfoReader.Read(bytes.AsMemory(0, read), scope);
        }
        finally
        {
            source.Position = start;
        }
    }
}
