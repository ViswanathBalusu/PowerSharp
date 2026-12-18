// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <content>
/// Saving the package (T06.09.03; FR-PKG-185, FR-PKG-161, FR-PKG-191): the entry order, and a save that the atomic path save of chapter 05
/// can wrap.
/// </content>
public sealed partial class OpcPackage
{
    /// <summary>
    /// Saves the package as a ZIP archive to a stream (spec 06 section 3.3 and 4.8): <c>[Content_Types].xml</c> first, <c>_rels/.rels</c>
    /// second, then the parts of <paramref name="partOrder"/> in its order and the other parts in package order, each part followed at once by
    /// its relationships part (FR-PKG-185).
    /// </summary>
    /// <param name="output">The writable stream that receives the archive from its current position. It is neither sought nor closed.</param>
    /// <param name="options">The options of the save; their ZIP members go to the deterministic ZIP writer (<see cref="PackageWriteOptions.ToZipWriteOptions"/>).</param>
    /// <param name="partOrder">
    /// The parts that come first, in this order, as the format writer wants them (chapter 21 gives the PPTX order), or <see langword="null"/>
    /// (or empty) for package order. Every name must be a part of <see cref="Parts"/>, each at most once; relationships parts are not listed,
    /// since each follows its source part.
    /// </param>
    /// <param name="scope">
    /// The operation of the save: limits, diagnostics, cancellation, buffers, temporary storage and progress. The save begins a
    /// <see cref="Primitives.Progress.ProgressPhase.Writing"/> phase of weight 1 that counts bytes, so an operation holds one save.
    /// </param>
    /// <remarks>
    /// <para>
    /// A package whose <see cref="Format"/> is <see cref="PackageFormat.FlatOpc"/> is saved as a flat OPC document instead, by
    /// <see cref="FlatOpc.FlatOpcWriter"/> (the part order, the checks and the failures are those described here; the ZIP members of
    /// <paramref name="options"/> and the verbatim copy do not apply). Spec 06 defines no way to choose the other form on <c>Save</c>; call
    /// <see cref="FlatOpc.FlatOpcWriter.Write"/> to write any package as a flat document.
    /// </para>
    /// <para>
    /// The content types are written for the parts that are saved, from <see cref="OpcPart.ContentType"/> (FR-PKG-137, FR-PKG-138). A
    /// relationships part is written only for a part, or a package, that has relationships (FR-PKG-161), so a part whose relationships were all
    /// removed loses its relationships part; relationships are written from <see cref="OpcPart.Relationships"/> as the collection holds them
    /// (FR-PKG-160). The archive is the same for the same package and options on every run.
    /// </para>
    /// <para>
    /// With <see cref="PackageWriteOptions.CopyUnchangedPartsVerbatim"/> (the default) and without <see cref="PackageWriteOptions.ForceRecompress"/>,
    /// a part that is still backed by its source entry and whose <see cref="OpcPart.IsModified"/> is <see langword="false"/> is copied with its
    /// compressed bytes, method, CRC-32 and sizes as the source has them (FR-PKG-186); the CRC-32 of such an entry is verified once first, and a
    /// mismatch fails the save with PS0606. Every other part, and every relationships part, is compressed again.
    /// </para>
    /// <para>
    /// Before the first byte is written the arguments are checked and the relationships part of every part is read, so that those failures
    /// leave <paramref name="output"/> untouched. Part content that is still in the source package is read during the save, in the operation that
    /// the package was opened in, which must not have ended. A failure later leaves an incomplete archive in <paramref name="output"/>. A write
    /// stream of a part that is still open is not part of the save: the part's previous content is written. Saving does not change the package;
    /// <see cref="IsModified"/> keeps its value. <paramref name="output"/> must not be the stream the package was opened from.
    /// </para>
    /// <para>
    /// The package layer never opens a path (FR-PKG-036, NFR-NFR-172). A save to a file, and in particular over the file that the package was
    /// opened from, goes through the atomic path save of chapter 05 (FR-PKG-191, FR-DIA-195, spec 05 section 6.8): the format writer calls this
    /// method inside <c>AtomicFileWriter.Write(scope, path, stream =&gt; package.Save(stream, options, partOrder, scope))</c>. The archive is then
    /// written to a temporary file next to the target while the package goes on reading its source, and the target, still as it was and
    /// readable, is replaced only when the archive is complete; a failure or a cancellation leaves it untouched. Replacing the source needs a
    /// source that lets the file be replaced while it is open, which on Windows a handle that is still open does not (not even with
    /// <see cref="FileShare.Delete"/>): there the source must be copied to a temporary file or into memory first, or the replacement fails with
    /// the file system's <see cref="UnauthorizedAccessException"/> and the target stays unchanged.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="output"/>, <paramref name="options"/> or <paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="output"/> is not writable or is the stream that the package reads from; <paramref name="options"/> is invalid
    /// (<see cref="PackageWriteOptions.Validate"/>); <paramref name="partOrder"/> holds <c>default</c>, a name that is not a part of the
    /// package, or a part twice; or the progress of <paramref name="scope"/> has no weight left for the Writing phase
    /// (<see cref="ArgumentOutOfRangeException"/>, before anything is written).
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The package or <paramref name="scope"/> was disposed, or content or relationships must still be read from the source and the operation that
    /// the package was opened in has ended.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part that was not read yet, or the content of a part, exceeds a limit (PS0511).</exception>
    /// <exception cref="CorruptDocumentException">The content of a part cannot be decompressed (PS0610), or the CRC-32 of an entry that is copied verbatim differs from its data (PS0606).</exception>
    /// <exception cref="PowerSharpException">The archive needs Zip64 and <see cref="PackageWriteOptions.Zip64"/> is <see cref="Zip.Zip64Mode.Never"/> (PS0620).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    public void Save(Stream output, PackageWriteOptions options, IReadOnlyList<PartName>? partOrder, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The output stream must be writable.", nameof(output));
        }

        if (_reader.ReadsFrom(output))
        {
            throw new ArgumentException("The output stream is the stream that the package reads its parts from; save to another stream, or to a file through the atomic path save.", nameof(output));
        }

        ThrowIfDisposed();
        if (Format == PackageFormat.FlatOpc)
        {
            // A package that was read from a flat OPC document is saved in that form (T06.05.02, FR-PKG-381); the ZIP members of the options do not apply.
            FlatOpc.FlatOpcWriter.Write(this, output, options, partOrder, scope);
            return;
        }

        PackageWriter.Prepare(this, options, partOrder, scope).Write(output);
    }

    /// <summary>
    /// Fails with <see cref="ObjectDisposedException"/> when content can no longer be read from the source package: the package was disposed or
    /// the operation that it was opened in has ended.
    /// </summary>
    internal void ThrowIfSourceUnreadable()
    {
        ThrowIfDisposed();
        ObjectDisposedException.ThrowIf(_scope.IsClosed, _scope);
    }

    /// <summary>
    /// Opens the compressed bytes of an entry of the source package for a verbatim copy into the archive of a save (T06.09.04; FR-PKG-186).
    /// Nothing is decompressed, and the content of the part is not checked against its content type.
    /// </summary>
    /// <param name="entry">The source entry that backs an unchanged part.</param>
    /// <returns>The raw entry; the caller disposes it.</returns>
    internal RawZipEntry OpenRawEntry(ZipEntryInfo entry)
    {
        ThrowIfDisposed();
        return _reader.OpenRawEntry(entry);
    }
}
