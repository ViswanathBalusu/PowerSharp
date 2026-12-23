// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text.Json;

namespace PowerSharp.AgentInterface.Views;

/// <summary>What a <see cref="DeckViewField"/> holds (spec 38 sections 5.1 and 5.4).</summary>
public enum DeckViewFieldKind
{
    /// <summary>
    /// Library data: tokens of a fixed vocabulary, numbers, Booleans, refs, and arrays and objects of them. A value field never holds
    /// document text, so a <see cref="DeckViewValueKind.Text"/> value anywhere in it is rejected.
    /// </summary>
    Value = 0,

    /// <summary>
    /// Data that may hold document text (titles, paragraphs, notes, alt text, cells, names, link targets): untrusted content that
    /// representations keep in data fields and that the prompt text wraps in delimiters (AI8, FR-AIX-014).
    /// </summary>
    DocumentText = 1,

    /// <summary>One child node, described by the contributors registered for its type.</summary>
    Node = 2,

    /// <summary>An array of child nodes in the order they were added, each described by the contributors registered for its type.</summary>
    Nodes = 3,
}

/// <summary>
/// A field that an <see cref="IDeckViewContributor"/> adds to the nodes it describes: a static name, the detail level from which it
/// appears and what it holds (spec 38 section 5.1, FR-AIX-110).
/// </summary>
/// <remarks>
/// <para>
/// A contributor declares its fields once, usually as <see langword="static"/> <see langword="readonly"/> fields, and lists them in
/// <see cref="IDeckViewContributor.Fields"/>; registration fixes the set before any document is read, so field names never come from
/// document content (spec 38 section 5.4). The builder accepts only the declared instances, compared by reference.
/// </para>
/// <para>
/// A name is a camelCase ASCII identifier of at most <see cref="MaxNameLength"/> characters: a lowercase letter followed by letters and
/// digits. <c>ref</c>, which every node writes first, and <c>truncated</c>, which marks a node cut by a token budget (spec 38 section 5.3),
/// are reserved.
/// </para>
/// </remarks>
public sealed class DeckViewField
{
    /// <summary>The longest field or member name, in characters.</summary>
    public const int MaxNameLength = 64;

    /// <summary>Creates a field.</summary>
    /// <param name="name">The JSON name: a camelCase ASCII identifier that is not <c>ref</c> or <c>truncated</c>.</param>
    /// <param name="level">The lowest detail level whose views contain the field.</param>
    /// <param name="kind">What the field holds.</param>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="name"/> is not a camelCase identifier, is too long or is reserved.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="level"/> or <paramref name="kind"/> is not a defined value.</exception>
    public DeckViewField(string name, DetailLevel level, DeckViewFieldKind kind = DeckViewFieldKind.Value)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (!IsValidName(name))
        {
            throw new ArgumentException(
                "A DeckView field name is a camelCase ASCII identifier of 1 to 64 characters, such as \"altText\"; found \""
                    + Sanitize(name) + "\".",
                nameof(name));
        }

        if (IsReserved(name))
        {
            throw new ArgumentException("The field name \"" + name + "\" is reserved: every node writes \"ref\", and \"truncated\" marks budget cuts.", nameof(name));
        }

        if (level is < DetailLevel.Outline or > DetailLevel.Full)
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "The value is not a defined detail level.");
        }

        if (kind is < DeckViewFieldKind.Value or > DeckViewFieldKind.Nodes)
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The value is not a defined field kind.");
        }

        Name = name;
        Level = level;
        Kind = kind;
        EncodedName = JsonEncodedText.Encode(name);
    }

    /// <summary>Gets the JSON name of the field.</summary>
    public string Name { get; }

    /// <summary>Gets the lowest detail level whose views contain the field.</summary>
    public DetailLevel Level { get; }

    /// <summary>Gets what the field holds.</summary>
    public DeckViewFieldKind Kind { get; }

    /// <summary>Gets a value indicating whether the field holds child nodes (<see cref="DeckViewFieldKind.Node"/> or <see cref="DeckViewFieldKind.Nodes"/>).</summary>
    public bool HoldsNodes => Kind is DeckViewFieldKind.Node or DeckViewFieldKind.Nodes;

    /// <summary>Gets the name, encoded once for the JSON writer.</summary>
    // The mark of a node that a token budget cut; its name is reserved, so only the library can write it.
    internal static DeckViewField Truncated { get; } = new();

    private DeckViewField()
    {
        Name = "truncated";
        Level = DetailLevel.Outline;
        Kind = DeckViewFieldKind.Value;
        EncodedName = JsonEncodedText.Encode(Name);
    }

    internal JsonEncodedText EncodedName { get; }

    /// <summary>Returns the name of the field.</summary>
    /// <returns>The name.</returns>
    public override string ToString()
    {
        return Name;
    }

    /// <summary>Tells whether a string is a valid field or object member name: a camelCase ASCII identifier of 1 to 64 characters.</summary>
    /// <param name="name">The candidate.</param>
    /// <returns><see langword="true"/> when the name is valid.</returns>
    internal static bool IsValidName(string name)
    {
        if (name.Length is 0 or > MaxNameLength || name[0] is < 'a' or > 'z')
        {
            return false;
        }

        foreach (char c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Tells whether a node field name is reserved for the framework.</summary>
    /// <param name="name">The name.</param>
    /// <returns><see langword="true"/> for <c>ref</c> and <c>truncated</c>.</returns>
    internal static bool IsReserved(string name)
    {
        return name is "ref" or "truncated";
    }

    /// <summary>Shortens and cleans a rejected name for an exception message.</summary>
    /// <param name="name">The rejected name.</param>
    /// <returns>At most 64 characters with control characters replaced.</returns>
    internal static string Sanitize(string name)
    {
        return PowerSharp.Primitives.Diagnostics.MessageText.Sanitize(name.Length > MaxNameLength ? name[..MaxNameLength] : name);
    }
}
