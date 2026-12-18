// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Writes an <see cref="OpcPackage"/> as a ZIP archive (T06.09.03; FR-PKG-185, FR-PKG-161, FR-PKG-190; spec 06 section 4.8): the save pipeline
/// behind <see cref="OpcPackage.Save(Stream, PackageWriteOptions, IReadOnlyList{PartName}, OperationScope)"/>.
/// </summary>
/// <remarks>
/// <para>
/// The entry order is that of FR-PKG-185:
/// </para>
/// <list type="number">
/// <item><description><c>[Content_Types].xml</c>, written from the parts that are saved and their content types (FR-PKG-137, FR-PKG-138).</description></item>
/// <item><description><c>_rels/.rels</c>, when the package has package relationships; a package without them has no package relationships part (FR-PKG-161).</description></item>
/// <item><description>The parts that the caller lists, in its order.</description></item>
/// <item><description>The other parts, in package order (<see cref="OpcPackage.Parts"/>).</description></item>
/// </list>
/// <para>
/// Each part is followed at once by its relationships part, which is written only when the part has relationships (FR-PKG-161), from
/// <see cref="OpcPart.Relationships"/> by <see cref="RelationshipsWriter"/>, so that a relationships part that was read and became empty, or was
/// empty in the source, is dropped. Nothing else is written: no folder items, no growth hint (FR-PKG-190) and no interleaved pieces
/// (FR-PKG-189). A part that is unchanged is copied from its source entry with its compressed bytes as they are (T06.09.04, FR-PKG-186; see
/// <c>PackageWriter.Verbatim.cs</c>); any other part is read from <see cref="OpcPart"/> and compressed by the deterministic ZIP writer, with the
/// content type of the part as the hint for incompressible content (FR-PKG-056).
/// </para>
/// <para>
/// <see cref="Prepare"/> does every check and reads every relationships part before anything is written, so that a bad order, a disposed
/// package or a relationships part over a limit fails without touching the output.
/// </para>
/// </remarks>
internal sealed partial class PackageWriter
{
    /// <summary>The ZIP item name of the content-types stream (ECMA-376-2:2021 clause 10.1.2.2).</summary>
    internal const string ContentTypesItemName = "[Content_Types].xml";

    private const int CopyBufferLength = 64 * 1024;

    private readonly OpcPackage _package;
    private readonly ZipWriteOptions _zipOptions;
    private readonly OperationScope _scope;
    private readonly List<OpcPart> _order;
    private readonly bool _copyVerbatim;

    private PackageWriter(OpcPackage package, ZipWriteOptions zipOptions, OperationScope scope, List<OpcPart> order, bool copyVerbatim)
    {
        _package = package;
        _zipOptions = zipOptions;
        _scope = scope;
        _order = order;
        _copyVerbatim = copyVerbatim;
    }

    /// <summary>
    /// Checks the arguments of a save and plans it: the order of the parts, with the relationships of every part read (FR-PKG-188 defers them
    /// until now).
    /// </summary>
    /// <param name="package">The package to save.</param>
    /// <param name="options">The options of the save.</param>
    /// <param name="partOrder">The parts that come first, in this order, or <see langword="null"/> for package order.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <returns>The writer, ready to write.</returns>
    /// <exception cref="ArgumentException">The options are invalid, or <paramref name="partOrder"/> names a part twice, names no part of the package or holds <c>default</c>.</exception>
    /// <exception cref="ObjectDisposedException">The scope has ended; or part content or relationships must still be read from the source and the package's operation has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part that had not been read yet exceeds a limit.</exception>
    public static PackageWriter Prepare(OpcPackage package, PackageWriteOptions options, IReadOnlyList<PartName>? partOrder, OperationScope scope)
    {
        var zipOptions = options.ToZipWriteOptions();
        List<OpcPart> order = PrepareOrder(package, partOrder, scope);
        return new PackageWriter(package, zipOptions, scope, order, options.ShouldCopyUnchangedPartsVerbatim);
    }

    /// <summary>
    /// Plans the order of the parts of a save and reads the relationships of every part, before anything is written (FR-PKG-185, FR-PKG-188);
    /// the flat OPC writer plans its parts the same way (T06.05.02).
    /// </summary>
    /// <param name="package">The package to save.</param>
    /// <param name="partOrder">The parts that come first, in this order, or <see langword="null"/> for package order.</param>
    /// <param name="scope">The operation of the save.</param>
    /// <returns>The parts in the order in which they are written.</returns>
    /// <exception cref="ArgumentException"><paramref name="partOrder"/> names a part twice, names no part of the package or holds <c>default</c>.</exception>
    /// <exception cref="ObjectDisposedException">The scope has ended; or part content or relationships must still be read from the source and the package's operation has ended.</exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part that had not been read yet exceeds a limit.</exception>
    internal static List<OpcPart> PrepareOrder(OpcPackage package, IReadOnlyList<PartName>? partOrder, OperationScope scope)
    {
        ObjectDisposedException.ThrowIf(scope.IsClosed, scope);
        List<OpcPart> order = PlanOrder(package, partOrder);
        CancellationCheckpoint checkpoint = scope.CreateCheckpoint();
        foreach (OpcPart part in order)
        {
            checkpoint.Tick();
            if (part.Content is SourceEntryContent)
            {
                package.ThrowIfSourceUnreadable();
            }

            // Reads a relationships part that was not read yet, so a failure comes before the first byte is written.
            _ = part.Relationships;
        }

        return order;
    }

    /// <summary>Writes the package to a stream: the entries in the planned order, then the central directory (spec 06 section 6.3).</summary>
    /// <param name="output">The writable stream; it is neither sought nor closed.</param>
    public void Write(Stream output)
    {
        using var zip = new DeterministicZipWriter(output, _zipOptions, _scope);
        using RentedBuffer<byte> buffer = _scope.Buffers.Rent<byte>(CopyBufferLength);
        WriteContentTypes(zip);
        if (_package.Relationships.Count > 0)
        {
            WriteRelationships(zip, PartName.PackageRelationships, _package.Relationships);
        }

        foreach (OpcPart part in _order)
        {
            WritePart(zip, part, buffer);
            if (part.Relationships.Count > 0)
            {
                WriteRelationships(zip, part.Name.GetRelationshipsPartName(), part.Relationships);
            }
        }

        zip.Finish();
    }

    // The caller's parts first, then the others in package order (FR-PKG-185).
    private static List<OpcPart> PlanOrder(OpcPackage package, IReadOnlyList<PartName>? partOrder)
    {
        IReadOnlyList<OpcPart> parts = package.Parts;
        var order = new List<OpcPart>(parts.Count);
        if (partOrder is null || partOrder.Count == 0)
        {
            order.AddRange(parts);
            return order;
        }

        var placed = new HashSet<OpcPart>();
        for (int i = 0; i < partOrder.Count; i++)
        {
            PartName name = partOrder[i];
            if (name.Value.Length == 0)
            {
                throw new ArgumentException(OrderError(i, "is the default value, which names no part."), nameof(partOrder));
            }

            OpcPart part = package.GetPart(name)
                ?? throw new ArgumentException(OrderError(i, "names " + name.Value + ", which is not a part of the package (relationships parts follow their source part)."), nameof(partOrder));
            if (!placed.Add(part))
            {
                throw new ArgumentException(OrderError(i, "names the part " + part.Name.Value + " a second time."), nameof(partOrder));
            }

            order.Add(part);
        }

        foreach (OpcPart part in parts)
        {
            if (!placed.Contains(part))
            {
                order.Add(part);
            }
        }

        return order;
    }

    private static string OrderError(int index, string text)
    {
        return FormattableString.Invariant($"Entry {index} of the part order ") + text;
    }

    private void WriteContentTypes(DeterministicZipWriter zip)
    {
        var types = new List<KeyValuePair<PartName, string>>(_order.Count);
        foreach (OpcPart part in _order)
        {
            types.Add(new KeyValuePair<PartName, string>(part.Name, part.ContentType));
        }

        using Stream entry = zip.CreateEntry(ContentTypesItemName);
        ContentTypesWriter.Write(types, entry);
    }

    private static void WriteRelationships(DeterministicZipWriter zip, PartName name, RelationshipCollection relationships)
    {
        using Stream entry = zip.CreateEntry(name.ToZipItemName(), EntryCompression.Default, ConventionalContentTypes.Relationships);
        _ = RelationshipsWriter.Write(relationships, entry);
    }

    // An unchanged part is copied with its compressed bytes (FR-PKG-186); any other part has its content decompressed from its source entry or
    // read from the blob store, and compressed again.
    private void WritePart(DeterministicZipWriter zip, OpcPart part, RentedBuffer<byte> buffer)
    {
        if (TryCopyVerbatim(zip, part))
        {
            return;
        }

        using Stream input = part.Content.OpenRead();
        using Stream entry = zip.CreateEntry(part.Name.ToZipItemName(), EntryCompression.Default, part.ContentType);
        Span<byte> span = buffer.Span;
        int read;
        while ((read = input.Read(span)) > 0)
        {
            entry.Write(span[..read]);
        }
    }
}
