// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography;

namespace PowerSharp.Provenance.Signing;

/// <summary>
/// What a time-stamping authority is asked to stamp: the <c>MessageImprint</c> of an RFC 3161 <c>TimeStampReq</c>, that is
/// a digest and the hash algorithm that produced it.
/// </summary>
/// <remarks>
/// The digest is computed by the library over the COSE <c>Sig_structure</c> with the context <c>CounterSignature</c>, whose
/// payload is the serialized <c>signature</c> byte string of the claim signature (C2PA, "Time-stamps", the version 2
/// time-stamp). The client turns it into a <c>TimeStampReq</c> (with <c>certReq</c> asserted, as C2PA requires), sends it
/// to its authority and returns the token. Only the library creates instances.
/// </remarks>
public sealed class TimestampRequest
{
    private readonly byte[] _messageImprint;

    internal TimestampRequest(HashAlgorithmName hashAlgorithm, string hashAlgorithmOid, byte[] messageImprint)
    {
        HashAlgorithm = hashAlgorithm;
        HashAlgorithmOid = hashAlgorithmOid;
        _messageImprint = messageImprint;
    }

    /// <summary>Gets the hash algorithm of <see cref="MessageImprint"/>: SHA-256, SHA-384 or SHA-512, by the claim signature's algorithm.</summary>
    public HashAlgorithmName HashAlgorithm { get; }

    /// <summary>Gets the object identifier of <see cref="HashAlgorithm"/> as dotted decimal text (for example <c>2.16.840.1.101.3.4.2.1</c> for SHA-256).</summary>
    public string HashAlgorithmOid { get; }

    /// <summary>Gets the digest to stamp (the <c>hashedMessage</c> of the <c>MessageImprint</c>).</summary>
    public ReadOnlyMemory<byte> MessageImprint => _messageImprint;
}

/// <summary>
/// Supplies an RFC 3161 time-stamp token for a claim signature (FR-ENH-167). The library never opens a network
/// connection: a caller that wants a trusted time-stamp implements this interface (typically a thin client of a
/// time-stamping authority that lives outside the library) and passes it in. Without a client the signature carries no
/// time-stamp and no network access happens.
/// </summary>
/// <remarks>
/// The token goes into the COSE unprotected header as <c>sigTst2</c> (a <c>tstContainer</c> with one <c>tstToken</c>,
/// the token as a byte string), as the current C2PA specification asks. The library only checks that the token is a DER
/// <c>SEQUENCE</c>; verifying it against the authority's certificate is the validator's job. The method is synchronous
/// because claim signing is; wrap an asynchronous client in a blocking adapter on the caller's side.
/// </remarks>
public interface ITimestampClient
{
    /// <summary>Requests a time-stamp token.</summary>
    /// <param name="request">The digest to stamp and its hash algorithm.</param>
    /// <returns>The DER-encoded RFC 3161 <c>TimeStampToken</c> (a CMS <c>ContentInfo</c>) that the authority issued.</returns>
    byte[] GetTimestampToken(TimestampRequest request);
}
