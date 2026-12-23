// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The structure-aware mutators for compound files, binary records, images and fonts (T36.06.06, FR-TST-212). Add <see cref="All"/> to the
/// mutators of a campaign, or to <see cref="BaselineMutators.All"/>, so that targets of these formats get them.
/// </summary>
public static class StructureMutators
{
    /// <summary>Gets the mutators of CFB, record, image and font targets, in a fixed order (the order is part of what a seed reproduces).</summary>
    public static IReadOnlyList<IMutator> All { get; } =
    [
        new CfbMutator(),
        new RecordMutator(),
        new ImageMutator(),
        new FontMutator(),
        new MetafileMutator(),
    ];
}
