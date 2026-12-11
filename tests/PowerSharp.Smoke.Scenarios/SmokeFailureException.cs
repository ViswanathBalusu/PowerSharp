// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Smoke.Scenarios;

/// <summary>Thrown by a step when one of its checks does not hold; the message becomes the FAIL reason.</summary>
public sealed class SmokeFailureException : Exception
{
    /// <summary>Initializes a new instance of the <see cref="SmokeFailureException" /> class.</summary>
    public SmokeFailureException()
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SmokeFailureException" /> class.</summary>
    /// <param name="message">The reason the check failed.</param>
    public SmokeFailureException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SmokeFailureException" /> class.</summary>
    /// <param name="message">The reason the check failed.</param>
    /// <param name="innerException">The exception that caused the failure.</param>
    public SmokeFailureException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Throws a <see cref="SmokeFailureException" /> when <paramref name="condition" /> is false.</summary>
    /// <param name="condition">The check.</param>
    /// <param name="reason">The FAIL reason.</param>
    public static void ThrowUnless(bool condition, string reason)
    {
        if (!condition)
        {
            throw new SmokeFailureException(reason);
        }
    }
}
