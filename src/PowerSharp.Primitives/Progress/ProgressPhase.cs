// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// The kind of work a long-running operation is doing (spec 05 section 3.4, FR-DIA-210). An operation reports the phase it is
/// in with every <see cref="ProgressInfo"/>; a change of phase is always reported, whatever the throttling (FR-DIA-212).
/// </summary>
public enum ProgressPhase
{
    /// <summary>Opening the source: detecting the format and reading the container directory.</summary>
    Opening,

    /// <summary>Decrypting the document.</summary>
    Decrypting,

    /// <summary>Reading parts, records or entries.</summary>
    Reading,

    /// <summary>Resolving references, inheritance and caches after reading.</summary>
    Resolving,

    /// <summary>Writing parts, records or entries.</summary>
    Writing,

    /// <summary>Compressing or decompressing data.</summary>
    Compressing,

    /// <summary>Rendering slides or pages.</summary>
    Rendering,

    /// <summary>Exporting to a target format.</summary>
    Exporting,

    /// <summary>Encrypting the document.</summary>
    Encrypting,

    /// <summary>Signing the document.</summary>
    Signing,

    /// <summary>Applying an operation batch.</summary>
    Applying,

    /// <summary>Importing content from another document or format.</summary>
    Importing,

    /// <summary>Checking what was changed or built, after the work itself and before it is returned.</summary>
    Linting,
}
