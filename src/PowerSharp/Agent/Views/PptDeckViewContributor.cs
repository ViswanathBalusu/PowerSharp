// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <c>ppt</c> object of a presentation that was read from a file of PowerPoint 97 to 2003 (spec 22 section 12.1, FR-PPT-500): how often the file was saved incrementally, what the model
/// took from the records that newer versions add, and what the load approximated. <c>sourceFormat</c> and the <c>legacy</c> list of a slide or shape are fields of
/// <see cref="OdfDeckViewContributor"/>, because the OpenDocument formats have them too.
/// </summary>
internal sealed class PptDeckViewContributor : DeckViewContributor<Presentation>
{
    private static readonly DeckViewField s_ppt = new("ppt", DetailLevel.Full);

    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_ppt];

    protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
    {
        if (node.PptLoad is not { } load || !builder.Includes(s_ppt))
        {
            return;
        }

        var members = new List<KeyValuePair<string, DeckViewValue>> { new("userEdits", DeckViewValue.FromInteger(load.UserEdits)) };
        var used = new List<KeyValuePair<string, DeckViewValue>>();
        Count("theme", load.RoundTrip.Themes);
        Count("layouts", load.RoundTrip.Layouts);
        Count("textStyles", load.RoundTrip.TextStyles);
        Count("timing", load.RoundTrip.Timings);
        Count("shapes", load.RoundTrip.Shapes);
        if (used.Count > 0)
        {
            members.Add(new("roundTrip", DeckViewValue.FromObject(new DeckViewObject(used))));
        }

        if (node.LoadReport.Conversion.Losses is { Count: > 0 } losses)
        {
            members.Add(new("loadReport", DeckViewValue.FromArray(losses.Select(Loss))));
        }

        _ = builder.Set(s_ppt, DeckViewValue.FromObject(new DeckViewObject(members)));

        void Count(string name, int count)
        {
            if (count > 0)
            {
                used.Add(new(name, DeckViewValue.FromInteger(count)));
            }
        }
    }

    private static DeckViewValue Loss(ConversionLoss loss)
    {
        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("code", DeckViewValue.FromToken(loss.Code)),
            new("feature", DeckViewValue.FromToken(loss.Feature)),
            new("count", DeckViewValue.FromInteger(loss.Occurrences)),
        };
        if (loss.Target is { } target)
        {
            members.Add(new("ref", DeckViewValue.FromRef(target)));
        }

        return DeckViewValue.FromObject(new DeckViewObject(members));
    }
}
