// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The DeckView fields of a presentation that was read from an OpenDocument file (spec 23 section 12.1, FR-ODP-500): <c>sourceFormat</c> at
/// <see cref="DetailLevel.Outline"/>, and at <see cref="DetailLevel.Full"/> the <c>odf</c> object of the deck and the <c>legacy</c> list of a slide or shape, which
/// names what the load approximated. A presentation from a file of PowerPoint 97 to 2003 has <c>sourceFormat</c> and <c>legacy</c> too (spec 22 section 12.1, FR-PPT-500); one from another
/// source has none of them.
/// </summary>
internal static class OdfDeckViewContributor
{
    /// <summary>Gets the contributors: one for the deck, one for the slides and one for the shapes.</summary>
    public static IReadOnlyList<IDeckViewContributor> All { get; } = [new DeckContributor(), new ElementContributor<Slide>(), new ElementContributor<Shape>()];

    private static DeckViewValue Texts(IEnumerable<string> texts)
    {
        return DeckViewValue.FromArray([.. texts.Select(DeckViewValue.FromText)]);
    }

    private sealed class DeckContributor : DeckViewContributor<Presentation>
    {
        private static readonly DeckViewField s_sourceFormat = new("sourceFormat", DetailLevel.Outline);
        private static readonly DeckViewField s_odf = new("odf", DetailLevel.Full, DeckViewFieldKind.DocumentText);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_sourceFormat, s_odf];

        protected override void ContributeCore(Presentation node, DeckViewNodeBuilder builder)
        {
            string? format = node.SourceFormat switch
            {
                DocumentFormat.Odp => "odp",
                DocumentFormat.Otp => "otp",
                DocumentFormat.Fodp => "fodp",
                DocumentFormat.Ppt => "ppt",
                DocumentFormat.Pps => "pps",
                DocumentFormat.Pot => "pot",
                _ => null,
            };
            if (format is null)
            {
                return;
            }

            _ = builder.Set(s_sourceFormat, DeckViewValue.FromToken(format));
            if (builder.Detail < DetailLevel.Full || node.OdfSource is not { } source)
            {
                return;
            }

            var members = new List<KeyValuePair<string, DeckViewValue>>
            {
                new("version", DeckViewValue.FromToken(string.Create(CultureInfo.InvariantCulture, $"{source.Version.Major}.{source.Version.Minor}"))),
            };
            if (source.Generator.Raw.Length > 0)
            {
                members.Add(new("generator", DeckViewValue.FromText(source.Generator.Raw)));
            }

            if (source.ForeignNamespaces.Length > 0)
            {
                members.Add(new("extensions", Texts(source.ForeignNamespaces)));
            }

            members.Add(new("roundTripMarkers", DeckViewValue.FromBoolean(source.UsedMarkers)));
            if (source.Macros.Libraries.Length > 0)
            {
                members.Add(new("macros", Texts(source.Macros.Libraries)));
            }

            if (node.LoadReport.Conversion is { Losses.Count: > 0 } report)
            {
                members.Add(new("loadReport", DeckViewValue.FromArray([.. report.Losses.Select(Loss)])));
            }

            _ = builder.Set(s_odf, DeckViewValue.FromObject(new DeckViewObject(members)));
        }

        private static DeckViewValue Loss(ConversionLoss loss)
        {
            return DeckViewValue.FromObject(new DeckViewObject(
            [
                new("code", DeckViewValue.FromToken(loss.Code)),
                new("feature", DeckViewValue.FromToken(loss.Feature)),
                new("severity", DeckViewValue.FromToken(TokenOf(loss.Severity))),
                new("count", DeckViewValue.FromInteger(loss.Occurrences)),
                new("ref", DeckViewValue.FromRef(loss.Target)),
            ]));
        }

        private static string TokenOf(LossSeverity severity)
        {
            return severity switch
            {
                LossSeverity.Info => "info",
                LossSeverity.Minor => "minor",
                LossSeverity.Major => "major",
                _ => "dataLoss",
            };
        }
    }

    private sealed class ElementContributor<TNode> : DeckViewContributor<TNode>
        where TNode : ModelNode
    {
        private readonly DeckViewField _legacy = new("legacy", DetailLevel.Full);

        public ElementContributor()
        {
            Fields = [_legacy];
        }

        public override IReadOnlyList<DeckViewField> Fields { get; }

        protected override void ContributeCore(TNode node, DeckViewNodeBuilder builder)
        {
            Presentation? presentation = node switch
            {
                Slide slide => slide.Presentation,
                Shape shape => shape.Tree?.Parent is SlideBase page ? page.Presentation : null,
                _ => null,
            };
            IReadOnlyDictionary<ModelNode, ImmutableArray<string>>? approximated = presentation?.OdfSource?.Approximated ?? presentation?.PptLoad?.Approximated;
            if (approximated is not null && approximated.TryGetValue(node, out ImmutableArray<string> features))
            {
                _ = builder.Set(_legacy, DeckViewValue.FromArray([.. features.Select(DeckViewValue.FromToken)]));
            }
        }
    }
}
