// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// The exception thrown when a requested operation is outside the implemented scope of PowerSharp.
/// </summary>
/// <remarks>
/// It is never thrown for content that PowerSharp merely preserves: preserved content round-trips without
/// being understood (spec 01 section 6.4).
/// </remarks>
public sealed class FeatureNotSupportedException : PowerSharpException
{
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message that names the unsupported operation.</param>
    public FeatureNotSupportedException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The message that names the unsupported operation.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    public FeatureNotSupportedException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
