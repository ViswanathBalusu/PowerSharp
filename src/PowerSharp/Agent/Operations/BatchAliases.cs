// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The batch-local aliases of one batch (spec 38 section 6.3, FR-AIX-137): an operation names the element it creates or targets with
/// <see cref="DeckOperation.As"/>, and later operations of the same batch use <c>$alias</c> as the scope of a ref, so that a batch can
/// refer to content that it created itself.
/// </summary>
/// <remarks>
/// <para>
/// An alias name is 1 to <see cref="MaxNameLength"/> ASCII letters, digits, <c>_</c> or <c>-</c>, starting with a letter or <c>_</c>,
/// compared ordinally. A ref that starts with <c>$</c> is an alias ref: <c>$box</c> is the element bound to <c>box</c>, and
/// <c>$box/text@0..5</c> is the ref the element's ref followed by <c>/text@0..5</c> would be, so <c>box</c> bound to
/// <c>slide:257/shape:4</c> gives <c>slide:257/shape:4/text@0..5</c>. The name ends at the first <c>/</c> or <c>@</c>. Aliases are not
/// stored in the presentation and never appear in output; results use canonical refs.
/// </para>
/// <para>
/// The engine drives one instance per batch, in operation order: <see cref="Declare"/> for the <c>as</c> of operation <c>k</c> before
/// operation <c>k</c> is validated (an invalid or duplicate alias is <c>PSA3810</c>), then validation of the operation, which expands
/// alias refs with <see cref="Expand"/>, usually through <see cref="ValidationContext"/>, then the applier, then <see cref="Bind(string, ApplyContext)"/>
/// with the refs the applier reported. An alias is usable by operations after the one that declares it, and only when that operation
/// created or changed an element; otherwise using it is <c>PSA3810</c> too. A dry run and a real run bind the same refs, so they
/// report the same errors.
/// </para>
/// <para>An instance is not thread-safe; a batch is applied by one thread.</para>
/// </remarks>
public sealed class BatchAliases
{
    /// <summary>The longest alias name: 64 characters.</summary>
    public const int MaxNameLength = 64;

    private const string NameForm = "1 to 64 ASCII letters, digits, '_' or '-', starting with a letter or '_'";

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly List<string> _names = [];

    /// <summary>Creates an empty set of aliases.</summary>
    public BatchAliases()
    {
        Names = new ReadOnlyCollection<string>(_names);
    }

    /// <summary>Gets the declared alias names in declaration order.</summary>
    public IReadOnlyList<string> Names { get; }

    /// <summary>Gets the number of declared aliases.</summary>
    public int Count => _names.Count;

    /// <summary>Tells whether a text is a valid alias name: see the class remarks.</summary>
    /// <param name="alias">The text, without a leading <c>$</c>.</param>
    /// <returns><see langword="true"/> when the text could be the <c>as</c> of an operation.</returns>
    public static bool IsValidName(string? alias)
    {
        return alias is not null && IsValidName(alias.AsSpan());
    }

    /// <summary>Tells whether a ref text starts with <c>$</c>, the mark of an alias ref.</summary>
    /// <param name="text">The ref text, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="text"/> is an alias ref.</returns>
    public static bool IsAliasRef(string? text)
    {
        return text is { Length: > 0 } && text[0] == '$';
    }

    /// <summary>Tells whether an alias is declared.</summary>
    /// <param name="alias">The alias name.</param>
    /// <returns><see langword="true"/> when an operation declared the alias, bound or not.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> is <see langword="null"/>.</exception>
    public bool IsDeclared(string alias)
    {
        ArgumentNullException.ThrowIfNull(alias);
        return _entries.ContainsKey(alias);
    }

    /// <summary>Looks up the element an alias is bound to.</summary>
    /// <param name="alias">The alias name.</param>
    /// <param name="reference">The canonical ref, or <see langword="null"/> when the alias is not declared or not bound yet.</param>
    /// <returns><see langword="true"/> when the alias is bound.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> is <see langword="null"/>.</exception>
    public bool TryGetRef(string alias, [NotNullWhen(true)] out ElementRef? reference)
    {
        ArgumentNullException.ThrowIfNull(alias);
        if (_entries.TryGetValue(alias, out Entry? entry) && entry.Ref is not null)
        {
            reference = entry.Ref;
            return true;
        }

        reference = null;
        return false;
    }

    /// <summary>Declares the alias of an operation (<see cref="DeckOperation.As"/>), before the operation is validated.</summary>
    /// <param name="alias">The alias name, without <c>$</c>.</param>
    /// <param name="operationIndex">The zero-based index of the declaring operation in the batch.</param>
    /// <returns>
    /// <see langword="null"/> when the alias is declared; otherwise the <c>PSA3810</c> error at <c>/ops/{operationIndex}/as</c> for an
    /// invalid name or a name that an earlier operation declared (the alias stays with the first operation).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    public ValidationError? Declare(string alias, int operationIndex)
    {
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        string jsonPointer = "/ops/" + Number(operationIndex) + "/as";
        if (!IsValidName(alias.AsSpan()))
        {
            string hint = alias.StartsWith('$')
                ? "Write the alias without the '$' in 'as'; later operations use it as '$" + MessageText.Sanitize(alias.AsSpan(1)) + "'."
                : "Choose a name made of letters, digits, '_' and '-' that starts with a letter or '_'.";
            return new ValidationError(
                ValidationError.InvalidAliasCode,
                operationIndex,
                jsonPointer,
                "The alias '" + MessageText.Sanitize(alias) + "' of operation " + Number(operationIndex) + " is not valid; an alias is " + NameForm + ".",
                null,
                [NameForm],
                MessageText.Sanitize(alias),
                hint);
        }

        if (_entries.TryGetValue(alias, out Entry? existing))
        {
            return new ValidationError(
                ValidationError.InvalidAliasCode,
                operationIndex,
                jsonPointer,
                "The alias '" + alias + "' of operation " + Number(operationIndex) + " is already declared by operation "
                    + Number(existing.DeclaredAt) + "; an alias names one element in a batch.",
                null,
                ["an alias that no earlier operation of the batch declares"],
                alias,
                "Give this operation another alias, or refer to the element with '$" + alias + "'.");
        }

        _entries.Add(alias, new Entry(operationIndex));
        _names.Add(alias);
        return null;
    }

    /// <summary>Binds a declared alias to the element its operation created or targeted.</summary>
    /// <param name="alias">The alias name, declared with <see cref="Declare"/>.</param>
    /// <param name="reference">The canonical ref of the element.</param>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="alias"/> is not declared.</exception>
    /// <exception cref="InvalidOperationException">The alias is bound already.</exception>
    public void Bind(string alias, ElementRef reference)
    {
        ArgumentNullException.ThrowIfNull(alias);
        ArgumentNullException.ThrowIfNull(reference);
        if (!_entries.TryGetValue(alias, out Entry? entry))
        {
            throw new ArgumentException("The alias '" + MessageText.Sanitize(alias) + "' is not declared; call Declare first.", nameof(alias));
        }

        if (entry.Ref is not null)
        {
            throw new InvalidOperationException("The alias '" + alias + "' is bound already.");
        }

        entry.Ref = reference;
    }

    /// <summary>
    /// Binds a declared alias to the element an applier reported: the first created ref, otherwise the first changed ref. An operation
    /// that created, changed and deleted nothing, or only deleted, leaves the alias unbound.
    /// </summary>
    /// <param name="alias">The alias name, declared with <see cref="Declare"/>.</param>
    /// <param name="applied">The context the operation's applier reported to.</param>
    /// <returns><see langword="true"/> when the alias is bound to an element.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="alias"/> or <paramref name="applied"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="alias"/> is not declared.</exception>
    /// <exception cref="InvalidOperationException">The alias is bound already.</exception>
    public bool Bind(string alias, ApplyContext applied)
    {
        ArgumentNullException.ThrowIfNull(applied);
        ElementRef? reference = applied.Created.Count > 0 ? applied.Created[0] : applied.Changed.Count > 0 ? applied.Changed[0] : null;
        if (reference is null)
        {
            ArgumentNullException.ThrowIfNull(alias);
            if (!_entries.ContainsKey(alias))
            {
                throw new ArgumentException("The alias '" + MessageText.Sanitize(alias) + "' is not declared; call Declare first.", nameof(alias));
            }

            return false;
        }

        Bind(alias, reference);
        return true;
    }

    /// <summary>
    /// Replaces the alias scope of a ref text with the ref the alias is bound to: <c>$box/text</c> becomes <c>slide:257/shape:4/text</c>.
    /// A text that does not start with <c>$</c> is returned unchanged. The result is not checked as a ref; resolve it
    /// (<see cref="ValidationContext"/> does).
    /// </summary>
    /// <param name="text">The ref text, such as <c>$box/text@0..5</c>.</param>
    /// <param name="operationIndex">The zero-based index of the operation that uses the ref; only earlier operations' aliases can be used.</param>
    /// <param name="jsonPointer">The JSON Pointer of the member the text is in, for the error.</param>
    /// <param name="expanded">The text with the alias replaced, or <paramref name="text"/> when it has no alias or the alias is wrong.</param>
    /// <returns>
    /// <see langword="null"/> when the text has no alias or the alias is expanded; otherwise the <c>PSA3810</c> error for a name that
    /// is not valid, not declared by an earlier operation (with the closest declared names in <see cref="ValidationError.Expected"/>), or
    /// whose operation created or changed no element.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="jsonPointer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="operationIndex"/> is negative.</exception>
    public ValidationError? Expand(string text, int operationIndex, string jsonPointer, out string expanded)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(jsonPointer);
        ArgumentOutOfRangeException.ThrowIfNegative(operationIndex);
        expanded = text;
        if (!IsAliasRef(text))
        {
            return null;
        }

        int end = text.AsSpan(1).IndexOfAny('/', '@');
        end = end < 0 ? text.Length : end + 1;
        ReadOnlySpan<char> name = text.AsSpan(1, end - 1);
        if (!IsValidName(name))
        {
            return new ValidationError(
                ValidationError.InvalidAliasCode,
                operationIndex,
                jsonPointer,
                "The alias ref '" + MessageText.Sanitize(text) + "' does not start with a valid alias; write '$' and the alias, then the steps, as in '$box/text'. An alias is "
                    + NameForm + ".",
                null,
                ["$alias or $alias/step..."],
                MessageText.Sanitize(text),
                "Use the name that 'as' declared, without anything else before the first '/'.");
        }

        string alias = new(name);
        if (!_entries.TryGetValue(alias, out Entry? entry))
        {
            return Unknown(alias, operationIndex, jsonPointer);
        }

        if (entry.DeclaredAt >= operationIndex)
        {
            return new ValidationError(
                ValidationError.InvalidAliasCode,
                operationIndex,
                jsonPointer,
                "The alias '$" + alias + "' is declared by operation " + Number(entry.DeclaredAt) + ", which is not before operation " + Number(operationIndex)
                    + "; an operation can only use the aliases of earlier operations.",
                null,
                ["an alias declared by an earlier operation"],
                alias,
                "Move the operation that declares '" + alias + "' before this one.");
        }

        if (entry.Ref is null)
        {
            return new ValidationError(
                ValidationError.InvalidAliasCode,
                operationIndex,
                jsonPointer,
                "The alias '$" + alias + "' is declared by operation " + Number(entry.DeclaredAt) + ", which created or changed no element, so the alias names nothing.",
                null,
                ["an alias of an operation that creates or changes an element"],
                alias,
                "Declare the alias on an operation that creates an element, or address the element by its ref.");
        }

        expanded = entry.Ref.ToString() + text.AsSpan(end).ToString();
        return null;
    }

    private ValidationError Unknown(string alias, int operationIndex, string jsonPointer)
    {
        var closest = new NameSuggestions();
        foreach (string name in _names)
        {
            closest.Offer(name, alias);
        }

        string[] expected = closest.ToArray();
        StringBuilder message = new StringBuilder("The alias '$").Append(alias).Append("' is unknown; no earlier operation of the batch declares it with 'as'.");
        if (expected.Length == 0)
        {
            _ = message.Append(" No operation before this one declares an alias.");
        }
        else
        {
            _ = message.Append(expected.Length == 1 ? " The declared alias is " : " The closest declared aliases are ");
            for (int i = 0; i < expected.Length; i++)
            {
                if (i > 0)
                {
                    _ = message.Append(i == expected.Length - 1 ? " and " : ", ");
                }

                _ = message.Append("'$").Append(expected[i]).Append('\'');
            }

            _ = message.Append('.');
        }

        return new ValidationError(
            ValidationError.InvalidAliasCode,
            operationIndex,
            jsonPointer,
            message.ToString(),
            null,
            expected,
            alias,
            "Declare the alias with 'as' on an earlier operation of the same batch, or address the element by its ref.");
    }

    private static bool IsValidName(ReadOnlySpan<char> name)
    {
        if (name.Length is 0 or > MaxNameLength || !(char.IsAsciiLetter(name[0]) || name[0] == '_'))
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!(char.IsAsciiLetterOrDigit(c) || c is '_' or '-'))
            {
                return false;
            }
        }

        return true;
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private sealed class Entry(int declaredAt)
    {
        public int DeclaredAt { get; } = declaredAt;

        public ElementRef? Ref { get; set; }
    }
}
