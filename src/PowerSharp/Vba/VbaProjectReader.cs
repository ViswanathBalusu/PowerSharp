// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>
/// Holds the bytes of a loaded VBA project and opens them as a compound file when the project is first asked for (spec 33
/// FR-VBA-001 to FR-VBA-005, NFR-VBA-003).
/// </summary>
/// <remarks>
/// <para>
/// Constructing a reader reads nothing: the OOXML reader (through <see cref="VbaProjectLocator.FindInPackage"/>) or the PPT reader
/// (through <see cref="VbaProjectLocator.FromPptStorage"/>) hands it the blob source of the project, and <see cref="Presentation.VbaProject"/>
/// calls <see cref="GetProject"/>. The first call opens the compound file, which reads its header, FAT and directory but no stream
/// content, and maps its entries into a <see cref="VbaProjectStorage"/>; later calls return the same project and do not open the
/// file again (<see cref="ParseCount"/> stays 1). The <c>dir</c> stream, the <c>PROJECT</c> stream and the module sources are read
/// when the project's name, modules, references or other properties are first accessed (<see cref="VbaProject.EnsureLoaded"/> and
/// <see cref="VbaProjectLoader.Populate"/>, FR-VBA-004, T33.04.05), and a damaged stream is reported then, to the diagnostics of the
/// scope this reader was given. A project that is only written back unchanged never reads them: the writer copies the original bytes
/// (FR-VBA-086).
/// </para>
/// <para>
/// There is a project only when the compound file has a <c>VBA</c> storage with a <c>dir</c> stream (spec 33 section 3.1). A source
/// that is absent or empty, or a compound file without them (an OLE container that holds no macros), gives <see langword="null"/>:
/// a presentation without macros has no project (FR-VBA-003). A file that cannot be read as a compound file fails with
/// <c>CorruptDocumentException</c> and PS0671 on the first access; the failure is not remembered, so the next access reads the
/// bytes again.
/// </para>
/// <para>
/// The <see cref="OperationScope"/> is kept for the limits, cancellation and diagnostics of the compound file's lazy reads, so it
/// must outlive the project; <see cref="Dispose"/> ends the use of the file and of the source stream.
/// </para>
/// </remarks>
internal sealed class VbaProjectReader : IDisposable
{
    private readonly Lock _gate = new();
    private readonly IBlobSource? _source;
    private readonly OperationScope _scope;
    private readonly Func<IReadOnlyList<VbaProjectSignature>>? _findSignatureParts;
    private VbaProject? _project;
    private bool _parsed;
    private bool _disposed;
    private int _parseCount;

    /// <summary>Initializes a reader over the bytes of a project; nothing is read.</summary>
    /// <param name="source">The bytes of the project, or <see langword="null"/> when the document has none.</param>
    /// <param name="scope">The operation scope of the load, which must stay usable as long as the project is used.</param>
    /// <param name="options">The read options, or <see langword="null"/> for the defaults.</param>
    /// <param name="findSignatureParts">Finds the signatures that the package has beside the project, or <see langword="null"/> for a document without parts.</param>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    internal VbaProjectReader(IBlobSource? source, OperationScope scope, VbaReadOptions? options = null, Func<IReadOnlyList<VbaProjectSignature>>? findSignatureParts = null)
    {
        ArgumentNullException.ThrowIfNull(scope);
        _source = VbaProjectLocator.FromPptStorage(source);
        _scope = scope;
        _findSignatureParts = findSignatureParts;
        Options = options ?? VbaReadOptions.Default;
    }

    /// <summary>Gets the read options.</summary>
    internal VbaReadOptions Options { get; }

    /// <summary>Gets a value indicating whether the document has bytes that may hold a project; <see langword="false"/> means there is none and no read will happen.</summary>
    internal bool HasSource => _source is not null;

    /// <summary>Gets how many times the bytes were opened as a compound file; 0 before the project is first asked for, 1 after.</summary>
    internal int ParseCount => Volatile.Read(ref _parseCount);

    /// <summary>Gets the operation of the load, for a look at the project that reports to it.</summary>
    internal OperationScope Scope => _scope;

    /// <summary>Finds the signatures that the package has beside the project; opens nothing.</summary>
    /// <returns>The signatures; empty for a document without parts.</returns>
    internal IReadOnlyList<VbaProjectSignature> FindSignatureParts()
    {
        return _findSignatureParts?.Invoke() ?? [];
    }

    /// <summary>
    /// Returns the project, opening the compound file on the first call (FR-VBA-004).
    /// </summary>
    /// <returns>The project, or <see langword="null"/> when the document holds no VBA project.</returns>
    /// <exception cref="ObjectDisposedException">The reader was disposed.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.CorruptDocumentException">The bytes are not a compound file that can be read (PS0671).</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The project is larger than <see cref="VbaLimits.MaxProjectBytes"/>, or its directory than <c>MaxCfbDirectoryEntries</c> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal VbaProject? GetProject()
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_parsed)
            {
                return _project;
            }

            _project = Open();
            _parsed = true;
            return _project;
        }
    }

    /// <summary>
    /// Makes another reader of the same bytes, for a look at the project that must not count as an access to it: this reader stays unopened, so that a save still copies
    /// or drops the project without parsing it.
    /// </summary>
    /// <param name="scope">The operation of the look, which must outlive the new reader.</param>
    /// <returns>The reader; the caller disposes it.</returns>
    internal VbaProjectReader OpenAnother(OperationScope scope)
    {
        return new VbaProjectReader(_source, scope, Options, _findSignatureParts);
    }

    /// <summary>Gets whether a project is the one that this reader opened.</summary>
    /// <param name="project">The project.</param>
    /// <returns>Whether it is; opens nothing.</returns>
    internal bool Holds(VbaProject? project)
    {
        lock (_gate)
        {
            return project is not null && ReferenceEquals(_project, project);
        }
    }

    /// <summary>Ends the use of the compound file and its source stream; the project's storage cannot be read afterwards.</summary>
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _project?.Storage?.Dispose();
        }
    }

    private VbaProject? Open()
    {
        if (_source is null)
        {
            return null;
        }

        _scope.Cancellation.ThrowIfCancellationRequested();
        VbaLimits.CheckProjectBytes(_source.Length, _scope);
        Stream stream = _source.OpenRead();
        CompoundFile? file = null;
        try
        {
            Interlocked.Increment(ref _parseCount);
            file = CompoundFile.Open(stream, _scope);
            VbaProjectStorage? storage = Map(file, stream);
            if (storage is null)
            {
                file.Dispose();
                stream.Dispose();
                return null;
            }

            var project = new VbaProject { Storage = storage, FindSignatureParts = _findSignatureParts };
            project.AttachLazyLoad(_scope, Options);
            project.ResetEdited();
            return project;
        }
        catch
        {
            file?.Dispose();
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Sorts the entries of an opened compound file into the ones chapter 33 maps and the ones it preserves. Nothing is read from a
    /// stream. <c>VbaProject.FromBinary</c> uses it too.
    /// </summary>
    /// <param name="file">The opened compound file.</param>
    /// <param name="stream">The stream the file was opened from, which the returned storage owns.</param>
    /// <returns>The storage, or <see langword="null"/> when the file has no <c>VBA</c> storage with a <c>dir</c> stream.</returns>
    internal static VbaProjectStorage? Map(CompoundFile file, Stream stream)
    {
        CfbStorage root = file.Root;
        CfbStorage? vba = root.GetStorage(VbaProjectStorage.VbaStorageName);
        CfbStreamEntry? dir = vba?.GetStream(VbaProjectStorage.DirStreamName);
        if (vba is null || dir is null)
        {
            return null;
        }

        CfbStreamEntry? vbaProject = vba.GetStream(VbaProjectStorage.VbaProjectStreamName);
        CfbStreamEntry? project = root.GetStream(VbaProjectStorage.ProjectStreamName);
        CfbStreamEntry? projectWm = root.GetStream(VbaProjectStorage.ProjectWmStreamName);

        var preserved = new List<VbaPreservedEntry>();
        foreach (CfbEntry entry in root.Entries)
        {
            if (!ReferenceEquals(entry, vba) && !ReferenceEquals(entry, project) && !ReferenceEquals(entry, projectWm))
            {
                preserved.Add(new VbaPreservedEntry(string.Empty, entry));
            }
        }

        var vbaStreams = new List<CfbStreamEntry>();
        foreach (CfbEntry entry in vba.Entries)
        {
            if (entry is CfbStreamEntry streamEntry)
            {
                if (!ReferenceEquals(entry, dir) && !ReferenceEquals(entry, vbaProject))
                {
                    vbaStreams.Add(streamEntry);
                }
            }
            else
            {
                preserved.Add(new VbaPreservedEntry(VbaProjectStorage.VbaStorageName, entry));
            }
        }

        return new VbaProjectStorage(file, stream, vba, dir, vbaProject, project, projectWm, vbaStreams, preserved);
    }
}
