// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// A group of the titles of parts of a presentation: the name of the group and how many of the titles in
/// <see cref="ExtendedProperties.TitlesOfParts"/> belong to it, for example "Slide Titles" and 12 (<c>HeadingPairs</c> of the
/// extended properties, ECMA-376 Part 1 section 22.2, spec 07 FR-DOM-181, SR-DOM-063).
/// </summary>
/// <param name="Name">The name of the group (<c>vt:lpstr</c>).</param>
/// <param name="Count">The number of titles in the group (<c>vt:i4</c>).</param>
public readonly record struct HeadingPair(string Name, int Count);
