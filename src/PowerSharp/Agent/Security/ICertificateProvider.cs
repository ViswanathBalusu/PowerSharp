// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Security.Cryptography.X509Certificates;

namespace PowerSharp.Security;

/// <summary>
/// Resolves the name of a certificate to the certificate (spec 32 section 12, FR-SEC-302). The host implements it; the library never searches
/// certificate stores or files on its own.
/// </summary>
/// <remarks>
/// Operations carry a certificate only as a reference name (the <c>certificateRef</c> of an operation), never as a certificate file, key or
/// password. Every call returns an instance that the caller owns and disposes. A provider must not put key material or the reference of a
/// certificate that is not found in an exception message.
/// </remarks>
public interface ICertificateProvider
{
    /// <summary>Resolves a reference name to a certificate.</summary>
    /// <param name="reference">The reference name chosen by the host, for example the <c>certificateRef</c> of an operation.</param>
    /// <returns>A certificate that the caller disposes, with its private key when the host has it, or <see langword="null"/> when the host has no certificate of that name.</returns>
    X509Certificate2? GetCertificate(string reference);
}
