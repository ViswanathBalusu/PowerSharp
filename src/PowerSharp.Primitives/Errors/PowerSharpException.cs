// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// Base type of every failure that PowerSharp reports with an exception.
/// </summary>
/// <remarks>
/// <para>
/// Exceptions are for failures that stop an operation (spec 01 section 10). Recoverable problems are diagnostics,
/// never exceptions. The type is deliberately free of serialization support: it has no serialization constructor
/// and carries no <see cref="SerializableAttribute"/>, because binary exception serialization is not supported.
/// </para>
/// <para>
/// Area chapters derive their own exceptions (for example a chart or PPT exception) from this type so that a
/// host can catch all library failures with one handler.
/// </para>
/// </remarks>
public class PowerSharpException : Exception
{
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The message that describes the failure.</param>
    public PowerSharpException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The message that describes the failure.</param>
    /// <param name="innerException">The exception that caused this one, or <see langword="null"/>.</param>
    public PowerSharpException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }
}
