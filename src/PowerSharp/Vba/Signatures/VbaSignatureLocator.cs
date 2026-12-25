// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Pptx.Writer;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Signatures;
using PowerSharp.Vba.Modules;
using PowerSharp.Vba.Writer;

namespace PowerSharp.Vba.Signatures;

/// <summary>
/// Finds the signatures of a VBA project (T33.07.01): the streams beside the <c>VBA</c> storage by their names (FR-VBA-120), and the parts that the
/// project part leads to by their relationship and content types (FR-VBA-121).
/// </summary>
internal static class VbaSignatureLocator
{
    private static readonly (VbaSignatureScheme Scheme, string Stream, string RelationshipType, string ContentType)[] s_schemes =
    [
        (VbaSignatureScheme.Legacy, VbaProjectWriter.SignatureStreamName, VbaPartWriter.LegacySignatureRelationshipType, VbaPartWriter.LegacySignatureContentType),
        (VbaSignatureScheme.Agile, VbaProjectWriter.SignatureExStreamName, VbaPartWriter.AgileSignatureRelationshipType, VbaPartWriter.AgileSignatureContentType),
        (VbaSignatureScheme.V3, VbaProjectWriter.SignatureExtStreamName, VbaPartWriter.V3SignatureRelationshipType, VbaPartWriter.V3SignatureContentType),
    ];

    /// <summary>Gets the scheme of a stream of the root storage of a project.</summary>
    /// <param name="name">The name of the stream.</param>
    /// <returns>The scheme, or <see langword="null"/> for a stream that is no signature.</returns>
    internal static VbaSignatureScheme? SchemeOfStream(string name)
    {
        foreach ((VbaSignatureScheme scheme, string stream, _, _) in s_schemes)
        {
            if (string.Equals(stream, name, StringComparison.OrdinalIgnoreCase))
            {
                return scheme;
            }
        }

        return null;
    }

    /// <summary>Gets the name of the stream of a scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <returns>The name.</returns>
    internal static string StreamOf(VbaSignatureScheme scheme)
    {
        return Array.Find(s_schemes, known => known.Scheme == scheme).Stream;
    }

    /// <summary>Gets the types of the part of a scheme.</summary>
    /// <param name="scheme">The scheme.</param>
    /// <returns>The type of the relationship from the project part, and the content type.</returns>
    internal static (string Relationship, string Content) PartTypesOf(VbaSignatureScheme scheme)
    {
        (_, _, string relationship, string content) = Array.Find(s_schemes, known => known.Scheme == scheme);
        return (relationship, content);
    }

    /// <summary>Gets whether a relationship of the project part leads to a signature.</summary>
    /// <param name="relationship">The relationship.</param>
    /// <returns>Whether its type is that of one of the schemes, whatever it leads to.</returns>
    internal static bool IsSignature(Relationship relationship)
    {
        ArgumentNullException.ThrowIfNull(relationship);
        return s_schemes.Any(scheme => IsOfType(relationship, scheme.RelationshipType));
    }

    /// <summary>Finds the streams among the preserved entries of a project.</summary>
    /// <param name="entries">The entries, which hold copies of the bytes.</param>
    /// <returns>The signatures.</returns>
    internal static IEnumerable<VbaProjectSignature> FindStreams(IReadOnlyList<VbaPreservedCopy> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        return entries
            .Where(static entry => entry.ParentPath.Length == 0 && !entry.Entry.IsStorage)
            .Select(static entry => (entry.Entry, Scheme: SchemeOfStream(entry.Entry.Name)))
            .Where(static found => found.Scheme is not null)
            .OrderBy(static found => found.Scheme)
            .Select(static found => new VbaProjectSignature(found.Scheme!.Value, found.Entry.Name, isPart: false, () => [.. found.Entry.Content!]));
    }

    /// <summary>Finds the signature parts of a project part. No part is read.</summary>
    /// <param name="package">The package.</param>
    /// <param name="project">The project part.</param>
    /// <param name="scope">The operation of the load, for the limit and the diagnostics of the later read.</param>
    /// <returns>The signatures; a relationship to a part of another content type, to none or out of the package is not one.</returns>
    internal static IReadOnlyList<VbaProjectSignature> FindParts(OpcPackage package, OpcPart project, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(scope);
        var found = new List<VbaProjectSignature>();
        foreach ((VbaSignatureScheme scheme, _, string relationshipType, string contentType) in s_schemes)
        {
            var parts = new HashSet<PartName>();
            foreach (Relationship relationship in project.Relationships)
            {
                if (IsOfType(relationship, relationshipType)
                    && relationship is { TargetMode: TargetMode.Internal, ResolvedTarget: { } target }
                    && package.GetPart(target) is { } part
                    && string.Equals(MediaType(part.ContentType), contentType, StringComparison.OrdinalIgnoreCase)
                    && parts.Add(target))
                {
                    found.Add(new VbaProjectSignature(scheme, target.Value, isPart: true, () => Read(part, scope)));
                }
            }
        }

        return found;
    }

    private static bool IsOfType(Relationship relationship, string type)
    {
        return string.Equals(relationship.Type, type, StringComparison.Ordinal) || string.Equals(relationship.OriginalType, type, StringComparison.Ordinal);
    }

    private static string MediaType(string contentType)
    {
        int parameters = contentType.IndexOf(';', StringComparison.Ordinal);
        return (parameters < 0 ? contentType : contentType[..parameters]).Trim();
    }

    private static byte[] Read(OpcPart part, OperationScope scope)
    {
        using Stream stream = part.OpenRead();
        using var buffer = new MemoryStream();
        byte[] block = new byte[16 * 1024];
        for (int read; (read = stream.Read(block)) > 0;)
        {
            if (buffer.Length + read > SecurityLimits.MaxSignaturePartBytes)
            {
                scope.Diagnostics.ThrowLimitExceeded(
                    new LimitId(SignatureReadLimits.MaxPartBytesName),
                    SecurityLimits.MaxSignaturePartBytes,
                    buffer.Length + read,
                    new DiagnosticLocation(PartName: part.Name.Value));
            }

            buffer.Write(block, 0, read);
        }

        return buffer.ToArray();
    }
}
