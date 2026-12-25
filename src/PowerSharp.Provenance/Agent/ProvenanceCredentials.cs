// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using PowerSharp.Provenance.Signing;

namespace PowerSharp.Provenance.Agent;

/// <summary>
/// The signers that a host offers to agents, each under a handle (spec 40 FR-ENH-160, FR-ENH-403, T40.23.05). An agent names the handle and never sees a certificate or a key, and nothing
/// writes a signer into a file, a log or a result.
/// </summary>
public sealed class ProvenanceCredentials
{
    /// <summary>The longest handle in characters.</summary>
    public const int MaxHandleLength = 100;

    private readonly Dictionary<string, IProvenanceSigner> _signers;

    /// <summary>Initializes the set.</summary>
    /// <param name="signers">The signers by handle, such as <c>press-office</c>. Handles are 1 to 100 letters, digits, dots, hyphens or underscores with a letter or digit first, because agents and errors quote them.</param>
    /// <exception cref="ArgumentNullException"><paramref name="signers"/> or a signer is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A handle has other characters or is there twice.</exception>
    public ProvenanceCredentials(IEnumerable<KeyValuePair<string, IProvenanceSigner>> signers)
    {
        ArgumentNullException.ThrowIfNull(signers);
        _signers = new Dictionary<string, IProvenanceSigner>(StringComparer.Ordinal);
        foreach ((string handle, IProvenanceSigner signer) in signers)
        {
            ArgumentNullException.ThrowIfNull(signer, nameof(signers));
            if (string.IsNullOrEmpty(handle) || handle.Length > MaxHandleLength || !char.IsAsciiLetterOrDigit(handle[0]) || !handle.All(static c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_'))
            {
                throw new ArgumentException("A handle has 1 to 100 ASCII letters, digits, dots, hyphens and underscores, and a letter or digit first.", nameof(signers));
            }

            if (!_signers.TryAdd(handle, signer))
            {
                throw new ArgumentException("The handle '" + handle + "' is there twice.", nameof(signers));
            }
        }

        Handles = [.. _signers.Keys.Order(StringComparer.Ordinal)];
    }

    /// <summary>Gets a set without signers.</summary>
    public static ProvenanceCredentials None { get; } = new([]);

    /// <summary>Gets the handles, sorted.</summary>
    public IReadOnlyList<string> Handles { get; }

    /// <summary>Gives the handles alone.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Join(", ", Handles);
    }

    internal bool TryGet(string handle, [NotNullWhen(true)] out IProvenanceSigner? signer)
    {
        return _signers.TryGetValue(handle, out signer);
    }
}
