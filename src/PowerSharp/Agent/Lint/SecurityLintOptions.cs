// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Security;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>What the lint rules on protection and sensitivity labels ask for (spec 32 section 12.3, FR-SEC-305).</summary>
public sealed record SecurityLintOptions : OptionsBase
{
    /// <summary>Gets the fewest iterations of the key derivation that PSL3201 accepts. The default is 100,000.</summary>
    public int MinSpinCount { get; init; } = EncryptionStrength.MinSpinCount;

    /// <summary>Gets the site (tenant) that every deck needs a label of, or <see langword="null"/>, the default, which turns PSL3203 off.</summary>
    public Guid? RequiredLabelSiteId { get; init; }

    /// <summary>Gets the label that PSL3203 suggests to set, or <see langword="null"/>, the default, for no suggestion.</summary>
    public Guid? DefaultLabelId { get; init; }

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><see cref="MinSpinCount"/> is below 1, or a GUID is empty.</exception>
    public override void Validate()
    {
        RequireAtLeast(MinSpinCount, 1, nameof(MinSpinCount));
        if (RequiredLabelSiteId == Guid.Empty)
        {
            ThrowInvalid(nameof(RequiredLabelSiteId), "The site must not be the empty GUID.");
        }

        if (DefaultLabelId == Guid.Empty)
        {
            ThrowInvalid(nameof(DefaultLabelId), "The label must not be the empty GUID.");
        }
    }
}
