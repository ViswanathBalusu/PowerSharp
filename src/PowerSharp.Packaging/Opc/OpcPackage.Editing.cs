// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Packaging.Opc;

/// <content>
/// Editing the package (T06.09.02; FR-PKG-181, FR-PKG-182, FR-PKG-183, FR-PKG-187): creating an empty package, adding, deleting and renaming parts,
/// and the blob store and temporary files that hold the content written to parts.
/// </content>
public sealed partial class OpcPackage
{
    private const string WriteFileNamePrefix = "powersharp-part";

    // An empty ZIP archive: the end-of-central-directory record (signature 0x06054B50) with no entries and no comment.
    private static readonly byte[] s_emptyArchive = [0x50, 0x4B, 0x05, 0x06, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    private BlobStore? _blobs;
    private OperationScope? _ownedScope;

    // The operation whose temporary-file registry holds the files of write streams, for the lifetime of the package (an edit may come after
    // the operation that opened the package has ended); the owned operation of a created package, else made on the first spill.
    private OperationScope? _editScope;
    private FolderIndex? _folders;
    private int _structureEdits;

    /// <summary>
    /// Gets a value indicating whether the package was edited since it was opened or created: a part was added, deleted or renamed, the package
    /// relationships changed, or a part is modified (<see cref="OpcPart.IsModified"/>).
    /// </summary>
    public bool IsModified
    {
        get
        {
            if (_structureEdits != 0 || Relationships.Version != 0)
            {
                return true;
            }

            foreach (OpcPart part in _parts)
            {
                if (part.IsModified)
                {
                    return true;
                }
            }

            return false;
        }
    }

    /// <summary>
    /// Gets the number of bytes that a write stream may keep in memory before it moves to a temporary file: what the memory budget of the blob
    /// store (<see cref="BlobStoreOptions.MaxInMemoryBytes"/> of <see cref="PackageReadOptions.Blobs"/>) has left.
    /// </summary>
    internal long WriteMemoryAllowance
    {
        get
        {
            long used = Volatile.Read(ref _blobs)?.MemoryBytes ?? 0;
            return Math.Max(0, _options.Blobs.MaxInMemoryBytes - used);
        }
    }

    /// <summary>
    /// Creates an empty package (spec 06 section 3.3): no parts, no package relationships, no content types, <see cref="PackageFormat.Zip"/> and
    /// <see cref="ConformanceClass.Transitional"/>. Content written to its parts is held in a blob store with <see cref="BlobStoreOptions.Default"/>.
    /// </summary>
    /// <returns>The package; dispose it when done.</returns>
    public static OpcPackage Create()
    {
        return Create(BlobStoreOptions.Default);
    }

    /// <summary>
    /// Creates an empty package (spec 06 section 3.3) whose written content is held in a blob store with the given policy (FR-PKG-183).
    /// </summary>
    /// <param name="blobs">The policy of the blob store: the memory budget and whether temporary files are allowed.</param>
    /// <returns>The package; dispose it when done.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="blobs"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="blobs"/> is invalid.</exception>
    /// <remarks>
    /// The package has no source and no caller's operation. It reads in an operation of its own with the limits of
    /// <see cref="ResourceLimits.Server"/> and no diagnostics sink, which it ends when it is disposed; that operation is used only to read the
    /// signature structure of parts that the caller added (<see cref="Signatures"/>).
    /// </remarks>
    public static OpcPackage Create(BlobStoreOptions blobs)
    {
        ArgumentNullException.ThrowIfNull(blobs);
        PackageReadOptions options = PackageReadOptions.Default with { Blobs = blobs };
        options.Validate();

        OperationScope scope = CreateEditScope(blobs);
        try
        {
            var archive = new MemoryStream(s_emptyArchive, writable: false);
            var directory = ZipDirectory.Scan(archive, new ZipReadOptions { Recovery = ZipRecoveryMode.Off }, scope);
            return new OpcPackage(new ZipReader(archive, directory, scope), options, scope) { _ownedScope = scope, _editScope = scope };
        }
        catch
        {
            scope.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Adds an empty part (FR-PKG-181). The part comes last in package order, has no relationships and is modified; write its content with
    /// <see cref="OpcPart.OpenWrite"/>. Its content type is recorded in <see cref="ContentTypes"/>: as an override, unless the default of its
    /// extension is the same text.
    /// </summary>
    /// <param name="name">The name of the part.</param>
    /// <param name="contentType">The content type of the part, a media type such as <c>image/png</c>.</param>
    /// <returns>The new part.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="contentType"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="name"/> is <c>default</c>, is a relationships part name, is equivalent to the name of a part of the package (names are equal
    /// up to the case of ASCII letters, FR-PKG-103), or is a folder of a part or of a relationships part of the package or has one of them as a
    /// folder (ECMA-376-2:2021 clause 6.2.2.3); or its relationships part name is the name of a part; or <paramref name="contentType"/> is not a
    /// media type.
    /// </exception>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    public OpcPart AddPart(PartName name, string contentType)
    {
        RequirePartName(name, nameof(name));
        ArgumentNullException.ThrowIfNull(contentType);
        if (!ContentType.TryParse(contentType, out _))
        {
            throw new ArgumentException("The content type is not a media type (type/subtype with optional parameters).", nameof(contentType));
        }

        ThrowIfDisposed();
        FolderIndex folders = GetFolders();
        CheckFreeName(name, nameof(name), folders, renamed: null);

        var part = new OpcPart(this, name, contentType, BlobPartContent.Empty, relationshipsEntry: null);
        part.MarkAdded();
        _parts.Add(part);
        _byName.Add(name, part);
        folders.Add(name);
        ContentTypes.Set(name, contentType);
        _structureEdits++;
        return part;
    }

    /// <summary>
    /// Deletes a part (FR-PKG-181): removes it, its relationships and its <c>Override</c>. Relationships that point to it are kept, so that they
    /// dangle (FR-PKG-154); removing them is the caller's choice. The part object stays readable, but can no longer be changed.
    /// </summary>
    /// <param name="name">The name of the part; compared without regard to the case of ASCII letters.</param>
    /// <exception cref="ArgumentException"><paramref name="name"/> is <c>default</c>, or the package has no part with this name.</exception>
    /// <exception cref="ObjectDisposedException">The package was disposed.</exception>
    public void DeletePart(PartName name)
    {
        RequirePartName(name, nameof(name));
        ThrowIfDisposed();
        OpcPart part = GetPart(name) ?? throw new ArgumentException("The package has no part " + name.Value + ".", nameof(name));

        _ = _parts.Remove(part);
        _ = _byName.Remove(part.Name);
        _folders?.Remove(part.Name);
        ContentTypes.Remove(part.Name);
        part.MarkDeleted();
        _structureEdits++;
    }

    /// <summary>
    /// Renames a part (FR-PKG-182): the part keeps its place in package order, its content and its content type; its relationships part and its
    /// <c>Override</c> move with it; and every internal relationship of the package whose target resolves to the old name, in the package
    /// relationships and in the relationships of every part, gets the relative reference to the new name (<see cref="PartName.MakeRelative"/>,
    /// from the package root for the package relationships), with its fragment kept.
    /// </summary>
    /// <param name="from">The name of the part; compared without regard to the case of ASCII letters.</param>
    /// <param name="to">The new name. A name equivalent to <paramref name="from"/> changes only its spelling.</param>
    /// <remarks>
    /// <para>
    /// The relationships of the renamed part move with it: a relationship to the part itself follows it, and every other internal target that
    /// resolved keeps denoting its part, so a target that the new folder would resolve differently is rewritten as a relative reference from the
    /// new name. Targets that do not resolve and external targets are kept as written.
    /// </para>
    /// <para>
    /// The relationships of every part are read first, so that every target is found; a failure there (the package's operation has ended, or a
    /// relationships part exceeds a limit) leaves the package unchanged. The renamed part and every part whose relationships were rewritten are
    /// modified (<see cref="OpcPart.IsModified"/>).
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="from"/> or <paramref name="to"/> is <c>default</c>; the package has no part <paramref name="from"/>; or <paramref name="to"/>
    /// cannot be added for a reason that <see cref="AddPart(PartName, string)"/> lists.
    /// </exception>
    /// <exception cref="ObjectDisposedException">
    /// The package was disposed, or the relationships of a part were not read yet and the package's operation has ended.
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">A relationships part that had not been read yet exceeds a limit.</exception>
    public void RenamePart(PartName from, PartName to)
    {
        RequirePartName(from, nameof(from));
        RequirePartName(to, nameof(to));
        ThrowIfDisposed();
        OpcPart part = GetPart(from) ?? throw new ArgumentException("The package has no part " + from.Value + ".", nameof(from));
        PartName old = part.Name;
        if (string.Equals(old.Value, to.Value, StringComparison.Ordinal))
        {
            return;
        }

        FolderIndex folders = GetFolders();
        folders.Remove(old);
        try
        {
            CheckFreeName(to, nameof(to), folders, part);

            // Every target must be found, so every relationships part is read before anything changes.
            foreach (OpcPart source in _parts)
            {
                _ = source.Relationships;
            }
        }
        catch
        {
            folders.Add(old);
            throw;
        }

        string contentType = part.ContentType;
        part.Rename(to);
        foreach (OpcPart source in _parts)
        {
            if (!ReferenceEquals(source, part))
            {
                _ = source.Relationships.Retarget(old, to);
            }
        }

        _ = Relationships.Retarget(old, to);
        _ = _byName.Remove(old);
        _byName.Add(to, part);
        folders.Add(to);
        ContentTypes.Remove(old);
        ContentTypes.Set(to, contentType);
        _structureEdits++;
    }

    /// <summary>Records the new content type of a part in <see cref="ContentTypes"/>.</summary>
    internal void OnContentTypeChanged(OpcPart part)
    {
        ContentTypes.Set(part.Name, part.ContentType);
    }

    /// <summary>Fails with <see cref="ObjectDisposedException"/> when the package was disposed; parts call it before they change.</summary>
    internal void ThrowIfDisposedForEdit()
    {
        ThrowIfDisposed();
    }

    /// <summary>
    /// Stores the content of a write stream in the blob store of the package, which is created on the first write (FR-PKG-183).
    /// </summary>
    /// <param name="data">The content, readable and seekable, at its start.</param>
    /// <returns>The content for the part, or <see langword="null"/> when the package was disposed and the content is discarded.</returns>
    internal PartContent? StoreWrittenContent(Stream data)
    {
        if (data.Length == 0)
        {
            return Volatile.Read(ref _disposed) != 0 ? null : BlobPartContent.Empty;
        }

        BlobStore store;
        lock (_gate)
        {
            if (Volatile.Read(ref _disposed) != 0)
            {
                return null;
            }

            store = _blobs ??= new BlobStore(_options.Blobs, _scope.Diagnostics);
        }

        BlobId blob = store.Add(data);
        return BlobPartContent.For(store, blob);
    }

    /// <summary>
    /// Creates the temporary file that a write stream moves to when its content does not fit in memory, or fails with PS0511 when temporary
    /// files are not allowed (as the blob store fails).
    /// </summary>
    internal FileStream CreateWriteSpillFile(PartName part, long observedBytes)
    {
        BlobStoreOptions blobs = _options.Blobs;
        if (!blobs.AllowTemporaryFiles)
        {
            _scope.Diagnostics.ThrowLimitExceeded(
                LimitIds.MemoryBudgetBytes,
                blobs.MaxInMemoryBytes,
                observedBytes,
                new DiagnosticLocation(PartName: MessageText.Sanitize(part.Value)));
        }

        OperationScope files;
        lock (_gate)
        {
            ThrowIfDisposed();
            files = _editScope ??= CreateEditScope(blobs);
        }

        return files.TemporaryFiles.Create(WriteFileNamePrefix, null, FileOptions.DeleteOnClose);
    }

    /// <summary>Closes and deletes a temporary file of a write stream; a file that cannot be deleted now is deleted when the package is disposed.</summary>
    internal void DiscardWriteSpillFile(FileStream file)
    {
        string path = file.Name;
        file.Dispose();
        try
        {
            _ = Volatile.Read(ref _editScope)?.TemporaryFiles.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // It stays registered, and disposing the package deletes it; the file was opened with DeleteOnClose anyway.
        }
    }

    // An operation of the package itself, for what outlives the caller's operation: limits of the Server preset, no diagnostics sink (the
    // failures that matter are reported to the package's operation), and the temporary directory of the blob options.
    private static OperationScope CreateEditScope(BlobStoreOptions blobs)
    {
        return new OperationScope(ResourceLimits.Server, DiagnosticsOptions.Default.CreateReporter(), temporaryDirectory: blobs.TemporaryDirectory);
    }

    private static void RequirePartName(PartName name, string parameterName)
    {
        if (name.Value.Length == 0)
        {
            throw new ArgumentException("The part name is the default value, which names no part.", parameterName);
        }
    }

    // Releases what editing created: the blob store of written content, the temporary files of write streams and the operation of a created
    // package. Called once, by Dispose.
    private void ReleaseEditing()
    {
        BlobStore? blobs;
        OperationScope? edit;
        lock (_gate)
        {
            blobs = _blobs;
            edit = _editScope;
        }

        blobs?.Dispose();

        // Ending the operation deletes its temporary files; a created package's operation is both.
        if (edit is not null)
        {
            edit.Complete();
            edit.Dispose();
        }

        if (_ownedScope is { } owned && !ReferenceEquals(owned, edit))
        {
            owned.Complete();
            owned.Dispose();
        }
    }

    private FolderIndex GetFolders()
    {
        if (_folders is null)
        {
            var folders = new FolderIndex();
            folders.AddFolders(PartName.PackageRelationships.Value, 1);
            foreach (OpcPart part in _parts)
            {
                folders.Add(part.Name);
            }

            _folders = folders;
        }

        return _folders;
    }

    // The rules for a new part name (FR-PKG-181; ECMA-376-2:2021 clause 6.2.2.3, a part name is never the folder of another). `renamed` is the
    // part that is being renamed, whose names do not count; the index no longer holds them.
    private void CheckFreeName(PartName name, string parameterName, FolderIndex folders, OpcPart? renamed)
    {
        if (name.IsRelationshipsPart)
        {
            throw new ArgumentException("The name " + name.Value + " is a relationships part name; relationships are edited through OpcPart.Relationships.", parameterName);
        }

        if (GetPart(name) is { } existing && !ReferenceEquals(existing, renamed))
        {
            throw new ArgumentException("The package has a part " + existing.Name.Value + ", which is equivalent to " + name.Value + ".", parameterName);
        }

        if (folders.IsFolder(name))
        {
            throw new ArgumentException("The name " + name.Value + " is the folder of other parts of the package.", parameterName);
        }

        bool hasRelationshipsName = name.TryGetRelationshipsPartName(out PartName relationshipsName);
        if (hasRelationshipsName)
        {
            if (GetPart(relationshipsName) is { } holder && !ReferenceEquals(holder, renamed))
            {
                throw new ArgumentException("The relationships part name of " + name.Value + " is the name of the part " + holder.Name.Value + ".", parameterName);
            }

            if (folders.IsFolder(relationshipsName))
            {
                throw new ArgumentException("The relationships part name of " + name.Value + " is the folder of other parts of the package.", parameterName);
            }
        }

        CheckFolders(name, name, parameterName, renamed);
        if (hasRelationshipsName)
        {
            CheckFolders(name, relationshipsName, parameterName, renamed);
        }
    }

    // Fails when a folder of `path` is a part, the relationships part of a part, or the package relationships part.
    private void CheckFolders(PartName name, PartName path, string parameterName, OpcPart? renamed)
    {
        string value = path.Value;
        for (int slash = value.IndexOf('/', 1); slash > 0; slash = value.IndexOf('/', slash + 1))
        {
            if (!PartName.TryParse(value[..slash], out PartName folder, out _))
            {
                continue;
            }

            bool taken = (GetPart(folder) is { } part && !ReferenceEquals(part, renamed))
                || folder.Equals(PartName.PackageRelationships)
                || (folder.GetSourcePartName() is { } source && GetPart(source) is { } owner && !ReferenceEquals(owner, renamed));
            if (taken)
            {
                throw new ArgumentException("The name " + name.Value + " needs " + folder.Value + " as a folder, but that is a part of the package.", parameterName);
            }
        }
    }

    /// <summary>
    /// The folders that the parts of the package and their relationships parts occupy, with the number of names in each, so that a new name can
    /// be checked against them in constant time (a part name may not be a folder of another).
    /// </summary>
    private sealed class FolderIndex
    {
        private readonly Dictionary<string, int> _folders = new(StringComparer.OrdinalIgnoreCase);

        public bool IsFolder(PartName name)
        {
            return _folders.ContainsKey(name.Value);
        }

        public void Add(PartName name)
        {
            Update(name, 1);
        }

        public void Remove(PartName name)
        {
            Update(name, -1);
        }

        // Counts every proper prefix of the name that ends before a '/': "/a/b/c.xml" occupies "/a" and "/a/b".
        public void AddFolders(string value, int delta)
        {
            for (int slash = value.IndexOf('/', 1); slash > 0; slash = value.IndexOf('/', slash + 1))
            {
                string folder = value[..slash];
                int count = _folders.GetValueOrDefault(folder) + delta;
                if (count > 0)
                {
                    _folders[folder] = count;
                }
                else
                {
                    _ = _folders.Remove(folder);
                }
            }
        }

        private void Update(PartName name, int delta)
        {
            AddFolders(name.Value, delta);
            if (name.TryGetRelationshipsPartName(out PartName relationships))
            {
                AddFolders(relationships.Value, delta);
            }
        }
    }
}
