// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// The archive time-stamp of a XAdES signature of level B-LTA (T32.08.02, FR-SEC-146): what it is over, and how it is obtained and stored (ETSI EN 319 132-1
/// V1.3.1 clause 5.5.2).
/// </summary>
internal static class ArchiveTimestamp
{
    /// <summary>The local name of the element, in the XAdES 1.4.1 namespace.</summary>
    internal const string ElementName = "ArchiveTimeStamp";

    private const string TimestampId = "idArchiveTimeStamp";

    /// <summary>Obtains an archive time-stamp through the client of the caller and appends it to the unsigned properties.</summary>
    /// <param name="signature">The complete <c>Signature</c> element.</param>
    /// <param name="unsigned">Its <c>UnsignedSignatureProperties</c> element.</param>
    /// <param name="signed">The elements that <c>SignedInfo</c> refers to, in the order of the references, each with inclusive C14N 1.0 as its transform.</param>
    /// <param name="request">The request.</param>
    /// <param name="signingTime">The signing time.</param>
    /// <param name="scope">The operation.</param>
    /// <exception cref="ArgumentException">The token is not one over the signature, or does not verify; nothing is written.</exception>
    internal static void Append(XmlElement signature, XmlElement unsigned, IReadOnlyList<XmlElement> signed, SignatureRequest request, DateTimeOffset signingTime, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(unsigned);
        ArgumentNullException.ThrowIfNull(signed);
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(scope);
        var references = new List<SignedElement>(signed.Count);
        foreach (XmlElement element in signed)
        {
            references.Add(new SignedElement(element, CanonicalizationAlgorithm.C14N10, null));
        }

        byte[] imprint = ComputeImprint(signature, unsigned, null, references, CanonicalizationAlgorithm.C14N10, TimestampStage.HashOf(request));
        ReadOnlyMemory<byte> token = TimestampStage.GetToken(request, imprint, signingTime, "B-LTA", scope);
        int earlier = 0;
        for (XmlNode? child = unsigned.FirstChild; child is not null; child = child.NextSibling)
        {
            earlier += child is XmlElement && child.LocalName == ElementName ? 1 : 0;
        }

        XmlElement timestamp = SignatureXml.Append(unsigned, "xa", ElementName, XadesVerifier.Xades141Namespace);
        SignatureXml.Declare(timestamp);

        // An identifier occurs once in a signature, and a time-stamp that renews another one stands beside it.
        timestamp.SetAttribute("Id", earlier == 0 ? TimestampId : string.Create(CultureInfo.InvariantCulture, $"{TimestampId}{earlier + 1}"));
        TimestampStage.AppendToken(timestamp, token);
    }

    /// <summary>
    /// Computes the message imprint (clause 5.5.2.3, all unsigned properties below one parent): what the references of <c>SignedInfo</c> refer to, then
    /// <c>SignedInfo</c>, <c>SignatureValue</c> and <c>KeyInfo</c>, then the unsigned signature properties before the time-stamp, then every <c>Object</c>
    /// except the one with the qualifying properties.
    /// </summary>
    /// <param name="signature">The <c>Signature</c> element.</param>
    /// <param name="unsigned">Its <c>UnsignedSignatureProperties</c> element.</param>
    /// <param name="timestamp">The time-stamp, a child of <paramref name="unsigned"/>, or <see langword="null"/> for one that is still to be appended.</param>
    /// <param name="references">What the references of <c>SignedInfo</c> refer to, in their order.</param>
    /// <param name="canonicalization">The canonicalization that the time-stamp names.</param>
    /// <param name="digest">The hash of the imprint.</param>
    /// <returns>The imprint.</returns>
    internal static byte[] ComputeImprint(
        XmlElement signature,
        XmlElement unsigned,
        XmlElement? timestamp,
        IReadOnlyList<SignedElement> references,
        CanonicalizationAlgorithm canonicalization,
        DigestAlgorithm digest)
    {
        ArgumentNullException.ThrowIfNull(signature);
        ArgumentNullException.ThrowIfNull(unsigned);
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(canonicalization);
        ArgumentNullException.ThrowIfNull(digest);
        using var hash = IncrementalHash.CreateHash(digest.Name);
        foreach (SignedElement reference in references)
        {
            hash.AppendData((reference.Transform ?? canonicalization).CanonicalizeElement(reference.Target, includeComments: false, reference.PrefixList));
        }

        var objects = new List<XmlElement>();
        for (XmlNode? child = signature.FirstChild; child is not null; child = child.NextSibling)
        {
            if (child is not XmlElement element)
            {
                continue;
            }

            if (ManifestReferenceVerifier.IsDsig(element, "Object"))
            {
                if (!Holds(element, unsigned))
                {
                    objects.Add(element);
                }
            }
            else if (ManifestReferenceVerifier.IsDsig(element, "SignedInfo") || ManifestReferenceVerifier.IsDsig(element, "SignatureValue") || ManifestReferenceVerifier.IsDsig(element, "KeyInfo"))
            {
                // The schema of XML-DSig has them in this order, and the verification of SignedInfo has checked it.
                Append(element);
            }
        }

        for (XmlNode? child = unsigned.FirstChild; child is not null && !ReferenceEquals(child, timestamp); child = child.NextSibling)
        {
            if (child is XmlElement element)
            {
                Append(element);
            }
        }

        foreach (XmlElement element in objects)
        {
            Append(element);
        }

        return hash.GetHashAndReset();

        void Append(XmlElement element)
        {
            hash.AppendData(canonicalization.CanonicalizeElement(element, canonicalization.WithComments, prefixList: null));
        }
    }

    private static bool Holds(XmlElement ancestor, XmlElement element)
    {
        for (XmlNode? node = element; node is not null; node = node.ParentNode)
        {
            if (ReferenceEquals(node, ancestor))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>What a reference of <c>SignedInfo</c> refers to, with the transform that makes octets of it.</summary>
    /// <param name="Target">The element.</param>
    /// <param name="Transform">The canonicalization of the reference, or <see langword="null"/> when it has none.</param>
    /// <param name="PrefixList">The prefix list of exclusive canonicalization, or <see langword="null"/>.</param>
    internal readonly record struct SignedElement(XmlElement Target, CanonicalizationAlgorithm? Transform, string? PrefixList);
}
