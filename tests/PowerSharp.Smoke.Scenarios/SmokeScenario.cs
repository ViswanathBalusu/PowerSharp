// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using PowerSharp.Smoke.Scenarios.Steps;

namespace PowerSharp.Smoke.Scenarios;

/// <summary>
/// An ordered list of named steps that runs against an <see cref="ISmokeHost" /> and prints one machine-readable
/// line per step: <c>SMOKE &lt;step&gt; PASS &lt;ms&gt;</c> or <c>SMOKE &lt;step&gt; FAIL &lt;reason&gt;</c>, then
/// <c>SMOKE DONE PASS</c> or <c>SMOKE DONE FAIL</c> (FR-PLT-060, TR-PLT-006). Steps run in order and the run stops at the
/// first failed step, because later steps build on earlier ones (load, edit, save, reload, render, export).
/// </summary>
public sealed class SmokeScenario
{
    private readonly SmokeStep[] _steps;

    /// <summary>Initializes a new instance of the <see cref="SmokeScenario" /> class.</summary>
    /// <param name="steps">The steps in run order. Step names must be unique.</param>
    /// <exception cref="ArgumentException">Two steps share a name.</exception>
    public SmokeScenario(IEnumerable<SmokeStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        _steps = [.. steps];
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (SmokeStep step in _steps)
        {
            if (!names.Add(step.Name))
            {
                throw new ArgumentException($"Duplicate smoke step '{step.Name}'.", nameof(steps));
            }
        }
    }

    /// <summary>Gets the steps in run order.</summary>
    public IReadOnlyList<SmokeStep> Steps => _steps;

    /// <summary>Creates the scenario of the current milestone: the <c>assemblies</c>, <c>create</c>, <c>units</c>, <c>operations</c>, <c>pptx</c>, <c>imaging</c>, <c>load</c>, <c>edit</c>, <c>save</c>, <c>reload</c>, <c>render</c>, <c>pdf</c> and <c>parallel</c> steps; later steps are appended here.</summary>
    /// <returns>The default scenario.</returns>
    public static SmokeScenario CreateDefault()
    {
        var deck = new DocumentState();
        return new SmokeScenario(
        [
            AssembliesStep.Create(), .. CoreSteps.CreateAll(), OperationSteps.Create(), PptxSteps.Create(), ImagingStep.Create(), .. DocumentSteps.CreateAll(deck), RenderSteps.Create(deck),
            PdfSteps.Create(deck), ParallelStep.Create(),
        ]);
    }

    /// <summary>Runs the steps and writes the result lines to <paramref name="host" />.</summary>
    /// <param name="host">The host to write to.</param>
    /// <returns><see langword="true" /> when every step passed.</returns>
    public bool Run(ISmokeHost host)
    {
        ArgumentNullException.ThrowIfNull(host);
        foreach (SmokeStep step in _steps)
        {
            long start = Stopwatch.GetTimestamp();
            try
            {
                step.Run(host);
            }
#pragma warning disable CA1031 // A smoke step reports every failure as a FAIL line; nothing may escape the runner.
            catch (Exception exception)
#pragma warning restore CA1031
            {
                host.WriteLine(FormatFail(step.Name, exception));
                host.WriteLine("SMOKE DONE FAIL");
                return false;
            }

            long milliseconds = (long)Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            host.WriteLine(string.Create(CultureInfo.InvariantCulture, $"SMOKE {step.Name} PASS {milliseconds}"));
        }

        host.WriteLine("SMOKE DONE PASS");
        return true;
    }

    private static string FormatFail(string stepName, Exception exception)
    {
        string reason = exception is SmokeFailureException
            ? exception.Message
            : $"{exception.GetType().Name}: {exception.Message}";
        StringBuilder line = new("SMOKE ");
        line.Append(stepName).Append(" FAIL ");
        bool pendingSpace = false;
        foreach (char c in reason)
        {
            // One line only: every run of whitespace or control characters becomes a single space.
            if (char.IsWhiteSpace(c) || char.IsControl(c))
            {
                pendingSpace = true;
                continue;
            }

            if (pendingSpace && line[^1] != ' ')
            {
                line.Append(' ');
                pendingSpace = false;
            }

            line.Append(c);
        }

        if (line[^1] == ' ')
        {
            line.Append("(no reason)");
        }

        return line.ToString();
    }
}
