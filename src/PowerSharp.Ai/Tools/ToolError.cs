// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Ai;

/// <summary>Why a tool did not do what it was asked, in the error form of the operations (spec 38 section 6.4).</summary>
internal sealed record ToolError(string Code, string Message)
{
    internal const string ApprovalRefused = "PSA3901";

    /// <summary>Gets whether a code says that a person did not approve the call: the general one, or that of the operations on protection or on macros (FR-SEC-303, FR-VBA-202).</summary>
    internal static bool IsApprovalRefusal(string? code)
    {
        return code is ApprovalRefused or "PSA3203" or "PSA3303";
    }
    internal const string DeckNotOpen = "PSA4010";
    internal const string LimitExceeded = "PSA0501";

    public string Pointer { get; init; } = string.Empty;

    public string? Target { get; init; }

    public IReadOnlyList<string> Expected { get; init; } = [];

    public string? Found { get; init; }

    public string? Hint { get; init; }

    public string? CorrelationId { get; init; }

    /// <summary>Gets the JSON of the conversion report that explains why a save was refused, or <see langword="null"/>.</summary>
    public string? Report { get; init; }

    /// <summary>Makes an error whose message is that of the code, followed by a detail.</summary>
    internal static ToolError Of(string code, string? detail = null)
    {
        return new ToolError(code, PsaCodes.Format(code, detail)) { Hint = PsaCodes.DefaultHint(code) };
    }

    /// <summary>Gives the error of a value inside an argument.</summary>
    internal static ToolError From(OpError error, string argument)
    {
        return new ToolError(error.Code, error.Message) { Pointer = argument + error.JsonPointer, Expected = error.Expected, Found = error.Found, Hint = error.Hint };
    }

    internal static ToolError Argument(string pointer, string detail)
    {
        return Of(PsaCodes.SchemaViolation, detail) with { Pointer = pointer };
    }

    internal static ToolError NoDeck(string? found)
    {
        return Of(DeckNotOpen) with
        {
            Pointer = "/deck",
            Found = found is null ? null : MessageText.Sanitize(found),
            Hint = found is null
                ? "Name the deck: leave deck out only when exactly one deck is open."
                : "Use the handle that the tool that opened, created or built the deck returned.",
        };
    }

    internal static ToolError UnknownRef(string pointer, string reference, string? reason)
    {
        return Of(PsaCodes.UnknownTarget, reason is null ? null : MessageText.Sanitize(reason)) with
        {
            Pointer = pointer,
            Target = MessageText.Sanitize(reference),
            Hint = "Read the deck again with describe_presentation and use a ref of the result.",
        };
    }
}

/// <summary>Ends a tool with an error for the model. It never leaves this assembly.</summary>
internal sealed class ToolFailureException(ToolError error) : Exception(error.Message)
{
    internal ToolError Error { get; } = error;
}
