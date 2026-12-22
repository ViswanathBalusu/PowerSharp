// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Turns the <c>secretRef</c> and <c>certificateRef</c> of an operation into the secret or certificate of the host (spec 32 section 12,
/// FR-SEC-302), and states the schema of those members. The operations of T32.14.03 to T32.14.05 use it.
/// </summary>
/// <remarks>
/// An agent can put a password where the reference belongs, so an error names the member and never repeats the value (FR-SEC-304).
/// </remarks>
internal sealed class SecretReferenceResolver
{
    /// <summary>The operation error of a secret reference that the host does not know.</summary>
    internal const string UnknownSecret = "PSA3201";

    /// <summary>The operation error of a certificate reference that the host does not know, or of a certificate without a private key.</summary>
    internal const string UnknownCertificate = "PSA3202";

    /// <summary>The longest reference name in characters.</summary>
    internal const int MaxReferenceLength = 256;

    /// <summary>The schema of a <c>secretRef</c> member.</summary>
    internal const string SecretRefSchema =
        """{ "type": "string", "minLength": 1, "maxLength": 256, "description": "The name of a secret that the host holds. Never the secret itself." }""";

    /// <summary>The schema of a <c>certificateRef</c> member.</summary>
    internal const string CertificateRefSchema =
        """{ "type": "string", "minLength": 1, "maxLength": 256, "description": "The name of a certificate that the host holds. Never a certificate, key or password." }""";

    private readonly ISecretProvider? _secrets;
    private readonly ICertificateProvider? _certificates;

    internal SecretReferenceResolver(ISecretProvider? secrets, ICertificateProvider? certificates)
    {
        _secrets = secrets;
        _certificates = certificates;
    }

    /// <summary>
    /// Gets the schema of the parameters of an operation that takes a reference: the reference members and the members given, and no other
    /// property, so that a literal secret such as <c>password</c> is rejected.
    /// </summary>
    /// <param name="operation">The <c>op</c> name.</param>
    /// <param name="secretRef">Whether the operation requires a <c>secretRef</c>.</param>
    /// <param name="certificateRef">Whether the operation requires a <c>certificateRef</c>.</param>
    /// <returns>The schema.</returns>
    internal static JsonElement ParameterSchema(string operation, bool secretRef, bool certificateRef)
    {
        ArgumentException.ThrowIfNullOrEmpty(operation);
        string properties = "\"op\": { \"const\": \"" + JsonEncodedText.Encode(operation).ToString() + "\" }";
        string required = "\"op\"";
        if (secretRef)
        {
            properties += ", \"secretRef\": " + SecretRefSchema;
            required += ", \"secretRef\"";
        }

        if (certificateRef)
        {
            properties += ", \"certificateRef\": " + CertificateRefSchema;
            required += ", \"certificateRef\"";
        }

        using var document = JsonDocument.Parse(
            "{ \"type\": \"object\", \"properties\": { " + properties + " }, \"required\": [" + required + "], \"additionalProperties\": false }");
        return document.RootElement.Clone();
    }

    /// <summary>Resolves a secret reference, reporting PSA3201 when the host has none of that name.</summary>
    /// <param name="context">The validation of the operation.</param>
    /// <param name="relativePointer">The pointer of the reference member, such as <c>/secretRef</c>.</param>
    /// <param name="reference">The reference name.</param>
    /// <returns>The secret, which the caller disposes, or <see langword="null"/> after an error was reported.</returns>
    internal SecretValue? ResolveSecret(ValidationContext context, string relativePointer, string? reference)
    {
        ArgumentNullException.ThrowIfNull(context);
        SecretValue? secret = IsName(reference) ? _secrets?.GetSecret(reference!) : null;
        if (secret is null)
        {
            context.Report(
                UnknownSecret,
                relativePointer,
                _secrets is null ? "The host has no secret provider, so no secretRef can be used." : "The host has no secret of this name.",
                hint: "Use the name of a secret that the host registered; never put the secret itself in an operation.");
        }

        return secret;
    }

    /// <summary>Resolves a certificate reference, reporting PSA3202 when the host has none of that name or the private key is missing.</summary>
    /// <param name="context">The validation of the operation.</param>
    /// <param name="relativePointer">The pointer of the reference member, such as <c>/certificateRef</c>.</param>
    /// <param name="reference">The reference name.</param>
    /// <param name="requirePrivateKey">Whether the operation signs or decrypts with the certificate.</param>
    /// <returns>The certificate, which the caller disposes, or <see langword="null"/> after an error was reported.</returns>
    internal X509Certificate2? ResolveCertificate(ValidationContext context, string relativePointer, string? reference, bool requirePrivateKey)
    {
        ArgumentNullException.ThrowIfNull(context);
        X509Certificate2? certificate = IsName(reference) ? _certificates?.GetCertificate(reference!) : null;
        if (certificate is null)
        {
            context.Report(
                UnknownCertificate,
                relativePointer,
                _certificates is null ? "The host has no certificate provider, so no certificateRef can be used." : "The host has no certificate of this name.",
                hint: "Use the name of a certificate that the host registered.");
            return null;
        }

        if (requirePrivateKey && !certificate.HasPrivateKey)
        {
            certificate.Dispose();
            context.Report(
                UnknownCertificate,
                relativePointer,
                "The certificate of this name has no private key.",
                hint: "Use a certificate whose private key the host holds.");
            return null;
        }

        return certificate;
    }

    private static bool IsName(string? reference)
    {
        return !string.IsNullOrEmpty(reference) && reference.Length <= MaxReferenceLength;
    }
}
