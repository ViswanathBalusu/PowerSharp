// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;

namespace PowerSharp.Agents;

/// <summary>
/// Tells the readers of a run what a feature does while its tool call goes on (FR-AGT-105): each step is a <see cref="StepStarted"/> and a <see cref="StepFinished"/> with a name such as
/// <c>generate_presentation.outline</c>. Two calls can do the same step at once, so the later one gets a number: a name is open once.
/// </summary>
internal sealed class FeatureProgress(RunEventLog events)
{
    private readonly Lock _lock = new();
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);

    /// <summary>Begins a step.</summary>
    /// <returns>What ends the step when it is disposed.</returns>
    internal IDisposable Begin(string tool, string step)
    {
        string first = tool + "." + step;
        lock (_lock)
        {
            string name = first;
            for (int i = 2; !_open.Add(name); i++)
            {
                name = first + "." + i.ToString(CultureInfo.InvariantCulture);
            }

            events.Add(new StepStarted(name));
            return new Step(this, name);
        }
    }

    private void End(string name)
    {
        lock (_lock)
        {
            if (_open.Remove(name))
            {
                events.Add(new StepFinished(name));
            }
        }
    }

    private sealed class Step(FeatureProgress owner, string name) : IDisposable
    {
        public void Dispose()
        {
            owner.End(name);
        }
    }
}
