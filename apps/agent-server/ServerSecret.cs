// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.AgentServer;

/// <summary>A secret of the configuration. Neither a log nor an exception that names the options shows it (FR-AGT-361).</summary>
internal sealed class ServerSecret(string value)
{
    /// <summary>Gives the secret to the one place that needs it.</summary>
    internal string Reveal()
    {
        return value;
    }

    /// <summary>Says that there is a secret, and not which.</summary>
    /// <returns>The same text for each.</returns>
    public override string ToString()
    {
        return "(secret)";
    }
}
