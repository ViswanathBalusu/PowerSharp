// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Vba;

/// <summary>Looks at the VBA project of a presentation without opening the project that the presentation holds, so that an untouched one is still copied by a save as it is.</summary>
internal static class VbaProjectAside
{
    /// <summary>Calls a function with the project.</summary>
    /// <typeparam name="T">What the function returns.</typeparam>
    /// <param name="presentation">The presentation.</param>
    /// <param name="read">The function; the project is <see langword="null"/> when there is none, and is not to be kept or changed.</param>
    /// <param name="cancellationToken">Cancels the look.</param>
    /// <returns>What the function returned.</returns>
    /// <exception cref="PowerSharpException">The project is damaged or exceeds a limit.</exception>
    internal static T Read<T>(Presentation presentation, Func<VbaProject?, T> read, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentNullException.ThrowIfNull(read);
        if (!presentation.IsVbaProjectUntouched)
        {
            return read(presentation.VbaProject);
        }

        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(DiagnosticsSinks.Null), cancellation: cancellationToken);
        using VbaProjectReader reader = presentation.OpenVbaProjectAside(scope)!;
        return read(reader.GetProject());
    }
}
