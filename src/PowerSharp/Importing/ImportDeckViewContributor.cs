// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;

namespace PowerSharp.Formats;

/// <summary>
/// The <c>origin</c> field of slides and shapes that say where they were imported from (spec 31 section 12.1, FR-IMP-479). It is there at <see cref="DetailLevel.Full"/> only.
/// </summary>
internal static class ImportDeckViewContributor
{
    // Enough of the hash to tell the sources of a deck apart.
    private const int SourceDigits = 8;

    /// <summary>Gets the contributors: one for the slides and one for the shapes.</summary>
    public static IReadOnlyList<IDeckViewContributor> All { get; } = [new SlideContributor(), new ShapeContributor()];

    private static DeckViewField CreateField()
    {
        return new DeckViewField("origin", DetailLevel.Full, DeckViewFieldKind.DocumentText);
    }

    private static void Describe(CustomData? data, DeckViewField field, DeckViewNodeBuilder builder)
    {
        if (builder.Detail < DetailLevel.Full || data is null || !ProvenanceTags.TryRead(data, out ImportProvenance? provenance))
        {
            return;
        }

        var members = new List<KeyValuePair<string, DeckViewValue>>
        {
            new("kind", DeckViewValue.FromToken(ProvenanceTags.KindToken(provenance.Kind))),
            new("source", DeckViewValue.FromToken(provenance.SourceSha256[..SourceDigits])),
        };
        if (provenance.Page is { } page)
        {
            members.Add(new("page", DeckViewValue.FromInteger(page)));
        }

        if (provenance.Range is { } range)
        {
            members.Add(new("range", DeckViewValue.FromText(range)));
        }

        if (provenance.Chart is { } chart)
        {
            // The tag has the name of the sheet, an exclamation mark, and the name of the chart.
            int mark = chart.IndexOf('!', StringComparison.Ordinal);
            if (mark > 0)
            {
                members.Add(new("sheet", DeckViewValue.FromText(chart[..mark])));
            }

            members.Add(new("chart", DeckViewValue.FromText(mark > 0 ? chart[(mark + 1)..] : chart)));
        }

        members.Add(new("importerVersion", DeckViewValue.FromToken(provenance.ImporterVersion)));
        _ = builder.Set(field, DeckViewValue.FromObject(new DeckViewObject(members)));
    }

    private sealed class SlideContributor : DeckViewContributor<Slide>
    {
        private static readonly DeckViewField s_origin = CreateField();

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_origin];

        protected override void ContributeCore(Slide node, DeckViewNodeBuilder builder)
        {
            Describe(node.ExistingCustomData, s_origin, builder);
        }
    }

    private sealed class ShapeContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_origin = CreateField();

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_origin];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            Describe(node.ExistingCustomData, s_origin, builder);
        }
    }
}
