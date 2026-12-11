// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Commands;

namespace PowerSharp.Graphics.Building;

/// <summary>
/// The stack of open scopes of a command stream: which scoped commands (<see cref="Opcode.PushTransform"/>,
/// <see cref="Opcode.PushClip"/>, <see cref="Opcode.PushClipGlyphs"/>, <see cref="Opcode.PushLayer"/>, <see cref="Opcode.BeginTag"/>,
/// <see cref="Opcode.BeginArtifact"/>, <see cref="Opcode.BeginElement"/>) are still waiting for their closing command
/// (FR-DLS-010, FR-DLS-012).
/// </summary>
/// <remarks>
/// <para>
/// The display-list builder uses the stack while it records commands, and <see cref="Validate"/> runs the same rules over a
/// finished command stream, so a decoder rejects an unbalanced stream with the message the builder would have produced.
/// A closing command must match the innermost open scope: <see cref="Opcode.PopClip"/> closes a clip or a glyph clip, every
/// other closing command closes exactly its own kind. Scopes nest freely otherwise; the depth of nesting is limited by the
/// resource limits of the builder (FR-DLS-017), not by this type.
/// </para>
/// <para>Not thread-safe.</para>
/// </remarks>
internal sealed class ScopeStack
{
    private Entry[] _entries = new Entry[8];
    private int _count;

    /// <summary>Gets the number of open scopes.</summary>
    public int Count => _count;

    /// <summary>Gets the innermost open scope.</summary>
    /// <exception cref="InvalidOperationException">No scope is open.</exception>
    public Entry Innermost
    {
        get
        {
            if (_count == 0)
            {
                throw new InvalidOperationException("No scope is open.");
            }

            return _entries[_count - 1];
        }
    }

    /// <summary>Tells whether an opcode opens a scope.</summary>
    /// <param name="opcode">The opcode to test.</param>
    /// <returns><see langword="true"/> for the seven opening opcodes.</returns>
    public static bool IsOpening(Opcode opcode)
    {
        return opcode is Opcode.PushTransform or Opcode.PushClip or Opcode.PushClipGlyphs or Opcode.PushLayer
            or Opcode.BeginTag or Opcode.BeginArtifact or Opcode.BeginElement;
    }

    /// <summary>Tells whether an opcode closes a scope.</summary>
    /// <param name="opcode">The opcode to test.</param>
    /// <returns><see langword="true"/> for the six closing opcodes.</returns>
    public static bool IsClosing(Opcode opcode)
    {
        return opcode is Opcode.PopTransform or Opcode.PopClip or Opcode.PopLayer
            or Opcode.EndTag or Opcode.EndArtifact or Opcode.EndElement;
    }

    /// <summary>Gets the opcode that closes a scope opened by <paramref name="opening"/>.</summary>
    /// <param name="opening">An opening opcode.</param>
    /// <returns>The matching closing opcode.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="opening"/> does not open a scope.</exception>
    public static Opcode ClosingOpcodeOf(Opcode opening)
    {
        return opening switch
        {
            Opcode.PushTransform => Opcode.PopTransform,
            Opcode.PushClip or Opcode.PushClipGlyphs => Opcode.PopClip,
            Opcode.PushLayer => Opcode.PopLayer,
            Opcode.BeginTag => Opcode.EndTag,
            Opcode.BeginArtifact => Opcode.EndArtifact,
            Opcode.BeginElement => Opcode.EndElement,
            _ => throw new ArgumentOutOfRangeException(nameof(opening), opening, "The opcode does not open a scope."),
        };
    }

    /// <summary>
    /// Checks that every scope of a command stream is closed by the matching command in the right order and that none stays
    /// open.
    /// </summary>
    /// <param name="commands">The commands in drawing order.</param>
    /// <param name="error">
    /// When the stream is unbalanced, the message that names the offending command and the scopes involved; otherwise
    /// <see langword="null"/>.
    /// </param>
    /// <returns><see langword="true"/> when the stream is balanced.</returns>
    public static bool Validate(ReadOnlySpan<Command> commands, out string? error)
    {
        var stack = new ScopeStack();
        for (int i = 0; i < commands.Length; i++)
        {
            Opcode opcode = commands[i].Opcode;
            if (IsOpening(opcode))
            {
                stack.Push(opcode, i, default);
            }
            else if (IsClosing(opcode) && !stack.TryPop(opcode, i, out _, out error))
            {
                return false;
            }
        }

        error = stack.Count == 0 ? null : stack.DescribeOpenScopes();
        return stack.Count == 0;
    }

    /// <summary>Opens a scope.</summary>
    /// <param name="opening">The opcode that opens the scope.</param>
    /// <param name="commandIndex">The index of the opening command in the command stream.</param>
    /// <param name="savedTransform">The transform to restore when the scope closes (used by transform scopes).</param>
    /// <param name="dropped">
    /// <see langword="true"/> when the builder dropped the opening command (FR-DLS-018), so the closing command is dropped too;
    /// <paramref name="commandIndex"/> is then the index the opening command would have had.
    /// </param>
    public void Push(Opcode opening, int commandIndex, Matrix3x2 savedTransform, bool dropped = false)
    {
        if (_count == _entries.Length)
        {
            Array.Resize(ref _entries, _count * 2);
        }

        _entries[_count++] = new Entry(opening, commandIndex, savedTransform, dropped);
    }

    /// <summary>Closes the innermost scope if <paramref name="closing"/> matches it.</summary>
    /// <param name="closing">The closing opcode that was recorded.</param>
    /// <param name="commandIndex">The index of the closing command in the command stream.</param>
    /// <param name="closed">The scope that was closed; <see langword="default"/> when the call fails.</param>
    /// <param name="error">The message that names both scopes when the call fails; otherwise <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the innermost scope was closed; <see langword="false"/> and the stack unchanged when not.</returns>
    public bool TryPop(Opcode closing, int commandIndex, out Entry closed, out string? error)
    {
        if (_count == 0)
        {
            closed = default;
            error = string.Create(CultureInfo.InvariantCulture, $"{closing} at command {commandIndex} has no open scope to close.");
            return false;
        }

        Entry innermost = _entries[_count - 1];
        if (ClosingOpcodeOf(innermost.Opening) != closing)
        {
            closed = default;
            error = string.Create(
                CultureInfo.InvariantCulture,
                $"{closing} at command {commandIndex} does not match the innermost open scope {innermost.Opening} (command {innermost.CommandIndex}), which {ClosingOpcodeOf(innermost.Opening)} closes.");
            return false;
        }

        _count--;
        closed = innermost;
        error = null;
        return true;
    }

    /// <summary>Lists the open scopes, innermost first, for the message of an unbalanced stream.</summary>
    /// <returns>For example <c>2 scopes are still open, innermost first: PushLayer (command 7), PushTransform (command 2).</c></returns>
    public string DescribeOpenScopes()
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"{_count} {(_count == 1 ? "scope is" : "scopes are")} still open, innermost first: ");
        for (int i = _count - 1; i >= 0; i--)
        {
            if (i != _count - 1)
            {
                text.Append(", ");
            }

            text.Append(CultureInfo.InvariantCulture, $"{_entries[i].Opening} (command {_entries[i].CommandIndex})");
        }

        text.Append('.');
        return text.ToString();
    }

    /// <summary>Removes every open scope.</summary>
    public void Clear()
    {
        _count = 0;
    }

    /// <summary>Gets the open scope at a position, counted from the outermost scope.</summary>
    /// <param name="index">The zero-based position, outermost first.</param>
    /// <returns>The scope entry.</returns>
    public Entry this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _count);
            return _entries[index];
        }
    }

    /// <summary>One open scope.</summary>
    /// <param name="Opening">The opcode that opened the scope.</param>
    /// <param name="CommandIndex">The index of the opening command.</param>
    /// <param name="SavedTransform">The current transform before the scope opened; meaningful for transform scopes.</param>
    /// <param name="Dropped">Whether the builder dropped the opening command, and so drops the closing command (FR-DLS-018).</param>
    internal readonly record struct Entry(Opcode Opening, int CommandIndex, Matrix3x2 SavedTransform, bool Dropped = false);
}
