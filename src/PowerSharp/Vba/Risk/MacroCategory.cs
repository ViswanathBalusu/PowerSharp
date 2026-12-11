// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Vba.Risk;

/// <summary>
/// The capability a macro rule looks for (FR-VBA-161 to FR-VBA-166). A category groups rules; it is not a verdict.
/// </summary>
public enum MacroCategory
{
    /// <summary>An entry point that runs when a presentation opens, closes, activates or advances (FR-VBA-161).</summary>
    AutoExec = 0,

    /// <summary>Process and shell execution and automation of other applications (FR-VBA-162).</summary>
    ShellAndProcess = 1,

    /// <summary>Network access and downloads (FR-VBA-163).</summary>
    NetworkAndDownload = 2,

    /// <summary>Dynamic code, obfuscation and self-modification (FR-VBA-164).</summary>
    DynamicCodeAndEvasion = 3,

    /// <summary>File-system writes and registry access (FR-VBA-165).</summary>
    FileSystemAndRegistry = 4,

    /// <summary>Declarations of native API functions with <c>Declare</c> (FR-VBA-166).</summary>
    Declare = 5,
}
