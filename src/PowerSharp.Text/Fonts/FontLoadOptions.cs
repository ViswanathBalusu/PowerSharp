// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Text.Fonts;

/// <summary>How far font loading goes to use damaged or incomplete font data (chapter 12 section 3.3).</summary>
public enum FontTolerance
{
    /// <summary>The default: the faults of FR-LYT-024 are repaired and reported with PS1202, and a face that cannot be used is skipped with PS1201.</summary>
    Tolerant = 0,

    /// <summary>
    /// For font programs embedded in documents, such as subset fonts of a PDF file (FR-LYT-031): everything of <see cref="Tolerant"/>, and
    /// a missing or unusable <c>head</c>, <c>maxp</c>, <c>cmap</c> or <c>hhea</c> is defaulted, missing tables are reported, and all
    /// checksum, <c>loca</c> and <c>glyf</c> faults are reported while loading instead of on first use. Collections are loaded as <see cref="Tolerant"/>.
    /// </summary>
    Embedded = 1,
}

/// <summary>
/// The options of <see cref="FontFace.Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/> (chapter 12 section 3.3). Loading is tolerant: the
/// faults of FR-LYT-024 are repaired and reported with PS1202, and a face that cannot be used is skipped with PS1201.
/// </summary>
public sealed record FontLoadOptions
{
    private readonly int? _faceIndex;
    private readonly FontTolerance _tolerance;

    /// <summary>Gets the options with every default: all faces, no source name, diagnostics discarded.</summary>
    public static FontLoadOptions Default { get; } = new();

    /// <summary>Gets the index of the only face to load from a collection, or <see langword="null"/> (the default) to load every face.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
    public int? FaceIndex
    {
        get => _faceIndex;
        init
        {
            if (value is < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "A face index is not negative.");
            }

            _faceIndex = value;
        }
    }

    /// <summary>Gets how tolerant loading is; <see cref="FontTolerance.Tolerant"/> by default.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="FontTolerance"/>.</exception>
    public FontTolerance Tolerance
    {
        get => _tolerance;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The tolerance is not a known value.");
            }

            _tolerance = value;
        }
    }

    /// <summary>Gets the metrics that replace those of the loaded faces (FR-LYT-032), or <see langword="null"/> (the default) to keep them.</summary>
    public FontMetricOverrides? Metrics { get; init; }

    /// <summary>Gets the name of the font data, such as its file name or part name, which diagnostics and <see cref="FontFaceId.Source"/> carry; <see langword="null"/> for none.</summary>
    public string? SourceName { get; init; }

    /// <summary>
    /// Gets the sink that receives the diagnostics of the load and of the tables the faces read later on first use (PS1201, PS1202), or
    /// <see langword="null"/> to discard them.
    /// </summary>
    public IDiagnosticsSink? Diagnostics { get; init; }
}
