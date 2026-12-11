// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Ai.TestKit;

/// <summary>One tool call that <see cref="FunctionCallLoop"/> served: what the model asked for and what the loop answered.</summary>
/// <param name="CallId">The call ID of the model's <see cref="Microsoft.Extensions.AI.FunctionCallContent"/>.</param>
/// <param name="Name">The function name the model asked for.</param>
/// <param name="Arguments">The arguments of the call, or <see langword="null"/> when it had none.</param>
/// <param name="Result">The value the function returned, or the error text the loop sent back when the call failed.</param>
/// <param name="Exception">The exception that the function threw, or <see langword="null"/> when it succeeded.</param>
/// <param name="WasKnown"><see langword="true"/> when the request offered an invocable function of that name.</param>
public sealed record ToolInvocation(
    string CallId,
    string Name,
    IReadOnlyDictionary<string, object?>? Arguments,
    object? Result,
    Exception? Exception,
    bool WasKnown)
{
    /// <summary>
    /// Gets <see cref="Result"/> as text (see <see cref="FunctionCallScript.ResultText"/>): a function created by
    /// <c>AIFunctionFactory</c> returns its value as a <see cref="System.Text.Json.JsonElement"/>, which this turns into the plain string.
    /// </summary>
    public string ResultText => FunctionCallScript.ResultText(new Microsoft.Extensions.AI.FunctionResultContent(CallId, Result));

    /// <summary>Gets a value that tells whether the call produced a result without an error.</summary>
    public bool Succeeded => WasKnown && Exception is null;
}
