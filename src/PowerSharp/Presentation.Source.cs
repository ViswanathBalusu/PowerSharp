// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp;

// What the presentation was loaded from (spec 01 section 6.5, D-155). Preserved and lazy parts are read from the source package long after the load, so the
// presentation owns the package and, when it opened the file itself, the file. The caller's stream is used but never disposed.
public sealed partial class Presentation
{
    private PptxSourcePackage? _sourcePackage;
    private Stream? _ownedSourceStream;

    /// <summary>Gets the PPTX package the presentation was loaded from, or <see langword="null"/> when it was created or loaded from another format.</summary>
    internal PptxSourcePackage? SourcePackage => Volatile.Read(ref _sourcePackage);

    /// <summary>Gives the presentation the package it was loaded from, which it disposes with itself. The PPTX reader calls it once.</summary>
    /// <param name="source">The package.</param>
    /// <exception cref="InvalidOperationException">The presentation has a source package already.</exception>
    internal void AttachSourcePackage(PptxSourcePackage source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (Interlocked.CompareExchange(ref _sourcePackage, source, null) is not null)
        {
            throw new InvalidOperationException("The presentation has a source package already.");
        }

        source.FindReplacedPart = FindReplacedPart;
        source.ReplaceTarget = WithReplacedTarget;
    }

    /// <summary>Lets go of the package the presentation was read from: everything it had is in the model, so a save writes all of it. Only <c>Create</c> calls it.</summary>
    internal void DetachSourcePackage()
    {
        Interlocked.Exchange(ref _sourcePackage, null)?.Dispose();
    }

    // The entry point that opened a stream hands it over after the load: the presentation keeps it as long as its package is read from it and closes it at once otherwise
    // (the source was copied or read into memory, or the format keeps nothing of its source).
    private void AdoptSourceStream(Stream stream)
    {
        if (SourcePackage is { OriginalStream: not null })
        {
            _ownedSourceStream = stream;
        }
        else
        {
            stream.Dispose();
        }
    }

    // Called by a save to a path when the new content is complete, before it replaces the target: when the target is the file that is still read from, its content
    // is moved to the blob store and the file is closed, because Windows does not replace an open file.
    private void ReleaseSourceFile(string target)
    {
        if (_ownedSourceStream is SourceFileStream file && file.Holds(target))
        {
            file.Detach(Blobs);
        }
    }

    // Called by Dispose, before the blob store goes: the package, then the file under it.
    private void DisposeSource()
    {
        Volatile.Read(ref _sourcePackage)?.Dispose();
        Interlocked.Exchange(ref _ownedSourceStream, null)?.Dispose();
    }
}
