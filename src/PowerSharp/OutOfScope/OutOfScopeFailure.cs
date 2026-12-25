// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.OutOfScope;

/// <summary>The exception that API callers get when they request an out-of-scope item (the <c>behaviour.exception</c> member of the register).</summary>
internal enum OutOfScopeFailure
{
    /// <summary>The item has no exception: it is not present at all.</summary>
    None,

    /// <summary><c>UnsupportedFormatException</c>.</summary>
    UnsupportedFormat,

    /// <summary><c>FeatureNotSupportedException</c>.</summary>
    FeatureNotSupported,
}
