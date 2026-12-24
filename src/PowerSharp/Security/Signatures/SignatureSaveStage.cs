// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Signatures;

/// <summary>The loaded signatures that a save leaves out.</summary>
/// <param name="Parts">The signature parts, by their names in the source.</param>
/// <param name="All">Whether no signature stays, so that the origin goes too, and with it whatever only it led to.</param>
internal sealed record SignatureRemoval(ImmutableArray<PartName> Parts, bool All);

/// <summary>
/// What a save does with the signatures that the source package has (T32.07.02, T32.07.03, FR-SEC-160, FR-SEC-162, FR-SEC-163): one that the caller removed is
/// left out without a remark; a signature stays as it is only when every
/// part and relationships part that it covers is written byte for byte; otherwise <see cref="SignatureSavePolicy"/> applies.
/// </summary>
internal static class SignatureSaveStage
{
    /// <summary>Gets whether a package has a digital signature origin.</summary>
    /// <param name="package">The package.</param>
    /// <returns>Whether it has.</returns>
    internal static bool IsSigned(OpcPackage package)
    {
        return package.Relationships.GetByType(PackageSignatureInfo.OriginRelationshipType).Any();
    }

    /// <summary>Applies the policy to the loaded signatures.</summary>
    /// <param name="source">The source package.</param>
    /// <param name="signatures">The collection of the presentation, which knows what the caller removed, or <see langword="null"/> when it was never read.</param>
    /// <param name="changes">What the save copies.</param>
    /// <param name="policy">The policy of the caller.</param>
    /// <param name="formatChanges">Whether the save writes a form in which an OPC signature cannot hold, such as flat XML.</param>
    /// <param name="scope">The operation.</param>
    /// <returns>What to leave out, or <see langword="null"/> when everything stays.</returns>
    /// <exception cref="InvalidOperationException">The policy is <see cref="SignatureSavePolicy.Fail"/> and a signature would become invalid.</exception>
    internal static SignatureRemoval? Run(OpcPackage source, SignatureCollection? signatures, PartChangeTracker changes, SignatureSavePolicy policy, bool formatChanges, OperationScope scope)
    {
        if (signatures is { IsCleared: true })
        {
            // Also a structure that a verifier would not read: without the origin relationship nothing leads to it.
            return new SignatureRemoval([], All: true);
        }

        LocatedSignatures located = OpcSignatureLocator.Locate(source, scope);
        if (located.OriginPart is not { } origin || source.GetPart(origin) is not { } originPart)
        {
            return null;
        }

        PartName[] all =
        [
            .. originPart.Relationships.GetByType(PackageSignatureInfo.SignatureRelationshipType)
                .Select(static relationship => relationship.ResolvedTarget)
                .OfType<PartName>()
                .Distinct(),
        ];
        ImmutableArray<PartName> removed = [.. all.Where(part => signatures?.IsRemoved(part) == true)];
        ImmutableArray<PartName> invalidated =
        [
            .. all.Except(removed).Where(part => formatChanges
                || located.Signatures.FirstOrDefault(signature => signature.Part == part) is not { } signature
                || !IsIntact(signature, changes)),
        ];
        if (invalidated.IsEmpty)
        {
            return Removal(removed);
        }

        if (policy == SignatureSavePolicy.Fail && !formatChanges)
        {
            throw new InvalidOperationException(FormattableString.Invariant(
                $"Saving would invalidate the digital signature {invalidated[0].Value}, and SaveOptions.Security.Signatures is Fail. Nothing was written."));
        }

        foreach (PartName part in invalidated)
        {
            scope.Diagnostics.Report(DiagnosticDescriptors.SignaturesRemovedOrKeptInvalidBecause, new DiagnosticLocation(PartName: part.Value), deduplicationKey: part.Value);
        }

        return Removal(policy == SignatureSavePolicy.KeepInvalid && !formatChanges ? removed : removed.AddRange(invalidated));

        SignatureRemoval? Removal(ImmutableArray<PartName> parts)
        {
            return parts.IsEmpty ? null : new SignatureRemoval(parts, parts.Length == all.Length);
        }
    }

    // The references of the manifest name parts ("/..."); those of SignedInfo point inside the signature ("#..."). A signature that names no part,
    // or a name that cannot be read, proves nothing and does not count as intact.
    private static bool IsIntact(LocatedSignature signature, PartChangeTracker changes)
    {
        bool any = false;
        foreach (XmlNode node in signature.Document.GetElementsByTagName("Reference", SignatureAlgorithms.DsigNamespace))
        {
            string uri = ((XmlElement)node).GetAttribute("URI");
            if (uri.Length == 0 || uri[0] == '#')
            {
                continue;
            }

            if (PackagePartResolver.TryParse(uri, out PackageReference reference) != PackageReferenceError.None || !changes.IsUnchanged(reference.Part))
            {
                return false;
            }

            any = true;
        }

        return any;
    }
}
