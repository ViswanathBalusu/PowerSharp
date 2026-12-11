// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Primitives.Progress;

/// <summary>
/// What <see cref="ProgressInfo.Completed"/> and <see cref="ProgressInfo.Total"/> count (spec 05 section 3.4, FR-DIA-210).
/// </summary>
public enum ProgressUnit
{
    /// <summary>Bytes read, written or processed.</summary>
    Bytes,

    /// <summary>Package parts, streams or entries.</summary>
    Parts,

    /// <summary>Slides.</summary>
    Slides,

    /// <summary>Rendered or exported pages.</summary>
    Pages,

    /// <summary>Operations of an apply batch.</summary>
    Operations,

    /// <summary>Items of another kind, for example fonts, images or resources.</summary>
    Items,
}
