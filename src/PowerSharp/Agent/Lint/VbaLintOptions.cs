// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Vba.Risk;

namespace PowerSharp.AgentInterface.Lint;

/// <summary>What the lint rules on macros ask for (spec 33 section 12.3, FR-VBA-204).</summary>
public sealed record VbaLintOptions : OptionsBase
{
    /// <summary>Gets the lowest severity at which PSL3302 counts something that a macro can do, such as starting a program. The default is <see cref="MacroSeverity.Medium"/>, as in the risk report.</summary>
    public MacroSeverity MinCapabilitySeverity { get; init; } = MacroRiskSummary.CapabilityMinimumSeverity;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException"><see cref="MinCapabilitySeverity"/> is not defined.</exception>
    public override void Validate()
    {
        if (!Enum.IsDefined(MinCapabilitySeverity))
        {
            ThrowInvalid(nameof(MinCapabilitySeverity), "The severity is not defined.");
        }
    }
}
