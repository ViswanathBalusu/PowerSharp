// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Agent.Scenarios;

/// <summary>Why a step failed.</summary>
/// <param name="Step">The step.</param>
/// <param name="Operations">
/// The operations of the batch that the failure is about: those of the step itself, or for a step that only reads those of the last batch before it. Each has its index, its name and, when
/// it failed, the code and the place of the error.
/// </param>
/// <param name="Messages">What did not hold, one entry for each assertion.</param>
/// <param name="Diff">The differences: expected against found for assertions and states, and what the last batch changed.</param>
public sealed record StepFailure(ScenarioStep Step, IReadOnlyList<string> Operations, IReadOnlyList<string> Messages, string Diff);

/// <summary>The outcome of a scenario. A run stops at the first step that fails, because the later steps work on what it should have made.</summary>
/// <param name="Id">The ID of the scenario.</param>
/// <param name="StepCount">The number of steps with the start.</param>
/// <param name="PassedSteps">The number of steps that passed, with the start.</param>
/// <param name="Failure">The failed step, or <see langword="null"/> when every step passed.</param>
public sealed record ScenarioReport(string Id, int StepCount, int PassedSteps, StepFailure? Failure)
{
    /// <summary>Gets a value indicating whether every step passed.</summary>
    public bool Succeeded => Failure is null;

    /// <summary>Returns the report as text: the step, its operations, what did not hold and the differences.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        string steps = PassedSteps.ToString(CultureInfo.InvariantCulture) + " of " + StepCount.ToString(CultureInfo.InvariantCulture) + " steps passed";
        if (Failure is not { } failure)
        {
            return Id + ": " + steps + ".";
        }

        StringBuilder text = new StringBuilder(Id).Append(": ").Append(failure.Step).Append(" failed; ").Append(steps).Append(".\n");
        text.Append("Place: ").Append(failure.Step.Place).Append('\n');
        if (failure.Operations.Count > 0)
        {
            text.Append("Operations:\n");
            foreach (string operation in failure.Operations)
            {
                text.Append("  ").Append(operation).Append('\n');
            }
        }

        foreach (string message in failure.Messages)
        {
            text.Append("Failed: ").Append(message).Append('\n');
        }

        return failure.Diff.Length == 0 ? text.ToString() : text.Append("Diff:\n").Append(failure.Diff).ToString();
    }
}
