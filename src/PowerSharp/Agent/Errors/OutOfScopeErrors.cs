// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.OutOfScope;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The operation and tool errors for a request for an out-of-scope format or feature (spec 37, FR-CMP-090, FR-CMP-091, FR-CMP-011): <c>PSA3701</c>
/// for a format or feature of the register such as SWF, and <c>PSA3702</c> for a map-chart change that needs geodata PowerSharp cannot obtain.
/// </summary>
/// <remarks>
/// <para>
/// The register (<c>docs/out-of-scope/register.json</c>, through the generated table of the library) is the only source of the texts: the error
/// names the item and why it is out of scope in its message, lists the identifiers of the register's alternatives in <see cref="ValidationError.Expected"/>
/// (for example <c>html5</c>, <c>gif</c>, <c>pdf</c> instead of <c>swf</c>) and puts the sentence that names them in <see cref="ValidationError.Hint"/>,
/// so a model can switch to a supported request at once. A request key that is not in the register is not an out-of-scope request: the methods
/// report nothing and return <see langword="false"/>, and the chapter of the operation keeps its generic error (spec 37 section 3.4).
/// </para>
/// <para>
/// An operation validator calls <see cref="TryReport"/> with the member that holds the requested format or feature (<c>export_presentation</c> with
/// <c>format</c> <c>swf</c> reports at <c>/ops/0/format</c>); a tool of the AI services calls <see cref="TryCreate"/> for the <see cref="OpError"/>
/// it returns. An item that the register gives no operation code (PowerPoint 95) is reported as <c>PSA3701</c>, because FR-CMP-090 asks for it for
/// every out-of-scope format an operation is asked for.
/// </para>
/// <para>The members are safe to use from any thread.</para>
/// </remarks>
public static class OutOfScopeErrors
{
    /// <summary>The code of a requested format or feature that is out of scope: <c>PSA3701</c>.</summary>
    public const string OutOfScopeCode = "PSA3701";

    /// <summary>The code of a map-chart change that needs geodata PowerSharp cannot obtain: <c>PSA3702</c>.</summary>
    public const string MapChartGeodataCode = "PSA3702";

    /// <summary>Returns whether the register lists the request as out of scope.</summary>
    /// <param name="requestKey">The format name, file extension (without the dot) or feature key that was requested, such as <c>swf</c>; compared without regard to case.</param>
    /// <returns><see langword="true"/> when <see cref="TryReport"/> and <see cref="TryCreate"/> make an error for it.</returns>
    public static bool IsOutOfScope(string? requestKey)
    {
        return OutOfScopeRegister.TryFind(requestKey, out _);
    }

    /// <summary>Returns the alternatives that the register names for a request, as the identifiers an error lists in <see cref="ValidationError.Expected"/>.</summary>
    /// <param name="requestKey">The format name, file extension (without the dot) or feature key that was requested.</param>
    /// <returns>The identifiers in register order; empty when the request is not in the register or the register names no alternative.</returns>
    public static IReadOnlyList<string> AlternativeIds(string? requestKey)
    {
        return OutOfScopeRegister.TryFind(requestKey, out OutOfScopeItem? item) ? item.AlternativeIds : [];
    }

    /// <summary>
    /// Reports <c>PSA3701</c> or <c>PSA3702</c> for an operation that asks for an out-of-scope format or feature, when the register lists the
    /// request (FR-CMP-090, FR-CMP-091).
    /// </summary>
    /// <param name="context">The validation context of the operation.</param>
    /// <param name="requestKey">The format name, file extension (without the dot) or feature key the operation asks for, such as <c>swf</c> or <c>map-chart-geodata</c>; compared without regard to case.</param>
    /// <param name="relativePointer">The pointer of the member that holds the request, relative to the operation, such as <c>/format</c>.</param>
    /// <param name="target">The canonical text of the target ref the operation is about, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the register lists the request and an error was reported; <see langword="false"/> when it is not out of scope, and nothing was reported.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> or <paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relativePointer"/> is not a relative pointer.</exception>
    public static bool TryReport(ValidationContext context, string? requestKey, string relativePointer, string? target = null)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(relativePointer);
        if (!OutOfScopeRegister.TryFind(requestKey, out OutOfScopeItem? item))
        {
            return false;
        }

        context.Report(
            CodeOf(item),
            relativePointer,
            MessageOf(item),
            target,
            item.AlternativeIds,
            MessageText.Sanitize(requestKey),
            HintOf(item));
        return true;
    }

    /// <summary>
    /// Makes the <see cref="OpError"/> that a tool or a host returns for a request for an out-of-scope format or feature, when the register lists
    /// the request (FR-CMP-090, FR-CMP-091).
    /// </summary>
    /// <param name="requestKey">The format name, file extension (without the dot) or feature key that was requested, such as <c>swf</c>; compared without regard to case.</param>
    /// <param name="jsonPointer">The JSON Pointer of the member that holds the request, such as <c>/format</c> for a tool argument or <c>/ops/3/format</c> for an operation; empty for the whole request.</param>
    /// <param name="error">The error, or <see langword="null"/> when the register does not list the request.</param>
    /// <param name="operationIndex">The zero-based index of the operation in a batch, or <see langword="null"/> for a tool call or the request as a whole.</param>
    /// <param name="operationId">The caller's <c>id</c> of the operation, or <see langword="null"/>.</param>
    /// <param name="target">The canonical text of the target ref the request is about, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the register lists the request.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="jsonPointer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    public static bool TryCreate(
        string? requestKey,
        string jsonPointer,
        [NotNullWhen(true)] out OpError? error,
        int? operationIndex = null,
        string? operationId = null,
        string? target = null)
    {
        ArgumentNullException.ThrowIfNull(jsonPointer);
        if (operationIndex is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(operationIndex), operationIndex, "The index of an operation is not negative.");
        }

        if (!OutOfScopeRegister.TryFind(requestKey, out OutOfScopeItem? item))
        {
            error = null;
            return false;
        }

        error = new OpError(
            CodeOf(item),
            operationIndex,
            operationId,
            jsonPointer,
            MessageOf(item),
            target,
            item.AlternativeIds,
            MessageText.Sanitize(requestKey),
            HintOf(item));
        return true;
    }

    // PSA3702 for the item that the register gives it; PSA3701 for every other out-of-scope request, including an item without an operation code of its own (FR-CMP-090).
    private static string CodeOf(OutOfScopeItem item)
    {
        return item.OperationErrorCode ?? OutOfScopeCode;
    }

    private static string MessageOf(OutOfScopeItem item)
    {
        return PsaCodes.Format(CodeOf(item), item.Name + " is out of scope: " + item.Reason.TrimEnd('.', ' ') + ".");
    }

    // The register's alternatives sentence; the registry's default hint of the code when the item has no alternatives.
    private static string? HintOf(OutOfScopeItem item)
    {
        return item.Alternatives.Count == 0 ? null : item.AlternativesSentence;
    }
}
