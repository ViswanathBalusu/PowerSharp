// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Security;

/// <summary>
/// What a static look at an OLE object found that a consumer should know before anybody opens it (spec 32 section 4.13, FR-SEC-210). The flags are
/// facts about the bytes and names, not a verdict: <see cref="None"/> says that nothing of the list was found, not that the object is safe.
/// </summary>
[Flags]
#pragma warning disable CA1711 // The name is the one of FR-SEC-210; the type is a [Flags] enum, so the suffix is accurate.
public enum OleRiskFlags
#pragma warning restore CA1711
{
    /// <summary>The object was examined and none of the other flags applies.</summary>
    None = 0,

    /// <summary>The data starts with the signature of a program (PE, ELF, Mach-O or a Java class), or a name of the package ends in <c>.exe</c>.</summary>
    Executable = 1,

    /// <summary>A name of the package has the extension of a script, an installer or another file that runs when it is opened, such as <c>.js</c>, <c>.vbs</c>, <c>.ps1</c> or <c>.msi</c>.</summary>
    Script = 2,

    /// <summary>The object is a shortcut (<c>.lnk</c>, <c>.url</c>, <c>.scf</c>), by a name of the package or by the signature of a shell link.</summary>
    Shortcut = 4,

    /// <summary>The data is an archive (ZIP, RAR, 7z or CAB) that is not an office document.</summary>
    Archive = 8,

    /// <summary>The data is an office document with macros: a package with a VBA project or script libraries, or a compound file with a VBA storage.</summary>
    MacroEnabledDocument = 16,

    /// <summary>The object is linked: its data is in a file, on a network share or at a URL outside of the presentation.</summary>
    LinkedToExternalPath = 32,

    /// <summary>
    /// The object was not examined completely: it is encrypted, damaged, of a form that is not read, or it needs more than the bytes that the
    /// classification may read (FR-SEC-212). The other flags are then what was found until there, and a missing one means nothing.
    /// </summary>
    NotFullyChecked = 64,
}
