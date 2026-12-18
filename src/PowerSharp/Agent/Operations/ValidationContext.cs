// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// What an operation validator sees: the presentation in the state the preceding operations of the batch left it in, the position of
/// the operation in the batch, the batch's aliases, and the list in which the validator reports what is wrong (spec 38 section 6.2,
/// FR-AIX-030, FR-AIX-034, FR-AIX-136, FR-AIX-137).
/// </summary>
/// <remarks>
/// <para>
/// The engine creates one context per operation; validators only read the presentation. A validator must not change it, so that a
/// batch is validated before anything is committed. Because the engine validates operation <c>k</c> against the transaction state
/// that operations <c>0</c> to <c>k - 1</c> left, an operation can target content that an earlier operation of the batch created
/// (FR-AIX-136).
/// </para>
/// <para>
/// A validator reports every problem it finds with <see cref="Report"/> or with the helpers of <see cref="CommonChecks"/>, which
/// resolve targets (<c>PSA3803</c>, <c>PSA3804</c>) and check ranges (<c>PSA3806</c>), and carries on, so that one pass lists all
/// problems of an operation. The engine reads <see cref="Errors"/> after the validator returns. A validator does not throw for a bad
/// operation. At most <see cref="MaxErrors"/> errors are kept per operation; <see cref="HasMoreErrors"/> says when there were more.
/// </para>
/// <para>
/// Pointers a validator passes are relative to the operation and start with <c>/</c>, such as <c>/target</c> or <c>/bounds/width</c>
/// (RFC 6901, member names with <c>~</c> or <c>/</c> escaped as <c>~0</c> and <c>~1</c>); the context prefixes <c>/ops/{index}</c>.
/// </para>
/// </remarks>
public sealed class ValidationContext
{
    /// <summary>The most errors one context keeps: 100.</summary>
    public const int MaxErrors = 100;

    private readonly List<ValidationError> _errors = [];

    /// <summary>Creates the context of one operation, without aliases and with the core ref resolver.</summary>
    /// <param name="presentation">The presentation, in the state left by the preceding operations of the batch.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ValidationContext(Presentation presentation, int operationIndex)
        : this(presentation, operationIndex, null, null)
    {
    }

    /// <summary>Creates the context of one operation.</summary>
    /// <param name="presentation">The presentation, in the state left by the preceding operations of the batch.</param>
    /// <param name="operationIndex">The zero-based position of the operation in the batch.</param>
    /// <param name="aliases">The aliases of the batch, or <see langword="null"/> for an empty set.</param>
    /// <param name="resolver">The resolver of refs, with the area step resolvers, or <see langword="null"/> for <see cref="RefResolver.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ValidationContext(Presentation presentation, int operationIndex, BatchAliases? aliases, RefResolver? resolver)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        Presentation = presentation;
        OperationIndex = operationIndex;
        Aliases = aliases ?? new BatchAliases();
        Resolver = resolver ?? RefResolver.Default;
        Errors = new ReadOnlyCollection<ValidationError>(_errors);
    }

    /// <summary>Gets the presentation, in the state left by the preceding operations of the batch (FR-AIX-136).</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the zero-based position of the operation in the batch, the <c>3</c> of the JSON Pointer <c>/ops/3</c>.</summary>
    public int OperationIndex { get; }

    /// <summary>Gets the aliases that earlier operations of the batch declared and bound (FR-AIX-137).</summary>
    public BatchAliases Aliases { get; }

    /// <summary>Gets the resolver that turns refs into model nodes: the core steps and the steps the area modules registered.</summary>
    public RefResolver Resolver { get; }

    /// <summary>Gets the errors reported so far, in report order.</summary>
    public IReadOnlyList<ValidationError> Errors { get; }

    /// <summary>Gets a value indicating whether an error was reported.</summary>
    public bool HasErrors => _errors.Count > 0;

    /// <summary>Gets a value indicating whether more than <see cref="MaxErrors"/> errors were reported, so that <see cref="Errors"/> is not complete.</summary>
    public bool HasMoreErrors { get; private set; }

    /// <summary>Returns the JSON Pointer into the request of a member of the operation.</summary>
    /// <param name="relativePointer">The pointer relative to the operation: empty for the operation itself, otherwise it starts with <c>/</c>, as in <c>/bounds/width</c>.</param>
    /// <returns>The pointer, such as <c>/ops/3/bounds/width</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relativePointer"/> is not empty and does not start with <c>/</c>.</exception>
    public string JsonPointerFor(string relativePointer)
    {
        ArgumentNullException.ThrowIfNull(relativePointer);
        if (relativePointer.Length > 0 && relativePointer[0] != '/')
        {
            throw new ArgumentException("A relative JSON Pointer is empty or starts with '/', as in /bounds/width.", nameof(relativePointer));
        }

        return "/ops/" + OperationIndex.ToString(CultureInfo.InvariantCulture) + relativePointer;
    }

    /// <summary>Reports an error of the operation.</summary>
    /// <param name="code">The code: <c>PSA</c> and four digits, such as <c>PSA3806</c> or a code of the area chapter.</param>
    /// <param name="relativePointer">The pointer of the offending member relative to the operation, such as <c>/bounds/width</c>; see <see cref="JsonPointerFor"/>.</param>
    /// <param name="message">The message, written for a model to act on; quote document text only sanitized and truncated.</param>
    /// <param name="target">The canonical text of the target ref the error is about, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">How to fix it, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/>, <paramref name="relativePointer"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="code"/> is not <c>PSA</c> and four digits, <paramref name="relativePointer"/> is not a relative pointer, or
    /// <paramref name="message"/> is empty.
    /// </exception>
    public void Report(
        string code,
        string relativePointer,
        string message,
        string? target = null,
        IReadOnlyList<string>? expected = null,
        string? found = null,
        string? hint = null)
    {
        ArgumentNullException.ThrowIfNull(code);
        ArgumentNullException.ThrowIfNull(message);
        if (!IsCode(code))
        {
            throw new ArgumentException("The code '" + code + "' is not an operation error code; use PSA and four digits, as in PSA3806.", nameof(code));
        }

        if (message.Length == 0)
        {
            throw new ArgumentException("The message must say what is wrong and how to fix it.", nameof(message));
        }

        Add(new ValidationError(code, OperationIndex, JsonPointerFor(relativePointer), message, target, expected, found, hint));
    }

    /// <summary>Adds an error made elsewhere, for example by <see cref="BatchAliases"/>.</summary>
    /// <param name="error">The error.</param>
    internal void Add(ValidationError error)
    {
        if (_errors.Count >= MaxErrors)
        {
            HasMoreErrors = true;
            return;
        }

        _errors.Add(error);
    }

    private static bool IsCode(string code)
    {
        if (code.Length != 7 || !code.StartsWith("PSA", StringComparison.Ordinal))
        {
            return false;
        }

        for (int i = 3; i < 7; i++)
        {
            if (!char.IsAsciiDigit(code[i]))
            {
                return false;
            }
        }

        return true;
    }
}
