// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Animation;

/// <summary>
/// What the command of a command behavior is (<c>p:cmd@type</c>, <c>ST_TLCommandType</c>, spec 20 section 3.5, FR-ANI-072,
/// SR-ANI-069).
/// </summary>
public enum CommandKind
{
    /// <summary>The command raises an event (<c>evt</c>).</summary>
    Event,

    /// <summary>The command calls a function of the target, such as a media command (<c>call</c>); see <see cref="MediaCommand"/>.</summary>
    Call,

    /// <summary>The command is the index of an OLE verb of the target (<c>verb</c>); see <see cref="CommandBehavior.VerbIndex"/>.</summary>
    Verb,

    /// <summary>A token that the schema does not define; <see cref="CommandBehavior.KindToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>The token table of the enumeration of the command behavior (SR-ANI-069).</summary>
internal static class CommandTokens
{
    /// <summary>The tokens of <see cref="CommandKind"/> (<c>ST_TLCommandType</c>).</summary>
    internal static readonly TimingTokenTable<CommandKind> Kinds =
        new(["evt", "call", "verb"]);
}

/// <summary>
/// A behavior that issues a command to its target when it begins (<c>p:cmd</c>, spec 20 section 3.5, FR-ANI-072, SR-ANI-069): a media
/// command such as <c>play</c>, an OLE verb or an event.
/// </summary>
/// <remarks>
/// <para>
/// A command is data. PowerSharp does not execute it, play the media, run the OLE verb or resolve anything it refers to; the engine only
/// reports it as a timeline event (FR-ANI-420, FR-ANI-810).
/// </para>
/// <para>
/// The attributes are declared values (spec 01 section 6.2): <see langword="null"/> means that the attribute is absent and is not
/// written. A command that has no <c>dur</c> lasts 0 (spec 20 section 6.1). <see cref="Kind"/> ends with <c>Unknown</c>, for a token
/// that the schema does not define; the token itself is available from <see cref="KindToken"/>. An unknown value only comes from a
/// file: assigning <c>Unknown</c> throws, except when it is already the value.
/// </para>
/// </remarks>
public sealed class CommandBehavior : BehaviorNode
{
    private TimingEnumSlot<CommandKind>? _kind;
    private string? _command;

    /// <summary>Initializes a detached command behavior without declared attributes.</summary>
    public CommandBehavior()
    {
    }

    /// <summary>
    /// Gets or sets what the command is (<c>type</c>), or <see langword="null"/> when the attribute is absent. A token that the schema
    /// does not define is <see cref="CommandKind.Unknown"/> and <see cref="KindToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="CommandKind"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="CommandKind.Unknown"/> and the behavior does not have an unknown value.</exception>
    public CommandKind? Kind
    {
        get => _kind?.Value;
        set => SetEnum(ref _kind, CommandTokens.Kinds, value);
    }

    /// <summary>Gets the <c>type</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? KindToken => TokenOf(_kind, CommandTokens.Kinds);

    /// <summary>
    /// Gets or sets the command text (<c>cmd</c>), kept as the file has it, or <see langword="null"/> when the attribute is absent. For
    /// a call it is a media command (<see cref="TryGetMediaCommand"/>) and for a verb the index of the OLE verb
    /// (<see cref="VerbIndex"/>).
    /// </summary>
    public string? Command
    {
        get => _command;
        set => ModelProperty.Set(this, ref _command, value);
    }

    /// <summary>
    /// Gets the index of the OLE verb that a command of kind <see cref="CommandKind.Verb"/> names (FR-ANI-072), or
    /// <see langword="null"/> when the command is no verb or its text is not a non-negative whole number in decimal digits.
    /// </summary>
    public int? VerbIndex
    {
        get
        {
            if (_kind is { Value: CommandKind.Verb } && _command is { Length: > 0 } text && IsDigits(text)
                && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            {
                return index;
            }

            return null;
        }
    }

    /// <inheritdoc/>
    internal override TimeValue? DefaultDuration => TimeValue.Zero;

    /// <summary>Reads the command text as a media command.</summary>
    /// <param name="command">The media command, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the kind is <see cref="CommandKind.Call"/> and the text is a media command (FR-ANI-072).</returns>
    public bool TryGetMediaCommand(out MediaCommand command)
    {
        if (_kind is { Value: CommandKind.Call })
        {
            return MediaCommand.TryParse(_command, out command);
        }

        command = default;
        return false;
    }

    /// <summary>Sets the kind from the <c>type</c> attribute of a file; any token that is not in the schema is kept as <see cref="CommandKind.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetKindFromToken(string token)
    {
        SetEnumFromToken(ref _kind, CommandTokens.Kinds, token);
    }

    private static bool IsDigits(string text)
    {
        foreach (char c in text)
        {
            if (!char.IsAsciiDigit(c))
            {
                return false;
            }
        }

        return true;
    }
}
