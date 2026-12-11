// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// The stable name of one resource limit, for example <c>MaxImagePixels</c> (spec 05 section 3.3, FR-DIA-136). The name appears in
/// <c>ResourceLimitExceededException</c>, in diagnostics, in telemetry and in the documentation, and it is the name of the
/// property of <see cref="ResourceLimits"/> that holds the limit. Use the members of <see cref="LimitIds"/> rather than strings.
/// </summary>
/// <param name="Name">The name of the limit.</param>
public readonly record struct LimitId(string Name)
{
    /// <summary>Returns the name of the limit.</summary>
    /// <returns>The <see cref="Name"/>, or an empty string for the default value of the type.</returns>
    public override string ToString()
    {
        return Name ?? string.Empty;
    }
}
