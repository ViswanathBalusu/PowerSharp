// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text.Json;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// Why a shared JSON value of an operation (a length, a color) does not parse (spec 38 section 6.6, FR-AIX-211): the operation error code,
/// a sentence about the value without its location, the forms that would be accepted, what was found and a hint.
/// </summary>
/// <param name="Code">The <c>PSA</c> code, a registered operation error code.</param>
/// <param name="Detail">What is wrong with the value, written for a model to act on; it quotes request text only sanitized and truncated.</param>
/// <param name="Expected">The forms the value may take, as in <see cref="ValidationError.Expected"/>.</param>
/// <param name="Found">What was found, or <see langword="null"/>.</param>
/// <param name="Hint">How to fix the value, or <see langword="null"/> for the default hint of the code.</param>
/// <param name="MemberPointer">
/// The JSON Pointer of the offending member inside the value, relative to the value (<c>/alpha</c> inside a color object); empty when
/// the whole value is meant.
/// </param>
internal sealed record ValueFailure(string Code, string Detail, IReadOnlyList<string> Expected, string? Found, string? Hint, string MemberPointer = "")
{
    /// <summary>Gets the sentence of the failure and the allowed forms, for a message.</summary>
    internal string Text => Expected.Count == 0 ? Detail : Detail + " Allowed: " + string.Join("; ", Expected) + ".";
}

/// <summary>
/// The exception that the converters of the shared JSON values (<see cref="LengthJsonConverter"/>, <see cref="ColorValueJsonConverter"/>)
/// throw for a value they cannot read. It is a <see cref="JsonException"/>, so every serializer call handles it as usual; it also carries
/// the <see cref="ValueFailure"/>, from which <see cref="RequestReader"/> makes an error with the code of the value, the pointer of the
/// value and what is allowed, instead of the generic <c>PSA3805</c> that an unknown <see cref="JsonException"/> gets.
/// </summary>
internal sealed class ValueLiteralException : JsonException
{
    /// <summary>Creates the exception of a failure.</summary>
    /// <param name="failure">The failure.</param>
    internal ValueLiteralException(ValueFailure failure)
        : base(PsaCodes.Format(failure.Code, failure.Text))
    {
        Failure = failure;
    }

    /// <summary>Gets the failure.</summary>
    internal ValueFailure Failure { get; }

    /// <summary>Finds the failure in an exception of a serializer call, which may have wrapped it.</summary>
    /// <param name="exception">The exception.</param>
    /// <param name="failure">The failure, or <see langword="null"/> when the exception is not about a shared value.</param>
    /// <returns><see langword="true"/> when the exception, or the exception inside it, is a <see cref="ValueLiteralException"/>.</returns>
    internal static bool TryGetFailure(Exception exception, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out ValueFailure? failure)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is ValueLiteralException literal)
            {
                failure = literal.Failure;
                return true;
            }
        }

        failure = null;
        return false;
    }
}
