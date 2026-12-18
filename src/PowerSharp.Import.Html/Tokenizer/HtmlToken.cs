// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Import.Html;

/// <summary>The kinds of tokens that <see cref="HtmlTokenizer"/> emits (WHATWG HTML 13.2.5).</summary>
internal enum HtmlTokenKind
{
    /// <summary>A run of character tokens: <see cref="HtmlToken.Data"/> holds the characters of consecutive character tokens, coalesced.</summary>
    Character = 0,

    /// <summary>A start tag: <see cref="HtmlToken.Name"/>, <see cref="HtmlToken.Attributes"/> and <see cref="HtmlToken.SelfClosing"/>.</summary>
    StartTag = 1,

    /// <summary>An end tag: <see cref="HtmlToken.Name"/> and <see cref="HtmlToken.SelfClosing"/>; the attributes of an end tag are a parse error and are dropped.</summary>
    EndTag = 2,

    /// <summary>A comment, including a bogus comment: <see cref="HtmlToken.Data"/>.</summary>
    Comment = 3,

    /// <summary>
    /// A DOCTYPE: <see cref="HtmlToken.Name"/>, <see cref="HtmlToken.PublicIdentifier"/>, <see cref="HtmlToken.SystemIdentifier"/> and
    /// <see cref="HtmlToken.ForceQuirks"/>. The importer discards it (spec 31 FR-IMP-342).
    /// </summary>
    Doctype = 4,

    /// <summary>A processing instruction: the target in <see cref="HtmlToken.Name"/> and the data in <see cref="HtmlToken.Data"/>.</summary>
    ProcessingInstruction = 5,

    /// <summary>The end of the input. Every later call of <see cref="HtmlTokenizer.Next"/> returns it again.</summary>
    EndOfFile = 6,
}

/// <summary>One attribute of a start tag: its name, ASCII-lowercased, and its value with character references resolved.</summary>
/// <param name="Name">The name.</param>
/// <param name="Value">The value; the empty string for an attribute without a value.</param>
internal readonly record struct HtmlAttribute(string Name, string Value);

/// <summary>A token of the HTML tokenizer (WHATWG HTML 13.2.5). Tokens are immutable.</summary>
internal sealed class HtmlToken
{
    /// <summary>The token that ends every input.</summary>
    internal static readonly HtmlToken EndOfFile = new(HtmlTokenKind.EndOfFile, null, string.Empty, [], false, null, null, false);

    private HtmlToken(
        HtmlTokenKind kind,
        string? name,
        string data,
        HtmlAttribute[] attributes,
        bool selfClosing,
        string? publicIdentifier,
        string? systemIdentifier,
        bool forceQuirks)
    {
        Kind = kind;
        Name = name;
        Data = data;
        Attributes = attributes;
        SelfClosing = selfClosing;
        PublicIdentifier = publicIdentifier;
        SystemIdentifier = systemIdentifier;
        ForceQuirks = forceQuirks;
    }

    /// <summary>Gets the kind of the token.</summary>
    public HtmlTokenKind Kind { get; }

    /// <summary>
    /// Gets the tag name (ASCII-lowercased) of a start or end tag, the name of a DOCTYPE (lowercased; <see langword="null"/> when it is missing) or the target
    /// of a processing instruction; <see langword="null"/> for the other kinds.
    /// </summary>
    public string? Name { get; }

    /// <summary>Gets the characters of a character token, the data of a comment or of a processing instruction; empty for the other kinds.</summary>
    public string Data { get; }

    /// <summary>Gets the attributes of a start tag in source order, without duplicates (the first one wins) and at most <c>MaxAttributesPerElement</c>; empty for the other kinds.</summary>
    public IReadOnlyList<HtmlAttribute> Attributes { get; }

    /// <summary>Gets a value indicating whether a start or end tag ended with <c>/&gt;</c>.</summary>
    public bool SelfClosing { get; }

    /// <summary>Gets the public identifier of a DOCTYPE, or <see langword="null"/> when it is missing (which differs from empty).</summary>
    public string? PublicIdentifier { get; }

    /// <summary>Gets the system identifier of a DOCTYPE, or <see langword="null"/> when it is missing (which differs from empty).</summary>
    public string? SystemIdentifier { get; }

    /// <summary>Gets a value indicating whether the force-quirks flag of a DOCTYPE is on.</summary>
    public bool ForceQuirks { get; }

    /// <summary>Gets the value of an attribute of a start tag.</summary>
    /// <param name="name">The lowercase name.</param>
    /// <returns>The value, or <see langword="null"/> when the tag has no such attribute.</returns>
    public string? GetAttribute(string name)
    {
        foreach (HtmlAttribute attribute in Attributes)
        {
            if (string.Equals(attribute.Name, name, StringComparison.Ordinal))
            {
                return attribute.Value;
            }
        }

        return null;
    }

    /// <inheritdoc />
    public override string ToString()
    {
        return Kind switch
        {
            HtmlTokenKind.StartTag => "<" + Name + (SelfClosing ? "/>" : ">"),
            HtmlTokenKind.EndTag => "</" + Name + ">",
            HtmlTokenKind.Comment => "<!--" + Data + "-->",
            HtmlTokenKind.Doctype => "<!DOCTYPE " + Name + ">",
            HtmlTokenKind.ProcessingInstruction => "<?" + Name + " " + Data + ">",
            HtmlTokenKind.EndOfFile => "EOF",
            _ => Data,
        };
    }

    internal static HtmlToken Characters(string data)
    {
        return new HtmlToken(HtmlTokenKind.Character, null, data, [], false, null, null, false);
    }

    internal static HtmlToken StartTag(string name, HtmlAttribute[] attributes, bool selfClosing)
    {
        return new HtmlToken(HtmlTokenKind.StartTag, name, string.Empty, attributes, selfClosing, null, null, false);
    }

    internal static HtmlToken EndTag(string name, bool selfClosing)
    {
        return new HtmlToken(HtmlTokenKind.EndTag, name, string.Empty, [], selfClosing, null, null, false);
    }

    internal static HtmlToken Comment(string data)
    {
        return new HtmlToken(HtmlTokenKind.Comment, null, data, [], false, null, null, false);
    }

    internal static HtmlToken Doctype(string? name, string? publicIdentifier, string? systemIdentifier, bool forceQuirks)
    {
        return new HtmlToken(HtmlTokenKind.Doctype, name, string.Empty, [], false, publicIdentifier, systemIdentifier, forceQuirks);
    }

    internal static HtmlToken ProcessingInstruction(string target, string data)
    {
        return new HtmlToken(HtmlTokenKind.ProcessingInstruction, target, data, [], false, null, null, false);
    }
}
