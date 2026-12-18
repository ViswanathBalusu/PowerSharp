// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The base of every operation an agent can apply to a presentation (spec 38 section 6.1, FR-AIX-030): a JSON object with an
/// <c>op</c> discriminator, an optional <c>id</c> that the caller chooses and an optional batch-local alias <c>as</c>.
/// </summary>
/// <remarks>
/// <para>
/// Each operation is a sealed record derived from this one that passes its name to the base constructor and has its parameters as
/// init-only properties, for example <c>public sealed record SetTextOperation() : DeckOperation("setText") { … }</c>. An
/// <see cref="OperationDescriptor{TOperation}"/> with the same name describes it to the engine, and an <see cref="IOperationModule"/>
/// contributes the descriptor (FR-AIX-130). Area chapters own the parameters of their operations; this chapter owns the members below.
/// </para>
/// <para>
/// <see cref="Op"/> is the discriminator: in JSON it is written and read by the polymorphism configuration of the operation registry
/// (FR-AIX-131), not as an ordinary property, so it carries <see cref="JsonIgnoreAttribute"/> and is not part of a derived record's JSON
/// contract. <see cref="Id"/> and <see cref="As"/> are written only when they are set.
/// </para>
/// </remarks>
[ModelHierarchy]
public abstract record DeckOperation
{
    /// <summary>Initializes the members common to every operation.</summary>
    /// <param name="op">
    /// The operation name, the <c>op</c> discriminator: 1 to <see cref="OperationDescriptor.MaxNameLength"/> ASCII letters and digits
    /// starting with a lowercase letter, for example <c>setText</c>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="op"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="op"/> is not a valid operation name.</exception>
    protected DeckOperation(string op)
    {
        ArgumentNullException.ThrowIfNull(op);
        if (!OperationDescriptor.IsValidName(op))
        {
            throw new ArgumentException(
                "The operation name '" + MessageText.Sanitize(op) + "' is not valid: use 1 to 64 ASCII letters and digits starting with a lowercase letter, as in setText.",
                nameof(op));
        }

        Op = op;
    }

    /// <summary>Gets the operation name, the <c>op</c> discriminator, for example <c>setText</c>.</summary>
    [JsonIgnore]
    public string Op { get; }

    /// <summary>
    /// Gets the caller's identifier of the operation, which results and errors repeat so that the caller can match them, or
    /// <see langword="null"/> when the caller gave none. The engine does not interpret it.
    /// </summary>
    [JsonPropertyName("id")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; init; }

    /// <summary>
    /// Gets the batch-local alias of the element the operation creates or targets, or <see langword="null"/>. Later operations of the same
    /// batch use it as the ref scope <c>$alias</c> (FR-AIX-137); the alias is not stored in the presentation.
    /// </summary>
    [JsonPropertyName("as")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? As { get; init; }
}
