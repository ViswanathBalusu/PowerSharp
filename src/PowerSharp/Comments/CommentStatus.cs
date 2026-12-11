// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp;

/// <summary>
/// The state of a modern threaded comment (<c>p188:cm@status</c>, <c>p188:reply@status</c>, spec 07 section 3.4, FR-DOM-166,
/// SR-DOM-053). Legacy comments have no status.
/// </summary>
public enum CommentStatus
{
    /// <summary>The comment is open (<c>active</c>); the default and the value of a comment that stores no status.</summary>
    Active = 0,

    /// <summary>The thread was resolved (<c>resolved</c>).</summary>
    Resolved = 1,

    /// <summary>The thread was closed (<c>closed</c>).</summary>
    Closed = 2,
}
