// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using PowerSharp.Primitives.Operations;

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
/// <b>Warnings.</b> A problem that does not stop the operation is reported with <see cref="ReportWarning"/>: it lands in
/// <see cref="OperationResult.Diagnostics"/> of the operation, next to the diagnostics that the model raised while the operation ran
/// (FR-DIA-310), and the operation goes on. <see cref="Report"/> rejects the operation.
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

    // Made on first use for a context outside the engine, which has none of its own.
    private OperationDiagnostics? _diagnostics;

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
    /// <param name="diagnostics">The diagnostics and scope of the operation, shared with its apply context, or <see langword="null"/> for its own.</param>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    internal ValidationContext(Presentation presentation, int operationIndex, BatchAliases? aliases, RefResolver? resolver, OperationDiagnostics? diagnostics = null)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        Presentation = presentation;
        OperationIndex = operationIndex;
        Aliases = aliases ?? new BatchAliases();
        Resolver = resolver ?? RefResolver.Default;
        Errors = new ReadOnlyCollection<ValidationError>(_errors);
        _diagnostics = diagnostics;
    }

    /// <summary>Gets the presentation, in the state left by the preceding operations of the batch (FR-AIX-136).</summary>
    public Presentation Presentation { get; }

    /// <summary>Gets the zero-based position of the operation in the batch, the <c>3</c> of the JSON Pointer <c>/ops/3</c>.</summary>
    public int OperationIndex { get; }

    internal PowerSharp.Primitives.Resources.IResourceResolver? Resources { get; init; }

    // Finds the passwords and certificates that an operation names.
    internal HostSecurityServices Host { get; init; } = HostSecurityServices.None;

    // The decks that importSlides reads, open until the batch ends.
    internal Slides.ImportSources Sources { get; init; } = new(null);

    // What an operation that holds operations needs of its batch; null outside of an engine.
    internal BatchInfo? Batch { get; init; }

    // Whether the first operation that fails ends the batch.
    internal bool IsAtomic { get; init; }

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

    /// <summary>
    /// Gets the diagnostics and warnings of the operation so far, in the order they were raised; a copy. The engine puts them into
    /// <see cref="OperationResult.Diagnostics"/>.
    /// </summary>
    public IReadOnlyList<OperationDiagnostic> Diagnostics => (_diagnostics ??= new OperationDiagnostics()).ToList();

    /// <summary>
    /// Gets the scope the operation runs in, which the engine ends: its <see cref="OperationScope.Cancellation"/> and
    /// <see cref="OperationScope.CreateCheckpoint"/> for a validator that does long work, and its <see cref="OperationScope.Diagnostics"/> for code
    /// that takes a reporter.
    /// </summary>
    public OperationScope Scope => (_diagnostics ??= new OperationDiagnostics()).Scope;

    /// <summary>Returns the JSON Pointer into the request of a member of the operation.</summary>
    /// <param name="relativePointer">The pointer relative to the operation: empty for the operation itself, otherwise it starts with <c>/</c>, as in <c>/bounds/width</c>.</param>
    /// <returns>The pointer, such as <c>/ops/3/bounds/width</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="relativePointer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="relativePointer"/> is not empty and does not start with <c>/</c>.</exception>
    public string JsonPointerFor(string relativePointer)
    {
        return PointerFor(OperationIndex, relativePointer);
    }

    // The layout services of the request, for operations that measure text.
    internal PowerSharp.Formats.LayoutServices Layout { get; init; } = PowerSharp.Formats.LayoutServices.None;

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

    /// <summary>
    /// Reports a warning: something the caller should know that does not stop the operation. It lands in
    /// <see cref="OperationResult.Diagnostics"/>; a repeat of a warning already reported, also by the applier, is dropped.
    /// </summary>
    /// <param name="code">A registered <c>PSA</c> code, such as <c>PSA0912</c>.</param>
    /// <param name="relativePointer">The pointer of the member it is about relative to the operation, such as <c>/name</c>; see <see cref="JsonPointerFor"/>.</param>
    /// <param name="message">The message, written for a model to act on; quote document text only sanitized and truncated.</param>
    /// <param name="target">The canonical text of the ref the warning is about, or <see langword="null"/>.</param>
    /// <param name="expected">What was expected, or <see langword="null"/>.</param>
    /// <param name="found">What was found, or <see langword="null"/>.</param>
    /// <param name="hint">What to do about it, or <see langword="null"/> for the default hint of the code.</param>
    /// <exception cref="ArgumentNullException"><paramref name="code"/>, <paramref name="relativePointer"/> or <paramref name="message"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">
    /// <paramref name="code"/> is not a registered <c>PSA</c> code, <paramref name="relativePointer"/> is not a relative pointer, or
    /// <paramref name="message"/> is empty.
    /// </exception>
    public void ReportWarning(
        string code,
        string relativePointer,
        string message,
        string? target = null,
        IReadOnlyList<string>? expected = null,
        string? found = null,
        string? hint = null)
    {
        (_diagnostics ??= new OperationDiagnostics()).Warn(OperationIndex, code, relativePointer, message, target, expected, found, hint);
    }

    /// <summary>Returns the JSON Pointer into the request of a member of an operation; see <see cref="JsonPointerFor"/>.</summary>
    /// <param name="operationIndex">The index of the operation.</param>
    /// <param name="relativePointer">The pointer relative to the operation.</param>
    /// <returns>The pointer.</returns>
    internal static string PointerFor(int operationIndex, string relativePointer)
    {
        ArgumentNullException.ThrowIfNull(relativePointer);
        if (relativePointer.Length > 0 && relativePointer[0] != '/')
        {
            throw new ArgumentException("A relative JSON Pointer is empty or starts with '/', as in /bounds/width.", nameof(relativePointer));
        }

        return "/ops/" + operationIndex.ToString(CultureInfo.InvariantCulture) + relativePointer;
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
