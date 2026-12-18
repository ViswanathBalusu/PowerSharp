// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;

namespace PowerSharp.Security.Signatures;

/// <summary>The fields of the <c>SignatureInfoV1</c> element of the Office object of a signature (FR-SEC-116).</summary>
/// <remarks>
/// Every value comes from the file and is untrusted data: sanitize text before it goes into a message. A field is <see langword="null"/> when it is
/// absent, and also when a number, a GUID or Base64 is not in the form it should have.
/// </remarks>
internal sealed record OfficeSignatureInfo
{
    /// <summary>Gets <c>SetupID</c>: the identifier of the signature line, or empty for a signature without one.</summary>
    internal string? SetupId { get; init; }

    /// <summary>Gets <c>SignatureText</c>: the text shown in the signature line.</summary>
    internal string? SignatureText { get; init; }

    /// <summary>Gets <c>SignatureImage</c>: the image shown in the signature line, decoded from Base64.</summary>
    internal byte[]? SignatureImage { get; init; }

    /// <summary>Gets <c>SignatureComments</c>, the "purpose for signing" that the signature exposes as <c>Comments</c>.</summary>
    internal string? Comments { get; init; }

    /// <summary>Gets <c>WindowsVersion</c>.</summary>
    internal string? WindowsVersion { get; init; }

    /// <summary>Gets <c>OfficeVersion</c>.</summary>
    internal string? OfficeVersion { get; init; }

    /// <summary>Gets <c>ApplicationVersion</c>.</summary>
    internal string? ApplicationVersion { get; init; }

    /// <summary>Gets <c>Monitors</c>: the number of monitors of the signing machine.</summary>
    internal int? Monitors { get; init; }

    /// <summary>Gets <c>HorizontalResolution</c> of the primary monitor.</summary>
    internal int? HorizontalResolution { get; init; }

    /// <summary>Gets <c>VerticalResolution</c> of the primary monitor.</summary>
    internal int? VerticalResolution { get; init; }

    /// <summary>Gets <c>ColorDepth</c> of the primary monitor.</summary>
    internal int? ColorDepth { get; init; }

    /// <summary>Gets <c>SignatureProviderId</c>: the class identifier of the signature provider.</summary>
    internal Guid? SignatureProviderId { get; init; }

    /// <summary>Gets <c>SignatureProviderUrl</c>, as written; it is never fetched.</summary>
    internal string? SignatureProviderUrl { get; init; }

    /// <summary>Gets <c>SignatureProviderDetails</c>.</summary>
    internal int? SignatureProviderDetails { get; init; }

    /// <summary>Gets <c>SignatureType</c>: 1 for a signature without a signature line, 2 for one with a signature line.</summary>
    internal int? SignatureType { get; init; }

    /// <summary>Gets <c>ManifestHashAlgorithm</c>: the digest identifier of the manifest references, as written.</summary>
    internal string? ManifestHashAlgorithm { get; init; }
}

/// <summary>Whether the Office object of a signature was found.</summary>
internal enum OfficeObjectStatus
{
    /// <summary>The signature has exactly one element with <c>Id="idOfficeObject"</c>, an <c>Object</c> child of the <c>Signature</c>, holding one <c>SignatureInfoV1</c> in place.</summary>
    Found,

    /// <summary>No element has <c>Id="idOfficeObject"</c>.</summary>
    ObjectMissing,

    /// <summary>More than one element has <c>Id="idOfficeObject"</c>.</summary>
    ObjectDuplicated,

    /// <summary>The element with <c>Id="idOfficeObject"</c> is not an <c>Object</c> child of the <c>Signature</c>.</summary>
    ObjectMisplaced,

    /// <summary>The object has no <c>SignatureInfoV1</c>, more than one, or one that is not the child of a <c>SignatureProperty</c> of a <c>SignatureProperties</c> of the object.</summary>
    InfoMissing,
}

/// <summary>The Office object of a signature (FR-SEC-116).</summary>
/// <param name="Status">Whether it was found.</param>
/// <param name="Info">The fields, when found.</param>
internal sealed record OfficeObjectResult(OfficeObjectStatus Status, OfficeSignatureInfo? Info)
{
    /// <summary>Gets a value indicating whether a verified reference of <c>SignedInfo</c> covers the <c>SignatureInfoV1</c> element.</summary>
    internal bool IsSigned { get; init; }
}

/// <summary>Where the signing time of a signature comes from (FR-SEC-117).</summary>
internal enum SigningTimeSource
{
    /// <summary>The XAdES <c>SigningTime</c> signed property.</summary>
    Xades,

    /// <summary>The <c>SignatureTime</c> signature property of the package object (ECMA-376-2).</summary>
    PackageSignatureTime,
}

/// <summary>The signing time of a signature, as the signer claims it (FR-SEC-117).</summary>
/// <param name="Time">The time.</param>
/// <param name="Source">Where it comes from.</param>
/// <param name="IsSigned">Whether a verified reference of <c>SignedInfo</c> covers the element that holds it.</param>
internal sealed record SigningTimeInfo(DateTimeOffset Time, SigningTimeSource Source, bool IsSigned);

/// <summary>The <c>SignatureTime</c> signature property of the package object (ECMA-376-2:2021 clause 13.2.4.21).</summary>
/// <param name="Element">The <c>SignatureTime</c> element.</param>
/// <param name="Format">The <c>Format</c> as written, or <see langword="null"/>.</param>
/// <param name="Value">The <c>Value</c> as written, or <see langword="null"/>.</param>
/// <param name="Time">The time, when the value is in the format it declares.</param>
internal sealed record PackageSignatureTime(XmlElement Element, string? Format, string? Value, DateTimeOffset? Time);

/// <summary>
/// Reads the Office object of an OPC signature (<c>idOfficeObject</c> with <c>SignatureInfoV1</c>, FR-SEC-116) and the signing time (FR-SEC-117).
/// </summary>
/// <remarks>
/// <para>
/// The Office object is looked up through <see cref="ReferenceGuard"/>, so a second element with its identifier makes it ambiguous instead of being
/// overlooked, and its <c>SignatureInfoV1</c> must be the only one in the object, as a child of a <c>SignatureProperty</c> of a <c>SignatureProperties</c> child of the object. The fields are read leniently:
/// their order is not checked, unknown elements are ignored, and a value that is not in its form is left out. Whether the fields are signed is
/// <see cref="OfficeObjectResult.IsSigned"/>.
/// </para>
/// <para>
/// The signing time is the XAdES <c>SigningTime</c> when present and valid, and otherwise the <c>SignatureTime</c> property of the package object, whose
/// <c>Value</c> is read in the <c>Format</c> it declares: one of the W3C date and time profiles that ECMA-376-2 allows (<c>YYYY</c>, <c>YYYY-MM</c>,
/// <c>YYYY-MM-DD</c>, <c>YYYY-MM-DDThh:mmTZD</c>, <c>YYYY-MM-DDThh:mm:ssTZD</c>, <c>YYYY-MM-DDThh:mm:ss.sTZD</c>). A time without a zone designator is
/// taken as UTC. It is the time the signer claims; only a time-stamp is a trusted time.
/// </para>
/// </remarks>
internal static class OfficeSignatureObject
{
    /// <summary>The <c>Id</c> of the Office object.</summary>
    internal const string OfficeObjectId = "idOfficeObject";

    /// <summary>The namespace of <c>SignatureInfoV1</c>.</summary>
    internal const string DigitalSignatureNamespace = "http://schemas.microsoft.com/office/2006/digsig";

    /// <summary>The OPC digital-signature namespace of <c>SignatureTime</c>.</summary>
    internal const string PackageSignatureNamespace = "http://schemas.openxmlformats.org/package/2006/digital-signature";

    private const int MaxNumberChars = 16;

    private static readonly Dictionary<string, string[]> s_timeFormats = new(StringComparer.Ordinal)
    {
        ["YYYY"] = ["yyyy"],
        ["YYYY-MM"] = ["yyyy'-'MM"],
        ["YYYY-MM-DD"] = ["yyyy'-'MM'-'dd"],
        ["YYYY-MM-DDThh:mmTZD"] = ["yyyy'-'MM'-'dd'T'HH':'mmK"],
        ["YYYY-MM-DDThh:mm:ssTZD"] = ["yyyy'-'MM'-'dd'T'HH':'mm':'ssK"],
        ["YYYY-MM-DDThh:mm:ss.sTZD"] =
        [
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fK",
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'ffK",
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fffK",
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'ffffK",
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fffffK",
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'ffffffK",
            "yyyy'-'MM'-'dd'T'HH':'mm':'ss'.'fffffffK",
        ],
    };

    /// <summary>Reads the Office object of a signature (FR-SEC-116).</summary>
    /// <param name="guard">The guard of the signature.</param>
    /// <param name="signedInfo">The outcome of <see cref="SignedInfoVerifier.Verify"/>, or <see langword="null"/> when it is not known whether the object is signed.</param>
    /// <returns>The object.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="guard"/> is <see langword="null"/>.</exception>
    internal static OfficeObjectResult Read(ReferenceGuard guard, SignedInfoVerification? signedInfo)
    {
        ArgumentNullException.ThrowIfNull(guard);
        switch (guard.Find(OfficeObjectId, out XmlElement? officeObject))
        {
            case IdLookup.Missing:
                return new OfficeObjectResult(OfficeObjectStatus.ObjectMissing, null);
            case IdLookup.Duplicated:
                return new OfficeObjectResult(OfficeObjectStatus.ObjectDuplicated, null);
            default:
                break;
        }

        if (!guard.IsSignatureObject(officeObject!))
        {
            return new OfficeObjectResult(OfficeObjectStatus.ObjectMisplaced, null);
        }

        if (FindProperty(officeObject!, DigitalSignatureNamespace, "SignatureInfoV1") is not { } info)
        {
            return new OfficeObjectResult(OfficeObjectStatus.InfoMissing, null);
        }

        return new OfficeObjectResult(OfficeObjectStatus.Found, ReadInfo(info)) { IsSigned = signedInfo?.Covers(info) ?? false };
    }

    /// <summary>Reads the <c>SignatureTime</c> property of the package object (FR-SEC-117).</summary>
    /// <param name="guard">The guard of the signature.</param>
    /// <returns>The property, or <see langword="null"/> when the package object is not in place or has no single <c>SignatureTime</c> in place.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="guard"/> is <see langword="null"/>.</exception>
    internal static PackageSignatureTime? ReadPackageSignatureTime(ReferenceGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        if (guard.Find(ManifestReferenceVerifier.PackageObjectId, out XmlElement? packageObject) != IdLookup.Unique
            || !guard.IsSignatureObject(packageObject!)
            || FindProperty(packageObject!, PackageSignatureNamespace, "SignatureTime") is not { } time)
        {
            return null;
        }

        string? format = ChildText(time, "Format");
        string? value = ChildText(time, "Value");
        DateTimeOffset? parsed = null;
        if (format is not null
            && value is not null
            && s_timeFormats.TryGetValue(format.Trim(), out string[]? formats)
            && DateTimeOffset.TryParseExact(value.Trim(), formats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset result))
        {
            parsed = result;
        }

        return new PackageSignatureTime(time, format, value, parsed);
    }

    /// <summary>Decides the signing time: the XAdES <c>SigningTime</c>, otherwise the package <c>SignatureTime</c> (FR-SEC-117).</summary>
    /// <param name="xades">The outcome of <see cref="XadesVerifier.Verify"/>, or <see langword="null"/>.</param>
    /// <param name="package">The package property, or <see langword="null"/>.</param>
    /// <param name="signedInfo">The outcome of <see cref="SignedInfoVerifier.Verify"/>, or <see langword="null"/>.</param>
    /// <returns>The time, or <see langword="null"/> when neither holds a valid time.</returns>
    internal static SigningTimeInfo? ResolveSigningTime(XadesVerification? xades, PackageSignatureTime? package, SignedInfoVerification? signedInfo)
    {
        if (xades is { Status: XadesStatus.Found, SigningTime: { } xadesTime })
        {
            return new SigningTimeInfo(xadesTime, SigningTimeSource.Xades, xades.SignedPropertiesCovered);
        }

        if (package is { Time: { } packageTime })
        {
            return new SigningTimeInfo(packageTime, SigningTimeSource.PackageSignatureTime, signedInfo?.Covers(package.Element) ?? false);
        }

        return null;
    }

    // The one element of a name inside the object, which must be the child of a SignatureProperty of a SignatureProperties child of the object.
    private static XmlElement? FindProperty(XmlElement owner, string namespaceUri, string localName)
    {
        XmlNodeList found = owner.GetElementsByTagName(localName, namespaceUri);
        if (found.Count != 1)
        {
            return null;
        }

        var element = (XmlElement)found[0]!;
        return element.ParentNode is XmlElement property
            && ManifestReferenceVerifier.IsDsig(property, "SignatureProperty")
            && property.ParentNode is XmlElement properties
            && ManifestReferenceVerifier.IsDsig(properties, "SignatureProperties")
            && ReferenceEquals(properties.ParentNode, owner)
            ? element
            : null;
    }

    private static OfficeSignatureInfo ReadInfo(XmlElement info)
    {
        var fields = new Dictionary<string, XmlElement>(StringComparer.Ordinal);
        for (XmlNode? child = info.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element && string.Equals(element.NamespaceURI, DigitalSignatureNamespace, StringComparison.Ordinal))
            {
                fields.TryAdd(element.LocalName, element);
            }
        }

        return new OfficeSignatureInfo
        {
            SetupId = Text(fields, "SetupID"),
            SignatureText = Text(fields, "SignatureText"),
            SignatureImage = Base64(fields, "SignatureImage"),
            Comments = Text(fields, "SignatureComments"),
            WindowsVersion = Text(fields, "WindowsVersion"),
            OfficeVersion = Text(fields, "OfficeVersion"),
            ApplicationVersion = Text(fields, "ApplicationVersion"),
            Monitors = Number(fields, "Monitors"),
            HorizontalResolution = Number(fields, "HorizontalResolution"),
            VerticalResolution = Number(fields, "VerticalResolution"),
            ColorDepth = Number(fields, "ColorDepth"),
            SignatureProviderId = Guid.TryParse(Text(fields, "SignatureProviderId")?.Trim(), out Guid provider) ? provider : null,
            SignatureProviderUrl = Text(fields, "SignatureProviderUrl"),
            SignatureProviderDetails = Number(fields, "SignatureProviderDetails"),
            SignatureType = Number(fields, "SignatureType"),
            ManifestHashAlgorithm = Text(fields, "ManifestHashAlgorithm"),
        };
    }

    // The text of a field that holds only text; a field with child elements is not in its form.
    private static string? Text(Dictionary<string, XmlElement> fields, string name)
    {
        if (!fields.TryGetValue(name, out XmlElement? element))
        {
            return null;
        }

        for (XmlNode? child = element.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child.NodeType == XmlNodeType.Element)
            {
                return null;
            }
        }

        return element.InnerText;
    }

    private static int? Number(Dictionary<string, XmlElement> fields, string name)
    {
        string? text = Text(fields, name)?.Trim();
        return text is { Length: > 0 and <= MaxNumberChars } && int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ? value : null;
    }

    private static byte[]? Base64(Dictionary<string, XmlElement> fields, string name)
    {
        if (Text(fields, name) is not { } text)
        {
            return null;
        }

        byte[] buffer = new byte[(text.Length / 4 * 3) + 3];
        return Convert.TryFromBase64String(text, buffer, out int written) ? buffer.AsSpan(0, written).ToArray() : null;
    }

    private static string? ChildText(XmlElement parent, string localName)
    {
        for (XmlNode? child = parent.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is XmlElement element
                && string.Equals(element.LocalName, localName, StringComparison.Ordinal)
                && string.Equals(element.NamespaceURI, PackageSignatureNamespace, StringComparison.Ordinal))
            {
                return element.InnerText;
            }
        }

        return null;
    }
}
