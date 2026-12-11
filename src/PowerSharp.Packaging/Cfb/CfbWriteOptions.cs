// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Packaging.Cfb;

/// <summary>
/// The options of <see cref="CompoundFile.Save"/> (spec 06 section 3.5, FR-PKG-360).
/// </summary>
/// <remarks>
/// The writer has no other choices to make: the layout, the directory order, the tree, the cutoff of the mini stream and every fill
/// byte follow from the tree of the file and its content, so equal files give byte-identical output (FR-PKG-361, FR-PKG-365).
/// </remarks>
/// <param name="Version">
/// The version to write: <see cref="CfbVersion.V3"/> (512-byte sectors) or <see cref="CfbVersion.V4"/> (4,096-byte sectors), or
/// <see langword="null"/> to keep the version of the file (<see cref="CompoundFile.Version"/>: that of an opened file, version 3 for a
/// file created with the default). Version 3 content that would grow beyond the version 3 size limit is written as version 4, with
/// PS0676.
/// </param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record CfbWriteOptions(CfbVersion? Version = null);
