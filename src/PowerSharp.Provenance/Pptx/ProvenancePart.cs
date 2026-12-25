// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using PowerSharp.Formats.Pptx.CustomParts;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;
using PowerSharp.Provenance.Binding;
using PowerSharp.Provenance.Embedding;
using PowerSharp.Provenance.Jumbf;
using PowerSharp.Provenance.Manifest;
using PowerSharp.Provenance.Signing;
using PowerSharp.Provenance.Verification;

namespace PowerSharp.Provenance.Pptx;

/// <summary>
/// Puts a signed manifest into a package of the PPTX family (spec 40 FR-ENH-162, SR-ENH-001, T40.23.04): a part of its own with a relationship of the package. Office keeps the part and
/// shows nothing of it.
/// </summary>
/// <remarks>
/// <para>
/// The data hash covers the bytes of the whole file. It leaves out the content of the part and the two fields of the ZIP archive with its CRC-32, which
/// <see cref="ProvenanceVerifier"/> compares with the content. All other parts keep their bytes.
/// </para>
/// <para>
/// C2PA readers of other programs do not look for the part, because its place is one of PowerSharp (decision D-014); a sidecar (<see cref="SidecarWriter"/>) reaches them. A program that
/// saves the file again writes other bytes, and the manifest is not valid for these: that is what the hash is for.
/// </para>
/// </remarks>
public static class ProvenancePart
{
    /// <summary>The name of the part.</summary>
    public const string Name = "/powersharp/provenance/manifest.c2pa";

    /// <summary>The content type of the part.</summary>
    public const string ContentType = PowerSharpPartTypes.ProvenanceContentType;

    /// <summary>The type of the relationship of the package that leads to the part.</summary>
    public const string RelationshipType = PowerSharpPartTypes.ProvenanceRelationship;

    private const string ContentTypesItem = "[Content_Types].xml";
    private const string RelationshipsItem = "_rels/.rels";
    private const string Folder = "powersharp/";

    /// <summary>Signs a manifest for a package and writes the package with it. A manifest that the package already has becomes an ingredient of the new one.</summary>
    /// <param name="asset">The package, such as a PPTX file: readable and seekable. It is read from its start and not closed. An encrypted file is no package; save it with the operation <c>addProvenance</c>.</param>
    /// <param name="output">Receives the package with the manifest. It is not closed.</param>
    /// <param name="manifest">What the manifest says. Its data hash is added here.</param>
    /// <param name="signer">Signs the claim; the library never sees the key.</param>
    /// <param name="options">The options, or <see langword="null"/> for the default ones.</param>
    /// <exception cref="ArgumentNullException">An argument other than <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A stream cannot be used, an option has an invalid value, or the manifest already has a data hash.</exception>
    /// <exception cref="FormatException">The data is no package, or it has a manifest that cannot be read and so could not be kept.</exception>
    /// <exception cref="PowerSharpException">The package is damaged or exceeds a limit.</exception>
    /// <exception cref="InvalidOperationException">The manifest breaks a rule of C2PA or is larger than the limit, or the signer or the time-stamp client gave something unusable.</exception>
    public static void Embed(Stream asset, Stream output, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(signer);
        if (!asset.CanRead || !asset.CanSeek)
        {
            throw new ArgumentException("The stream must be readable and seekable.", nameof(asset));
        }

        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream must be writable.", nameof(output));
        }

        options ??= ProvenanceEmbeddingOptions.Default;
        options.Validate();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), timeProvider: options.TimeProvider);
        using var prepared = new MemoryStream();
        Embed(asset, prepared, () => prepared, output, manifest, signer, options, scope);
    }

    /// <summary>The same with a place for the prepared package and the scope of the caller.</summary>
    /// <param name="package">The package.</param>
    /// <param name="prepared">Receives the package with the space for the manifest.</param>
    /// <param name="openPrepared">Gives what was written there, readable and seekable. The caller owns it.</param>
    /// <param name="output">Receives the signed package.</param>
    /// <param name="manifest">What the manifest says.</param>
    /// <param name="signer">Signs the claim.</param>
    /// <param name="options">The options.</param>
    /// <param name="scope">The operation.</param>
    internal static void Embed(
        Stream package, Stream prepared, Func<Stream> openPrepared, Stream output, ProvenanceManifest manifest, IProvenanceSigner signer, ProvenanceEmbeddingOptions options, OperationScope scope)
    {
        if (!ZipManifest.IsZip(package))
        {
            throw new FormatException("The data is not a package of the PPTX family.");
        }

        ManifestReader.Extraction existing = ZipManifest.Find(package, JumbfReaderOptions.FromEnhancementLimits(options.Limits).MaxSize).OrThrow();
        manifest = ManifestPreparation.AddExisting(manifest, existing.Store, "application/vnd.openxmlformats-officedocument.presentationml.presentation", options);
        int reserved = ManifestPreparation.Reserve(manifest, signer, 3, options);

        string item = PowerSharpPartTypes.ProvenancePart.ToZipItemName();
        ReadOnlyMemory<byte> space = new byte[reserved];
        Dictionary<string, ReadOnlyMemory<byte>> replaced = PlanPackage(package, existing.Store is not null, scope);
        replaced[item] = space;

        // Nothing here is compressed, so that the store lies in the file as it is. A save already reported its writing phase; the copy has a silent one.
        using (ProgressScope silent = new ProgressReporter(null, scope.TimeProvider).BeginPhase(ProgressPhase.Writing, 1, null, ProgressUnit.Bytes))
        {
            ZipPatcher.Rewrite(package, prepared, replaced, [new(item, space)], Folder, new ZipWriteOptions { CompressionLevel = 0 }, silent, scope);
        }

        Stream ready = openPrepared();
        ManifestReader.Extraction place = ZipManifest.Find(ready, reserved).OrThrow();
        if (place.Location != ManifestLocation.Pptx || place.Length != reserved)
        {
            throw new InvalidOperationException("The place of the manifest in the package was not found.");
        }

        var binding = new DataHashBinding(manifest, signer, place.Start, reserved, new DataHashBindingOptions
        {
            FurtherExclusions = place.Checksums,
            TimeProvider = options.TimeProvider,
            TimestampClient = options.TimestampClient,
        });
        ready.Position = 0;
        byte[] store = binding.Complete(ready);
        byte[] crc = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(crc, Crc32.Compute(store));
        Write(ready, output, [new(place.Start, store), .. place.Checksums.Select(range => KeyValuePair.Create(range.Start, crc))], scope);
    }

    /// <summary>Takes the manifest store out of a package.</summary>
    /// <param name="asset">The package: readable and seekable. It is not closed.</param>
    /// <param name="options">The limits, or <see langword="null"/> for the default ones.</param>
    /// <param name="manifestStore">The JUMBF bytes when the method returns <see langword="true"/>.</param>
    /// <param name="error">What is wrong when there is a store that cannot be read, or <see langword="null"/> when there is none.</param>
    /// <returns><see langword="true"/> when a store was taken out.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="asset"/> is <see langword="null"/>.</exception>
    public static bool TryRead(Stream asset, JumbfReaderOptions? options, [NotNullWhen(true)] out byte[]? manifestStore, out string? error)
    {
        ArgumentNullException.ThrowIfNull(asset);
        ManifestReader.Extraction found = ZipManifest.IsZip(asset) ? ZipManifest.Find(asset, (options ?? JumbfReaderOptions.Default).MaxSize) : default;
        (manifestStore, error) = (found.Store, found.Error);
        return manifestStore is not null;
    }

    // The part needs its content type and its relationship. When both are there, neither list changes.
    private static Dictionary<string, ReadOnlyMemory<byte>> PlanPackage(Stream package, bool hasManifest, OperationScope scope)
    {
        var replaced = new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.OrdinalIgnoreCase);
        package.Position = 0;
        using var opened = OpcPackage.Open(package, PackageReadOptions.Default, scope);
        PartName name = PowerSharpPartTypes.ProvenancePart;
        if (!hasManifest && opened.GetPart(name) is not null)
        {
            // The reader of packages repairs archives in which the headers do not lead to the entry.
            throw new FormatException("The file already has a manifest in a damaged archive, so it cannot be kept as an ingredient.");
        }

        bool isTyped = opened.ContentTypes.Overrides.TryGetValue(name, out string? type) && string.Equals(type, ContentType, StringComparison.OrdinalIgnoreCase);
        if (!isTyped)
        {
            IEnumerable<KeyValuePair<PartName, string>> overrides = opened.ContentTypes.Overrides.Where(entry => entry.Key != name).Append(new(name, ContentType));
            using var types = new MemoryStream();
            ContentTypesWriter.Write(opened.ContentTypes.Defaults, overrides, types);
            replaced[ContentTypesItem] = types.ToArray();
        }

        if (!opened.Relationships.Any(relationship => relationship.Type == RelationshipType && relationship.ResolvedTarget == name))
        {
            _ = opened.Relationships.AddInternal(RelationshipType, name);
            using var relationships = new MemoryStream();
            bool isStrict = opened.Relationships.Any(static relationship => relationship.Type.StartsWith("http://purl.oclc.org/ooxml/", StringComparison.Ordinal));
            _ = RelationshipsWriter.Write(opened.Relationships, relationships, isStrict ? ConformanceClass.Strict : ConformanceClass.Transitional);
            replaced[RelationshipsItem] = relationships.ToArray();
        }

        return replaced;
    }

    // Copies the package with new bytes in some places.
    private static void Write(Stream source, Stream output, IEnumerable<KeyValuePair<long, byte[]>> patches, OperationScope scope)
    {
        source.Position = 0;
        byte[] buffer = new byte[81_920];
        foreach ((long start, byte[] content) in patches.OrderBy(static patch => patch.Key))
        {
            Copy(start - source.Position);
            output.Write(content);
            source.Position += content.Length;
        }

        Copy(source.Length - source.Position);

        void Copy(long count)
        {
            while (count > 0)
            {
                scope.Cancellation.ThrowIfCancellationRequested();
                int part = (int)Math.Min(count, buffer.Length);
                source.ReadExactly(buffer, 0, part);
                output.Write(buffer, 0, part);
                count -= part;
            }
        }
    }
}
