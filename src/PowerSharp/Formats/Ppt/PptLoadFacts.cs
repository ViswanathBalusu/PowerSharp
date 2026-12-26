// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Formats.Ppt;

/// <summary>What the reader of a binary file found out besides the content, for the view of the presentation (spec 22 section 12.1, FR-PPT-500).</summary>
/// <param name="UserEdits">The number of saves that the file holds: the first one and every incremental one after it.</param>
/// <param name="RoundTrip">What was read from the records that newer versions of PowerPoint add.</param>
/// <param name="Approximated">The feature keys that the load approximated, by slide or shape.</param>
internal sealed record PptLoadFacts(int UserEdits, PptRoundTripUse RoundTrip, IReadOnlyDictionary<ModelNode, ImmutableArray<string>> Approximated);

/// <summary>How many objects of the model came from the round-trip records of a binary file instead of its binary records.</summary>
internal sealed class PptRoundTripUse
{
    /// <summary>Gets or sets the number of themes.</summary>
    internal int Themes { get; set; }

    /// <summary>Gets or sets the number of layouts.</summary>
    internal int Layouts { get; set; }

    /// <summary>Gets or sets the number of masters with their text styles.</summary>
    internal int TextStyles { get; set; }

    /// <summary>Gets or sets the number of pages with their timing.</summary>
    internal int Timings { get; set; }

    /// <summary>Gets or sets the number of shapes.</summary>
    internal int Shapes { get; set; }
}
