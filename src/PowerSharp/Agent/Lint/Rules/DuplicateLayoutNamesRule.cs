// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.AgentInterface.Operations.Layouts;

namespace PowerSharp.AgentInterface.Lint.Rules;

// PSL0709: a layout whose name an earlier layout of the same master has; names are compared as FindByName does, ignoring case.
internal sealed class DuplicateLayoutNamesRule : ILintRule
{
    public LintRuleDescriptor Descriptor { get; } = new("PSL0709", LintRuleTarget.Deck);

    public void Check(LintContext context)
    {
        foreach (SlideMaster master in context.Presentation.Masters)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SlideLayout layout in master.Layouts)
            {
                _ = taken.Add(layout.Name ?? string.Empty);
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var suffixes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            foreach (SlideLayout layout in master.Layouts)
            {
                string name = layout.Name ?? string.Empty;
                if (name.Length == 0 || seen.Add(name) || !ElementRef.TryOf(layout, out ElementRef? reference))
                {
                    continue;
                }

                int suffix = suffixes.GetValueOrDefault(name, 1);
                string renamed;
                do
                {
                    renamed = name + " " + (++suffix).ToString(CultureInfo.InvariantCulture);
                }
                while (!taken.Add(renamed));
                suffixes[name] = suffix;

                context.Report(
                    reference,
                    "The name '{name}' is also the name of an earlier layout of the master.",
                    [new LintValue("name", name), new LintValue("newName", renamed)],
                    [new RenameLayoutOperation { Layout = reference.ToString(), Name = renamed }]);
            }
        }
    }
}
