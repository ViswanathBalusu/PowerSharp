// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <summary>
/// Opens a package that is nested in a part of another package, in a stream of a compound file or in a stream of the caller, on request, and
/// counts the nesting (spec 06 section 4.2, FR-PKG-037 and FR-PKG-526).
/// </summary>
/// <remarks>
/// <para>
/// Opening a package never opens a package that one of its parts holds, such as an embedded presentation, an OLE package or a stream of a compound
/// file (FR-PKG-037): the part is a part like any other, and its bytes stay in the source until somebody reads them. A caller that wants the
/// nested package asks this opener for it, which <see cref="OpcPackage.NestedPackages"/> gives for an opened package and <see cref="Create"/> for a
/// container that is not a package, such as a compound file that was read by an importer.
/// </para>
/// <para>
/// The opener carries the nesting depth of the container it belongs to (<see cref="Depth"/>): 0 for the top-level document of the operation, and
/// one more for a package that an opener opened. Every open enters one level of <c>MaxEmbeddedPackageDepth</c> before it reads a byte of the nested
/// package, so a package that embeds itself, or a chain of packages, fails with <see cref="ResourceLimitExceededException"/> (PS0511, limit
/// <c>MaxEmbeddedPackageDepth</c>) as soon as it would be nested deeper than the limit allows, naming the part (FR-PKG-526). The limit counts the
/// levels below the top level: with a limit of 1 the top-level package can open the packages that its parts hold, and these cannot open any more.
/// A nested package reads in the operation scope of its container, so its reads count against the same totals (the entry, total-size and
/// compression-ratio limits of chapter 05).
/// </para>
/// <para>
/// A package that is opened from a part is read from a copy of the part, because a part stream cannot be sought: the copy is a
/// <see cref="PackageSource"/> in the blob store that the caller gives, held in memory or in a temporary file as the store allows
/// (FR-DIA-291). The copy, and the stream of a compound-file entry, are registered with the operation scope and released when it ends. A source or
/// a stream that the caller passes in is the caller's: it must stay usable while the package is, and the opener does not dispose it.
/// </para>
/// </remarks>
public sealed class NestedPackageOpener
{
    private readonly OperationScope _scope;

    internal NestedPackageOpener(OperationScope scope, int depth)
    {
        _scope = scope;
        Depth = depth;
    }

    /// <summary>Gets the nesting depth of the container that this opener belongs to: 0 for the top level; the packages that it opens are one level deeper.</summary>
    public int Depth { get; }

    /// <summary>Gets the greatest nesting depth that a package may have: the <c>MaxEmbeddedPackageDepth</c> limit of the operation.</summary>
    public int MaxDepth => _scope.Limits.MaxEmbeddedPackageDepth;

    /// <summary>Creates the opener for the packages that a container holds, when the container is not an <see cref="OpcPackage"/> (a compound file, for example).</summary>
    /// <param name="scope">The operation that the nested packages are read in: limits, diagnostics, cancellation and registration of what is opened.</param>
    /// <param name="depth">The nesting depth of the container: 0 for the top-level document.</param>
    /// <returns>The opener.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="depth"/> is negative.</exception>
    public static NestedPackageOpener Create(OperationScope scope, int depth = 0)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentOutOfRangeException.ThrowIfNegative(depth);
        return new NestedPackageOpener(scope, depth);
    }

    /// <summary>Opens the package that a part holds (an embedded presentation or an OLE package).</summary>
    /// <param name="part">The part, of a package that is still open. Its content is copied; it must be a ZIP package.</param>
    /// <param name="store">The blob store that holds the copy of the part, within its memory budget or in a temporary file.</param>
    /// <param name="options">The options of the read.</param>
    /// <returns>The package, one level deeper than this opener; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The operation, the package of the part or the blob store was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The package would be nested deeper than <c>MaxEmbeddedPackageDepth</c> (PS0511, nothing was read), or another limit is exceeded.</exception>
    /// <exception cref="PowerSharpException">The copy of the part cannot be held (PS0552), or the part is not a package that can be opened (see <see cref="OpcPackage.Open(PackageSource, PackageReadOptions, OperationScope)"/>).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public OpcPackage Open(OpcPart part, BlobStore store, PackageReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(_scope.IsClosed, _scope);
        using DepthScope level = Enter(new DiagnosticLocation(PartName: part.Name.Value));
        PackageSource copy;
        using (Stream content = part.OpenRead())
        {
            copy = PackageSource.Open(content, SourceAccess.CopyToTemp, store, _scope.Cancellation);
        }

        return OpenOwned(copy, level, options);
    }

    /// <summary>Opens the package that a stream of a compound file holds (the <c>Package</c> stream of an OLE object, for example).</summary>
    /// <param name="stream">The stream, of a compound file that is still open. It is opened for the package, and released when the operation ends.</param>
    /// <param name="options">The options of the read.</param>
    /// <returns>The package, one level deeper than this opener; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ObjectDisposedException">The operation or the compound file was disposed.</exception>
    /// <exception cref="ResourceLimitExceededException">The package would be nested deeper than <c>MaxEmbeddedPackageDepth</c> (PS0511, nothing was read), or another limit is exceeded.</exception>
    /// <exception cref="PowerSharpException">The stream is damaged (PS0671) or is not a package that can be opened (see <see cref="OpcPackage.Open(Stream, PackageReadOptions, OperationScope)"/>).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public OpcPackage Open(CfbStreamEntry stream, PackageReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(options);
        ObjectDisposedException.ThrowIf(_scope.IsClosed, _scope);
        using DepthScope level = Enter(new DiagnosticLocation(PartName: MessageText.Sanitize(stream.Name)));
        Stream content = stream.OpenRead();
        try
        {
            var package = OpcPackage.Open(content, options, _scope);
            package.NestingDepth = level.Depth;
            _ = _scope.Register(content);
            return package;
        }
        catch
        {
            content.Dispose();
            throw;
        }
    }

    /// <summary>Opens a package from a source that the caller holds.</summary>
    /// <param name="source">The source of the package. It must stay open while the package is used; the opener does not dispose it.</param>
    /// <param name="options">The options of the read.</param>
    /// <returns>The package, one level deeper than this opener; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The package would be nested deeper than <c>MaxEmbeddedPackageDepth</c> (PS0511, nothing was read), or another limit is exceeded.</exception>
    /// <exception cref="PowerSharpException">The source is not a package that can be opened (see <see cref="OpcPackage.Open(PackageSource, PackageReadOptions, OperationScope)"/>).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public OpcPackage Open(PackageSource source, PackageReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(options);
        using DepthScope level = Enter(null);
        var package = OpcPackage.Open(source, options, _scope);
        package.NestingDepth = level.Depth;
        return package;
    }

    /// <summary>Opens a package from a seekable stream that the caller holds.</summary>
    /// <param name="seekableSource">The archive, readable and seekable, from offset 0 to its end. It must stay usable while the package is used; the opener does not dispose it.</param>
    /// <param name="options">The options of the read.</param>
    /// <returns>The package, one level deeper than this opener; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="seekableSource"/> cannot be read or sought.</exception>
    /// <exception cref="ResourceLimitExceededException">The package would be nested deeper than <c>MaxEmbeddedPackageDepth</c> (PS0511, nothing was read), or another limit is exceeded.</exception>
    /// <exception cref="PowerSharpException">The stream is not a package that can be opened (see <see cref="OpcPackage.Open(Stream, PackageReadOptions, OperationScope)"/>).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public OpcPackage Open(Stream seekableSource, PackageReadOptions options)
    {
        ArgumentNullException.ThrowIfNull(seekableSource);
        ArgumentNullException.ThrowIfNull(options);
        using DepthScope level = Enter(null);
        var package = OpcPackage.Open(seekableSource, options, _scope);
        package.NestingDepth = level.Depth;
        return package;
    }

    // Enters one level of MaxEmbeddedPackageDepth above the depth of this container; the check fails with PS0511 before anything is read.
    private DepthScope Enter(DiagnosticLocation? location)
    {
        return _scope.Budget.EnterInheritedDepth(LimitIds.MaxEmbeddedPackageDepth, Depth, location);
    }

    // Opens a package over a copy that the opener made: the copy ends with the operation, and at once when the package cannot be opened.
    private OpcPackage OpenOwned(PackageSource copy, DepthScope level, PackageReadOptions options)
    {
        try
        {
            var package = OpcPackage.Open(copy, options, _scope);
            package.NestingDepth = level.Depth;
            _ = _scope.Register(copy);
            return package;
        }
        catch
        {
            copy.Dispose();
            throw;
        }
    }
}
