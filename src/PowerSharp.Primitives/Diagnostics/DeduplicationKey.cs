// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// What makes two diagnostics of one operation the same for de-duplication (FR-DIA-042, spec 05 section 6.1 step 4): the
/// code, the part name of the location, and the key that the raise site supplies, which defaults to the message text.
/// </summary>
/// <remarks>
/// All three parts compare ordinally. A raise site passes a key such as the attribute name when the same problem can be
/// worded differently (for example with the offending value in the message) but should be reported once per part.
/// </remarks>
/// <param name="Code">The code of the diagnostic.</param>
/// <param name="PartName">The part name of the diagnostic's location, or <see langword="null"/> when it has none.</param>
/// <param name="Key">The raise-site key, or the message text when the raise site supplied none.</param>
internal readonly record struct DeduplicationKey(DiagnosticCode Code, string? PartName, string Key)
{
    /// <summary>Builds the key of a diagnostic.</summary>
    /// <param name="diagnostic">The diagnostic.</param>
    /// <param name="raiseSiteKey">The key supplied by the raise site, or <see langword="null"/> to use the message text.</param>
    /// <returns>The key.</returns>
    public static DeduplicationKey For(Diagnostic diagnostic, string? raiseSiteKey)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return new DeduplicationKey(diagnostic.Code, diagnostic.Location?.PartName, raiseSiteKey ?? diagnostic.Message);
    }
}
