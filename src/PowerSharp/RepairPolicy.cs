// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// What a load does with a document that breaks the rules of its format in a way PowerSharp knows how to repair
/// (spec 07 FR-DOM-304, section 8.1). <c>LoadOptions.Repair</c> selects it.
/// </summary>
/// <remarks>
/// The repairs are the ones that spec 07 section 8.1 and the format chapters (for PPTX, spec 21 section 6.10) list, each
/// with its warning code. Repairs that change no meaning, and the informational and import codes that spec 07 section 8.1
/// exempts, are never turned into failures.
/// </remarks>
public enum RepairPolicy
{
    /// <summary>
    /// The default. A repairable defect is fixed and reported as a warning on the diagnostics sink, and the load
    /// continues.
    /// </summary>
    Repair = 0,

    /// <summary>
    /// A repairable defect fails the load with <c>CorruptDocumentException</c> instead of being repaired, except for the
    /// diagnostics that spec 07 section 8.1 exempts (PS0716, PS0717, PS0718 and PS0721).
    /// </summary>
    Strict = 1,
}
