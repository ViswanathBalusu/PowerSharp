// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Reflection;
using System.Xml;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Builds the Office object of a new signature (T32.06.04, FR-SEC-143, SR-SEC-010; [MS-OFFCRYPTO] 2.5.2.5): <c>SignatureInfoV1</c> with the comments,
/// the type of a signature that is not printed, the manifest hash and the version of the library.
/// </summary>
/// <remarks>
/// Nothing describes the computer (FR-SEC-143): the versions of the operating system and the suite are empty, and the number, size and colour depth
/// of the monitors are omitted, because the schema has no empty value for them.
/// </remarks>
internal static class OfficeObjectBuilder
{
    /// <summary>The longest comment ([MS-OFFCRYPTO] 2.5.2.5, <c>ST_SignatureComments</c>).</summary>
    internal const int MaxCommentChars = 255;

    // ST_Version of the same section.
    private const int MaxVersionChars = 64;
    private const string VersionPrefix = "PowerSharp ";

    // The default signature provider ([MS-OFFCRYPTO] note 33).
    private const string DefaultProvider = "{00000000-0000-0000-0000-000000000000}";

    private static readonly string s_applicationVersion = BuildApplicationVersion();

    /// <summary>Gets the text of <c>ApplicationVersion</c>: "PowerSharp" and the version of the library.</summary>
    internal static string ApplicationVersion => s_applicationVersion;

    /// <summary>Checks that the comments of a request can be written.</summary>
    /// <param name="request">The request.</param>
    /// <exception cref="ArgumentException">The comments are too long or hold a character that XML forbids.</exception>
    internal static void Validate(SignatureRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Comments is not { } comments)
        {
            return;
        }

        if (comments.Length > MaxCommentChars)
        {
            throw SignatureAlgorithmSelector.Refused(request.Certificate, FormattableString.Invariant($"is to sign with comments of {comments.Length} characters; a signature holds at most {MaxCommentChars}"));
        }

        if (!SignatureXml.IsWritable(comments))
        {
            throw SignatureAlgorithmSelector.Refused(request.Certificate, "is to sign with comments that hold a character XML does not allow");
        }
    }

    /// <summary>Appends the Office object to a signature.</summary>
    /// <param name="signature">The <c>Signature</c> element.</param>
    /// <param name="request">The request.</param>
    /// <param name="digest">The digest algorithm of the manifest.</param>
    /// <returns>The <c>Object</c> element.</returns>
    internal static XmlElement Append(XmlElement signature, SignatureRequest request, DigestAlgorithm digest)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(digest);
        XmlElement officeObject = SignatureXml.Dsig(signature, "Object");
        officeObject.SetAttribute("Id", OfficeSignatureObject.OfficeObjectId);
        XmlElement property = SignatureXml.Dsig(SignatureXml.Dsig(officeObject, "SignatureProperties"), "SignatureProperty");
        property.SetAttribute("Target", SignatureXml.SignatureTarget);
        XmlElement info = SignatureXml.Append(property, string.Empty, "SignatureInfoV1", OfficeSignatureObject.DigitalSignatureNamespace);
        SignatureXml.Declare(info);

        // The order of the schema.
        Child(info, "SetupID", null);
        Child(info, "SignatureText", null);
        Child(info, "SignatureImage", null);
        Child(info, "SignatureComments", SignatureXml.LineFeeds(request.Comments));
        Child(info, "WindowsVersion", null);
        Child(info, "OfficeVersion", null);
        Child(info, "ApplicationVersion", s_applicationVersion);
        Child(info, "SignatureProviderId", DefaultProvider);
        Child(info, "SignatureProviderUrl", null);
        Child(info, "SignatureProviderDetails", "0");
        Child(info, "SignatureType", "1");

        // The schema has ManifestHashAlgorithm only after the three elements of a delegated signature.
        Child(info, "DelegateSuggestedSigner", null);
        Child(info, "DelegateSuggestedSigner2", null);
        Child(info, "DelegateSuggestedSignerEmail", null);
        Child(info, "ManifestHashAlgorithm", digest.Uri);
        return officeObject;
    }

    private static void Child(XmlElement info, string name, string? text)
    {
        SignatureXml.Append(info, string.Empty, name, OfficeSignatureObject.DigitalSignatureNamespace, text);
    }

    private static string BuildApplicationVersion()
    {
        Assembly assembly = typeof(OfficeObjectBuilder).Assembly;
        string? version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (version is not null && version.IndexOf('+', StringComparison.Ordinal) is >= 0 and int metadata)
        {
            version = version[..metadata];
        }

        string text = VersionPrefix + (string.IsNullOrEmpty(version) ? assembly.GetName().Version?.ToString(3) ?? "0.0.0" : version);
        return text.Length > MaxVersionChars ? text[..MaxVersionChars] : text;
    }
}
