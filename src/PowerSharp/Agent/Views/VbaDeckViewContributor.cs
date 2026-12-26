// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Security;
using PowerSharp.Vba;
using PowerSharp.Vba.Risk;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <c>vba</c> object of a presentation with macros (spec 33 section 12.1, FR-VBA-200): <c>present</c> at <see cref="DetailLevel.Outline"/>, and at <see cref="DetailLevel.Full"/> a summary
/// of the project, a summary of the heuristic risk report and the list of the macros.
/// </summary>
/// <remarks>
/// It never holds source code or the text that a risk rule matched. The names of modules and procedures are written by whoever made the file, so they are document text (spec 38 section 5.4).
/// A project that cannot be read has <c>unreadable</c> instead.
/// </remarks>
internal sealed class VbaDeckViewContributor : DeckViewContributor<Presentation>
{
    /// <summary>How many macros are listed; the summary says how many there are.</summary>
    internal const int MaxMacros = 200;

    private static readonly DeckViewField s_vba = new("vba", DetailLevel.Outline, DeckViewFieldKind.DocumentText);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_vba];

    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        if (!PackageViewContributor.HasVbaProject(node))
        {
            return;
        }

        var members = new List<KeyValuePair<string, DeckViewValue>> { new("present", DeckViewValue.FromBoolean(true)) };
        if (builder.Detail >= DetailLevel.Full)
        {
            try
            {
                members.AddRange(VbaProjectAside.Read(node, project => Details(node, project), CancellationToken.None));
            }
            catch (PowerSharpException)
            {
                members.Add(new("unreadable", DeckViewValue.FromBoolean(true)));
            }
        }

        _ = builder.Set(s_vba, DeckViewValue.FromObject(new DeckViewObject(members)));
    }

    /// <summary>Gets the members of the object at <see cref="DetailLevel.Full"/>.</summary>
    private static List<KeyValuePair<string, DeckViewValue>> Details(Presentation presentation, VbaProject? project)
    {
        if (project is null)
        {
            return [new("unreadable", DeckViewValue.FromBoolean(true))];
        }

        IReadOnlyList<VbaMacro> macros = MacroEnumerator.Enumerate(project);
        var modules = new List<KeyValuePair<string, DeckViewValue>>();
        foreach (IGrouping<VbaModuleKind, VbaModule> group in project.Modules.GroupBy(static module => module.Kind).OrderBy(static group => group.Key))
        {
            modules.Add(new(Name(group.Key), DeckViewValue.FromInteger(group.Count())));
        }

        var summary = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("modules", DeckViewValue.FromObject(new DeckViewObject(modules))),
            new("references", DeckViewValue.FromInteger(project.References.Count)),
            new("macros", DeckViewValue.FromInteger(macros.Count)),
        };
        if (project.IsLocked)
        {
            summary.Add(new("locked", DeckViewValue.FromBoolean(true)));
        }

        // An edited project has lost its signatures.
        if (project.Signatures.Count > 0)
        {
            IReadOnlyList<DigitalSignature> verified = presentation.VerifyVbaSignatures();
            summary.Add(new("signatures", DeckViewValue.FromArray(project.Signatures.Select((signature, index) => DeckViewValue.FromObject(new DeckViewObject(
            [
                new("kind", DeckViewValue.FromToken(Name(signature.Scheme))),
                new("validity", DeckViewValue.FromToken(Name(index < verified.Count ? verified[index].Validity : SignatureValidity.Unverified))),
            ]))))));
        }

        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("summary", DeckViewValue.FromObject(new DeckViewObject(summary))),
            new("risk", Risk(MacroRiskReport.Analyze(project).Summary)),
        };
        if (macros.Count > 0)
        {
            members.Add(new("macros", DeckViewValue.FromArray(macros.Take(MaxMacros).Select(Macro))));
        }

        return members;
    }

    private static DeckViewValue Risk(MacroRiskSummary risk)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>> { new("findings", DeckViewValue.FromInteger(risk.FindingCount)) };
        MacroCategoryCount[] counts = [.. risk.CategoryCounts.Where(static count => count.Count > 0)];
        if (counts.Length > 0)
        {
            members.Add(new("categories", DeckViewValue.FromObject(new DeckViewObject(
                [.. counts.Select(static count => new KeyValuePair<string, DeckViewValue>(Name(count.Category), DeckViewValue.FromInteger(count.Count)))]))));
        }

        if (risk.HighestSeverity is { } highest)
        {
            members.Add(new("highestSeverity", DeckViewValue.FromToken(Name(highest))));
        }

        members.Add(new("autoExecWithCapability", DeckViewValue.FromBoolean(risk.AutoExecWithCapability)));
        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static DeckViewValue Macro(VbaMacro macro)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("name", DeckViewValue.FromText(macro.Name)),
            new("module", DeckViewValue.FromText(macro.ModuleName)),
        };
        if (macro.IsAutoRun)
        {
            members.Add(new("autoRun", DeckViewValue.FromBoolean(true)));
        }

        return DeckViewValue.FromObject(new DeckViewObject(members));
    }

    private static string Name<TEnum>(TEnum value)
        where TEnum : struct, Enum
    {
        return Enum.IsDefined(value) ? JsonNamingPolicy.CamelCase.ConvertName(value.ToString()) : Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
    }
}
