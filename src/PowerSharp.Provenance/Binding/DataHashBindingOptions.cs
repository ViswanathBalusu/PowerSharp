// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Binding;

/// <summary>Optional settings of a <see cref="DataHashBinding"/>.</summary>
public sealed class DataHashBindingOptions
{
    /// <summary>Gets the clock for actions without a time, or <see langword="null"/> for <see cref="TimeProvider.System"/>. Pass a fixed provider for reproducible output.</summary>
    public TimeProvider? TimeProvider { get; init; }

    /// <summary>
    /// Gets the caller's time-stamp client, or <see langword="null"/> for none: the signatures then carry no time-stamp and
    /// the library makes no network access. See <see cref="ITimestampClient"/>.
    /// </summary>
    public ITimestampClient? TimestampClient { get; init; }

    /// <summary>Gets the <c>name</c> of the data hash assertion, or <see langword="null"/> for <see cref="DataHashBinding.DefaultName"/>.</summary>
    public string? Name { get; init; }

    /// <summary>
    /// Gets the range that the hash leaves out, or <see langword="null"/> for exactly the manifest store. A format that
    /// wraps the store in headers of its own (such as the JPEG APP11 segments) sets the range that covers the store and
    /// its headers; it must contain the whole reserved manifest range.
    /// </summary>
    public DataHashRange? Exclusion { get; init; }
}
