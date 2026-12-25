// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Security.Signatures;

/// <summary>
/// Adds signature parts to a finished package (T32.06.05, FR-SEC-147, SR-SEC-009): <c>/_xmlsignatures/origin.sigs</c> and
/// <c>/_xmlsignatures/sig&lt;n&gt;.xml</c> with their relationships and content types.
/// </summary>
/// <remarks>
/// An origin part that the package has is used, and its signatures stay: a package has one origin (ECMA-376-2:2021 clause 10). Only the content types,
/// the package relationships (for a new origin) and the relationships of the origin are written anew; every other item keeps its bytes, so what was
/// signed is what is written.
/// </remarks>
internal sealed class SignaturePartWriter
{
    private const string Folder = "/_xmlsignatures/";
    private const string OriginExtension = "sigs";

    private readonly OpcPackage _package;
    private readonly OperationScope _scope;
    private readonly PartName? _existingOrigin;
    private readonly int _existingSignatures;
    private readonly List<byte[]> _signatures = [];
    private readonly Dictionary<string, ReadOnlyMemory<byte>> _replaced = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<KeyValuePair<string, ReadOnlyMemory<byte>>> _added = [];

    /// <summary>Initializes the writer for a package.</summary>
    /// <param name="package">The finished package, open until <see cref="Complete"/> returned. Its relationships are edited in memory.</param>
    /// <param name="scope">The operation.</param>
    internal SignaturePartWriter(OpcPackage package, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(scope);
        _package = package;
        _scope = scope;
        LocatedSignatures located = OpcSignatureLocator.Locate(package, scope);
        Structure = SignatureVerifier.StructureParts(package, located);
        _existingOrigin = located.OriginPart;
        if (_existingOrigin is { } origin)
        {
            _existingSignatures = package.GetPart(origin)!.Relationships.GetByType(PackageSignatureInfo.SignatureRelationshipType).Count();
            return;
        }

        // An origin relationship that leads to no origin part would be a second one; it goes before anything is digested.
        foreach (Relationship stale in package.Relationships.GetByType(PackageSignatureInfo.OriginRelationshipType).ToArray())
        {
            package.Relationships.Remove(stale.Id);
        }
    }

    /// <summary>Gets the parts of the signature structure that the package has; no signature covers them.</summary>
    internal HashSet<PartName> Structure { get; }

    /// <summary>Adds a signature.</summary>
    /// <param name="signature">The bytes of the signature part.</param>
    /// <exception cref="ResourceLimitExceededException">The package would have more signatures than are read back (FR-SEC-230).</exception>
    internal void Add(byte[] signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        int count = _existingSignatures + _signatures.Count + 1;
        if (count > SecurityLimits.MaxSignaturesPerPackage)
        {
            _scope.Diagnostics.ThrowLimitExceeded(new LimitId(SignatureReadLimits.MaxSignaturesName), SecurityLimits.MaxSignaturesPerPackage, count);
        }

        _signatures.Add(signature);
    }

    /// <summary>Prepares the items that are written: the names, the relationships and the content types.</summary>
    internal void Complete()
    {
        var overrides = new Dictionary<PartName, string>(_package.ContentTypes.Overrides);
        var defaults = new Dictionary<string, string>(_package.ContentTypes.Defaults, StringComparer.Ordinal);
        RelationshipCollection relationships;
        PartName origin;
        if (_existingOrigin is { } existing)
        {
            origin = existing;
            relationships = _package.GetPart(existing)!.Relationships;
        }
        else
        {
            origin = FreeName("origin", "." + OriginExtension, first: null);
            relationships = new RelationshipCollection(origin);
            _package.Relationships.AddInternal(PackageSignatureInfo.OriginRelationshipType, origin);
            _replaced[PartName.PackageRelationships.ToZipItemName()] = Serialize(_package.Relationships);
            _added.Add(new(origin.ToZipItemName(), ReadOnlyMemory<byte>.Empty));
            if (!defaults.TryAdd(OriginExtension, PackageSignatureInfo.OriginContentType)
                && !string.Equals(defaults[OriginExtension], PackageSignatureInfo.OriginContentType, StringComparison.OrdinalIgnoreCase))
            {
                overrides[origin] = PackageSignatureInfo.OriginContentType;
            }
        }

        var parts = new List<KeyValuePair<string, ReadOnlyMemory<byte>>>();
        int number = 1;
        foreach (byte[] signature in _signatures)
        {
            PartName name = FreeName("sig", ".xml", number);
            number = int.Parse(name.Value.AsSpan(Folder.Length + 3, name.Value.Length - Folder.Length - 7), CultureInfo.InvariantCulture) + 1;
            relationships.AddInternal(PackageSignatureInfo.SignatureRelationshipType, name);
            overrides[name] = PackageSignatureInfo.SignatureContentType;
            parts.Add(new(name.ToZipItemName(), signature));
        }


        // The relationships of the origin replace the item that the package has, even an empty one, or are a new item: the patcher writes them once.
        string item = origin.GetRelationshipsPartName().ToZipItemName();
        _replaced[item] = Serialize(relationships);
        _added.Add(new(item, _replaced[item]));
        _added.AddRange(parts);
        using var types = new MemoryStream();
        ContentTypesWriter.Write(defaults, overrides, types);
        _replaced["[Content_Types].xml"] = types.ToArray();
    }

    /// <summary>Writes the package with the signatures.</summary>
    /// <param name="source">The finished package.</param>
    /// <param name="options">The options of the archive.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="scope">The operation.</param>
    internal void Write(Stream source, ZipWriteOptions options, Stream output, OperationScope scope)
    {

        // The save already reported its writing phase; the copy has a silent one.
        using ProgressScope silent = new ProgressReporter(null, scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes);
        ZipPatcher.Rewrite(source, output, _replaced, _added, Folder[1..], options, silent, scope);
    }

    private static byte[] Serialize(RelationshipCollection relationships)
    {
        using var buffer = new MemoryStream();
        RelationshipsWriter.Write(relationships, buffer);
        return buffer.ToArray();
    }

    // The first name of the folder that no part has; the names are origin.sigs, then origin2.sigs, and sig1.xml, sig2.xml.
    private PartName FreeName(string stem, string extension, int? first)
    {
        for (int n = first ?? 1; ; n++)
        {
            string number = first is null && n == 1 ? string.Empty : n.ToString(CultureInfo.InvariantCulture);
            var name = PartName.Parse(Folder + stem + number + extension);
            if (_package.GetPart(name) is null)
            {
                return name;
            }
        }
    }
}
