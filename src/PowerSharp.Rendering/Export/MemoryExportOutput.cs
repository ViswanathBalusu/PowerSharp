// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;

namespace PowerSharp.Rendering.Export;

/// <summary>
/// Collects the files of an export in memory (spec 27 section 3.3, FR-PDF-008), for tests, for hosts that serve the files themselves, and for
/// callers that want to post-process them.
/// </summary>
/// <remarks>
/// <para>
/// A file appears in <see cref="Files"/> when the stream that <see cref="CreateFile"/> returned is disposed; until then
/// <see cref="Exists"/> already reports it, so a second <see cref="CreateFile"/> for the same path fails with <see cref="IOException"/>. The
/// files are listed in the order in which their streams were disposed. A file that was abandoned (its stream never disposed) is never listed.
/// </para>
/// <para>
/// Paths are compared exactly, as written. The output holds all content in memory and has no size limit of its own. It is not thread-safe.
/// </para>
/// </remarks>
public sealed class MemoryExportOutput : IExportOutput
{
    private readonly OrderedDictionary<string, ReadOnlyMemory<byte>> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _pending = new(StringComparer.Ordinal);
    private readonly ReadOnlyDictionary<string, ReadOnlyMemory<byte>> _view;

    /// <summary>Initializes an empty output.</summary>
    public MemoryExportOutput()
    {
        _view = new ReadOnlyDictionary<string, ReadOnlyMemory<byte>>(_files);
    }

    /// <summary>
    /// Gets the files whose streams were disposed, by relative path, in the order of disposal. The view is live: it shows files that are
    /// written later. The memory of an entry is not changed after its stream was disposed.
    /// </summary>
    public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> Files => _view;

    /// <inheritdoc/>
    public Stream CreateFile(string relativePath, string contentType)
    {
        ExportPathValidator.Validate(relativePath);
        ArgumentNullException.ThrowIfNull(contentType);
        if (_files.ContainsKey(relativePath) || !_pending.Add(relativePath))
        {
            throw new IOException("A file with that path was already created in this output.");
        }

        return new CommitStream(this, relativePath);
    }

    /// <inheritdoc/>
    public bool Exists(string relativePath)
    {
        ExportPathValidator.Validate(relativePath);
        return _files.ContainsKey(relativePath) || _pending.Contains(relativePath);
    }

    private void Commit(string relativePath, ReadOnlyMemory<byte> content)
    {
        _ = _pending.Remove(relativePath);
        _files.Add(relativePath, content);
    }

    /// <summary>A memory stream that hands its bytes to the output when it is disposed.</summary>
    private sealed class CommitStream : MemoryStream
    {
        private readonly MemoryExportOutput _owner;
        private readonly string _path;
        private bool _committed;

        public CommitStream(MemoryExportOutput owner, string path)
            : base(0)
        {
            _owner = owner;
            _path = path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing && !_committed)
            {
                _committed = true;
                ReadOnlyMemory<byte> content = TryGetBuffer(out ArraySegment<byte> buffer) ? buffer.AsMemory(0, (int)Length) : ToArray();
                _owner.Commit(_path, content);
            }

            base.Dispose(disposing);
        }
    }
}
