// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Smoke.Scenarios;

/// <summary>One named step of the smoke scenario (FR-PLT-060).</summary>
public sealed class SmokeStep
{
    private readonly Action<ISmokeHost> _run;

    /// <summary>Initializes a new instance of the <see cref="SmokeStep" /> class.</summary>
    /// <param name="name">
    /// The step name as printed in <c>SMOKE &lt;step&gt; PASS &lt;ms&gt;</c>: one token of ASCII letters, digits, '.', '-' and '_',
    /// and not <c>DONE</c>, so that every host's CI job can parse the line (TR-PLT-006).
    /// </param>
    /// <param name="run">The step. It throws when a check fails.</param>
    /// <exception cref="ArgumentException"><paramref name="name" /> is not a valid step name.</exception>
    public SmokeStep(string name, Action<ISmokeHost> run)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(run);
        if (!IsValidName(name))
        {
            throw new ArgumentException("A step name is one token of ASCII letters, digits, '.', '-' and '_' and is not 'DONE'.", nameof(name));
        }

        Name = name;
        _run = run;
    }

    /// <summary>Gets the step name.</summary>
    public string Name { get; }

    /// <summary>Returns whether <paramref name="name" /> can be used as a step name.</summary>
    /// <param name="name">The candidate name.</param>
    /// <returns><see langword="true" /> when the name is a single parseable token other than <c>DONE</c>.</returns>
    public static bool IsValidName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (name.Length == 0 || string.Equals(name, "DONE", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (char c in name)
        {
            bool allowed = c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '-' or '_';
            if (!allowed)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Runs the step.</summary>
    /// <param name="host">The host the scenario runs on.</param>
    public void Run(ISmokeHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        _run(host);
    }
}
