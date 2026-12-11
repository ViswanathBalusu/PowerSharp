// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// A programmable tag: a name and a value that an application stores on a presentation, a page or a shape
/// (<c>p:tagLst/p:tag@name@val</c>, ECMA-376 Part 1 section 19.6; spec 07 section 4.11, FR-DOM-205, IR-DOM-003, SR-DOM-071).
/// </summary>
/// <remarks>
/// A tag is an immutable value. Inside a <see cref="TagCollection"/> its name is unique, compared ordinally and ignoring case, and is
/// kept in the spelling it was first written in; two tags are equal when their names and values are equal ordinally, so
/// <c>new Tag("A", "1")</c> and <c>new Tag("a", "1")</c> are different values although a collection treats them as one tag.
/// </remarks>
/// <param name="Name">The name; never empty in a tag that a collection holds.</param>
/// <param name="Value">The value; may be empty.</param>
public readonly record struct Tag(string Name, string Value);
