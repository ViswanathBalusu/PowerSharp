// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// A request to apply a batch of operations: the JSON envelope of spec 38 section 6.2 (FR-AIX-133) after <see cref="RequestReader"/> has
/// read it strictly. The envelope members <c>ifMatchVersion</c>, <c>atomic</c>, <c>dryRun</c>, <c>returnDiff</c> and <c>lint</c> become
/// <see cref="Options"/>, and <c>ops</c> becomes <see cref="Operations"/>.
/// </summary>
/// <remarks>
/// The envelope in JSON, with every optional member at its default:
/// <code>
/// {
///   "ifMatchVersion": null, "atomic": true, "dryRun": false, "returnDiff": true, "lint": true,
///   "ops": [ { "op": "setText", "target": "slide:257/shape:4", "text": "Q3 results" } ]
/// }
/// </code>
/// </remarks>
public sealed class ApplyRequest
{
    private readonly DeckOperation[] _operations;

    /// <summary>Creates a request.</summary>
    /// <param name="operations">The operations, in batch order; the list is copied.</param>
    /// <param name="options">The options, or <see langword="null"/> for <see cref="ApplyOptions.Default"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="operations"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="operations"/> holds <see langword="null"/>.</exception>
    public ApplyRequest(IReadOnlyList<DeckOperation> operations, ApplyOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(operations);
        _operations = new DeckOperation[operations.Count];
        for (int i = 0; i < _operations.Length; i++)
        {
            _operations[i] = operations[i] ?? throw new ArgumentException("Operation " + i.ToString(CultureInfo.InvariantCulture) + " is null.", nameof(operations));
        }

        Operations = _operations.AsReadOnly();
        Options = options ?? ApplyOptions.Default;
    }

    /// <summary>Gets the operations, in batch order (the <c>ops</c> member).</summary>
    public IReadOnlyList<DeckOperation> Operations { get; }

    /// <summary>Gets the options (the other envelope members).</summary>
    public ApplyOptions Options { get; }
}

/// <summary>
/// The limits that <see cref="RequestReader"/> checks before it reads any operation (spec 38 FR-AIX-138): a request with more bytes or more
/// operations is rejected with <c>PSA3808</c>.
/// </summary>
public sealed record RequestLimits
{
    /// <summary>The default of <see cref="MaxOperations"/>: 1,000 operations.</summary>
    public const int DefaultMaxOperations = 1_000;

    /// <summary>The default of <see cref="MaxRequestBytes"/>: 16 MiB.</summary>
    public const long DefaultMaxRequestBytes = 16L * 1024 * 1024;

    private readonly int _maxOperations = DefaultMaxOperations;
    private readonly long _maxRequestBytes = DefaultMaxRequestBytes;

    /// <summary>Gets the default limits.</summary>
    public static RequestLimits Default { get; } = new();

    /// <summary>Gets the most operations a request may have in <c>ops</c>; at least 1, default 1,000.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public int MaxOperations
    {
        get => _maxOperations;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            _maxOperations = value;
        }
    }

    /// <summary>Gets the most bytes of UTF-8 JSON a request may have; at least 1, default 16 MiB (16,777,216).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is less than 1.</exception>
    public long MaxRequestBytes
    {
        get => _maxRequestBytes;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1L);
            _maxRequestBytes = value;
        }
    }
}
