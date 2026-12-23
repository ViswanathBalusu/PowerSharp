// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>The groups of objects that are written at <c>EndDocument</c>, in the order in which they are written (spec 27 FR-PDF-040).</summary>
internal enum PdfDeferredPhase
{
    /// <summary>The page tree: the held pages and the <c>/Pages</c> nodes, written right after the last page (<see cref="PageTreeBuilder.Finish"/>).</summary>
    PageTree = 0,

    /// <summary>Images that were deduplicated or written late.</summary>
    Images = 1,

    /// <summary>Fonts: the Type 0 fonts, descendants, descriptors, subsets and <c>ToUnicode</c> maps.</summary>
    Fonts = 2,

    /// <summary>The structure tree and its parent tree.</summary>
    StructureTree = 3,

    /// <summary>The outline.</summary>
    Outline = 4,

    /// <summary>The name trees and the page-label number tree.</summary>
    NameTrees = 5,

    /// <summary>The XMP metadata stream.</summary>
    Metadata = 6,

    /// <summary>The output intent and its ICC profile.</summary>
    OutputIntent = 7,

    /// <summary>The information dictionary.</summary>
    Information = 8,

    /// <summary>The document catalog, which refers to everything above and is written last.</summary>
    Catalog = 9,
}

/// <summary>
/// Holds the writers of the objects whose content is known only when the last page is done and runs them at <c>EndDocument</c> in the order
/// of spec 27 FR-PDF-040: the page tree, deferred images, fonts, structure tree, outline, name trees, metadata, output intent, information
/// dictionary and, last, the catalog. Writers of one phase run in the order in which they were added.
/// </summary>
/// <remarks>
/// A writer may add another writer to its own phase or a later one while the queue runs (a font may defer its descendant font), but not to an
/// earlier phase, whose objects were written already. The queue is empty after <see cref="WriteAll()"/>. An instance is not thread-safe.
/// </remarks>
internal sealed class DeferredObjectQueue
{
    private static readonly int s_phaseCount = Enum.GetValues<PdfDeferredPhase>().Length;

    private readonly List<Action>[] _writers;
    private int _runningPhase = -1;

    /// <summary>Creates an empty queue.</summary>
    public DeferredObjectQueue()
    {
        _writers = new List<Action>[s_phaseCount];
        for (int phase = 0; phase < _writers.Length; phase++)
        {
            _writers[phase] = [];
        }
    }

    /// <summary>Gets the number of writers waiting.</summary>
    public int Count
    {
        get
        {
            int count = 0;
            foreach (List<Action> writers in _writers)
            {
                count += writers.Count;
            }

            return count;
        }
    }

    /// <summary>Adds a writer to a phase.</summary>
    /// <param name="phase">The phase, which fixes where in the file the objects of the writer go.</param>
    /// <param name="write">Writes the objects; it runs once in <see cref="WriteAll()"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="write"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="phase"/> is not a defined value.</exception>
    /// <exception cref="InvalidOperationException">The queue is running and has passed <paramref name="phase"/>.</exception>
    public void Add(PdfDeferredPhase phase, Action write)
    {
        ArgumentNullException.ThrowIfNull(write);
        if (!Enum.IsDefined(phase))
        {
            throw new ArgumentOutOfRangeException(nameof(phase), phase, "The deferred phase is not defined.");
        }

        if ((int)phase < _runningPhase)
        {
            throw new InvalidOperationException("The deferred objects of an earlier phase were written already.");
        }

        _writers[(int)phase].Add(write);
    }

    /// <summary>Runs every writer: phase by phase, and in each phase in the order of adding, including writers added while it runs.</summary>
    /// <exception cref="InvalidOperationException">The queue is running already.</exception>
    public void WriteAll()
    {
        WriteAll(CancellationToken.None);
    }

    /// <summary>Runs every writer as <see cref="WriteAll()"/> does.</summary>
    /// <param name="ct">Checked before every writer (FR-PDF-433).</param>
    /// <exception cref="InvalidOperationException">The queue is running already.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was canceled.</exception>
    public void WriteAll(CancellationToken ct)
    {
        if (_runningPhase >= 0)
        {
            throw new InvalidOperationException("The deferred objects are being written already.");
        }

        try
        {
            for (int phase = 0; phase < _writers.Length; phase++)
            {
                _runningPhase = phase;
                List<Action> writers = _writers[phase];
                for (int index = 0; index < writers.Count; index++)
                {
                    ct.ThrowIfCancellationRequested();
                    writers[index]();
                }

                writers.Clear();
            }
        }
        finally
        {
            _runningPhase = -1;
        }
    }
}
