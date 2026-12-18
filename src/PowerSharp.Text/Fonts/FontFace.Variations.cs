// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Threading;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;
using PowerSharp.Text.Fonts.Variations;

namespace PowerSharp.Text.Fonts;

/// <summary>The variation axes and named instances of a face (chapter 12 section 4.13, FR-LYT-330).</summary>
public sealed partial class FontFace
{
    private VariationSpace? _variations;
    private int _variationsLoaded;

    /// <summary>Gets the variation axes of the <c>fvar</c> table; empty for a static face and for a face whose <c>fvar</c> table is unusable (PS1202).</summary>
    public IReadOnlyList<VariationAxis> Axes => Variations?.Axes ?? [];

    /// <summary>Gets the named instances of the <c>fvar</c> table, with names from the <c>name</c> and <c>STAT</c> tables; empty for a static face.</summary>
    public IReadOnlyList<NamedInstance> NamedInstances => Variations?.NamedInstances ?? [];

    /// <summary>Gets the design space of a variable face, read on first use, or <see langword="null"/> for a static face.</summary>
    internal VariationSpace? Variations
    {
        get
        {
            if (Volatile.Read(ref _variationsLoaded) == 0)
            {
                // Two threads may both read the tables; they read the same bytes and the first result wins.
                var space = VariationSpace.Load(_directory, _reporter, NameTable.Load(_directory, _reporter));
                Interlocked.CompareExchange(ref _variations, space, null);
                Volatile.Write(ref _variationsLoaded, 1);
            }

            return Volatile.Read(ref _variations);
        }
    }
}
