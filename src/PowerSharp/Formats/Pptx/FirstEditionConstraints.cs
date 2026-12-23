// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Formats.Pptx;

/// <summary>
/// What <see cref="OoxmlConformance.Ecma376First"/> output writes differently from Transitional output, besides leaving out <c>conformance</c> and writing
/// percentages and measures as integers (spec 21 section 6.9, FR-PPTX-185).
/// </summary>
/// <remarks>
/// <b>Constructs.</b> The only construct of the writer that the first edition is known not to read is the ISO form of <c>p:modifyVerifier</c>
/// (<c>algorithmName</c>, <c>hashValue</c>, <c>saltValue</c>, <c>spinValue</c>). It is written in the form of ECMA-376 1st edition Part 4 section 4.3.1.17, which names the
/// hash by its CryptoAPI identifier. Both forms hash the same way ([MS-OI29500] 2.1.1104), so that the password stays the one that was set. Extensions stay in
/// <c>extLst</c>, which a first-edition reader ignores.
/// </remarks>
internal static class FirstEditionConstraints
{
    private const string ModifyVerifier = "modifyVerifier";

    /// <summary>Rewrites the attributes of an element into those of the first edition; an element without such a form is left as it is.</summary>
    /// <param name="namespaceUri">The Transitional namespace of the element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="attributes">The attributes of its start tag.</param>
    public static void Apply(string namespaceUri, string element, List<(string Prefix, string LocalName, string NamespaceUri, string Value)> attributes)
    {
        ArgumentNullException.ThrowIfNull(attributes);
        if (!string.Equals(element, ModifyVerifier, StringComparison.Ordinal) || !string.Equals(namespaceUri, PptxNames.PresentationMl, StringComparison.Ordinal))
        {
            return;
        }

        // An algorithm that has no identifier stays in the ISO form: rewriting it would lose the name of the hash.
        (string Provider, string Sid)? hash = Value(attributes, "algorithmName") switch
        {
            "SHA-1" => ("rsaFull", "4"),
            "SHA-256" => ("rsaAES", "12"),
            "SHA-384" => ("rsaAES", "13"),
            "SHA-512" => ("rsaAES", "14"),
            _ => null,
        };
        if (hash is not { } known || Value(attributes, "hashValue") is not { } hashValue || Value(attributes, "saltValue") is not { } saltValue)
        {
            return;
        }

        string spin = Value(attributes, "spinValue") ?? "0";
        _ = attributes.RemoveAll(static attribute => attribute.NamespaceUri.Length == 0
            && attribute.LocalName is "algorithmName" or "hashValue" or "saltValue" or "spinValue");
        foreach ((string name, string value) in new[]
        {
            ("cryptProviderType", known.Provider),
            ("cryptAlgorithmClass", "hash"),
            ("cryptAlgorithmType", "typeAny"),
            ("cryptAlgorithmSid", known.Sid),
            ("spinCount", spin),
            ("saltData", saltValue),
            ("hashData", hashValue),
        })
        {
            attributes.Add((string.Empty, name, string.Empty, value));
        }
    }

    private static string? Value(List<(string Prefix, string LocalName, string NamespaceUri, string Value)> attributes, string name)
    {
        foreach ((string _, string localName, string namespaceUri, string value) in attributes)
        {
            if (namespaceUri.Length == 0 && string.Equals(localName, name, StringComparison.Ordinal))
            {
                return value;
            }
        }

        return null;
    }
}
