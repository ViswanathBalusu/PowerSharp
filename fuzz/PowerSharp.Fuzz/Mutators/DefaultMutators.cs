// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Fuzz.Ppt;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The mutators a campaign uses when its options name none: the baseline mutators, the byte mutators of spec 36 section 6.6, then the
/// ZIP, XML and binary-structure mutators and the one of PPT files. The order is part of what a seed reproduces, so changing it changes <see cref="Engine.EngineVersion"/>.
/// </summary>
public static class DefaultMutators
{
    /// <summary>Gets the default mutators, in order.</summary>
    public static IReadOnlyList<IMutator> All { get; } =
    [
        .. BaselineMutators.All,
        .. ByteMutators.All,
        new ZipMutator(),
        new XmlMutator(),
        new PptxPackageMutator(),
        .. StructureMutators.All,
        new PptFileMutator(),
    ];
}
