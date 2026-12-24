// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;

namespace PowerSharp.Ai;

/// <summary>
/// The names of the tools that an agent host offers inside a run and nowhere else (spec 41 section 12, FR-AGT-904). No other tool may have one of them: a model that knows such a
/// tool from a run would take it for the one of the host.
/// </summary>
internal static class ReservedToolNames
{
    /// <summary>Asks the person a question.</summary>
    internal const string AskUser = "ask_user";

    /// <summary>Shows the person what the agent plans to do.</summary>
    internal const string UpdatePlan = "update_plan";

    private static readonly FrozenSet<string> s_names = FrozenSet.Create(StringComparer.OrdinalIgnoreCase, AskUser, UpdatePlan);

    internal static bool Contains(string name)
    {
        return s_names.Contains(name);
    }
}
