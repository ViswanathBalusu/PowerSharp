// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a document or file format is not recognized, or is not supported for the requested
/// operation (for example saving to a format that has no writer).
/// </summary>
/// <remarks>It carries the registered code of the raise site (for example <c>PS0605</c> for a split archive) in <see cref="PowerSharpException.Code"/>.</remarks>
public sealed class UnsupportedFormatException : PowerSharpException
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="code">The registered code of the failure. It must not be <c>default</c>.</param>
    /// <param name="message">The message that describes the format problem, on one line. Document text in it must already be sanitized with <see cref="MessageText"/>.</param>
    /// <param name="location">Where in the source the format problem was found, or <see langword="null"/>.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentException"><paramref name="code"/> is <c>default(DiagnosticCode)</c>.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="message"/> is <see langword="null"/>.</exception>
    public UnsupportedFormatException(DiagnosticCode code, string message, DiagnosticLocation? location = null, Exception? innerException = null)
        : base(code, message, location, innerException)
    {
    }
}
