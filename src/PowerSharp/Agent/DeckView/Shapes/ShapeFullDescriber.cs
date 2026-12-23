// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The Full fields of a shape (spec 09 section 12.1, FR-SHP-442): <c>customGeometry</c> {<c>paths</c>, <c>segments</c>, <c>sites</c>} (counts),
/// <c>alternateContent</c> {<c>requires</c>, the namespaces of the choice, and <c>fallbackKind</c>}, <c>unknownExtensions</c> (the URIs of the kept
/// extensions), <c>userDrawn</c>, <c>isPhoto</c> and <c>blackWhiteMode</c>. The creation ID is written for every node by the document-model
/// contributors.
/// </summary>
internal sealed class ShapeFullDescriber : DeckViewContributor<Shape>
{
    private static readonly DeckViewField s_custom = new("customGeometry", DetailLevel.Full);
    private static readonly DeckViewField s_alternate = new("alternateContent", DetailLevel.Full, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_extensions = new("unknownExtensions", DetailLevel.Full, DeckViewFieldKind.DocumentText);
    private static readonly DeckViewField s_userDrawn = new("userDrawn", DetailLevel.Full);
    private static readonly DeckViewField s_photo = new("isPhoto", DetailLevel.Full);
    private static readonly DeckViewField s_blackWhite = new("blackWhiteMode", DetailLevel.Full);

    /// <inheritdoc/>
    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_custom, s_alternate, s_extensions, s_userDrawn, s_photo, s_blackWhite];

    /// <inheritdoc/>
    protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
    {
        if (!builder.Includes(s_custom))
        {
            return;
        }

        ShapeGeometry? geometry = node switch
        {
            AutoShape shape => shape.Geometry,
            Connector connector => connector.Geometry,
            _ => null,
        };
        if (geometry is CustomGeometry custom)
        {
            _ = builder.Set(s_custom, DeckViewValue.FromObject(new DeckViewObject(
            [
                new("paths", DeckViewValue.FromInteger(custom.Paths.Count)),
                new("segments", DeckViewValue.FromInteger(custom.Paths.Sum(static path => path.Commands.Count))),
                new("sites", DeckViewValue.FromInteger(custom.ConnectionSites.Count)),
            ])));
        }

        if (node.AlternateContent is { } alternate)
        {
            List<KeyValuePair<string, DeckViewValue>> members =
            [
                new("requires", DeckViewValue.FromArray(alternate.RequiredNamespaces.Select(static ns => DeckViewValue.FromText(ns.NamespaceUri)))),
            ];
            if (alternate.FallbackKind is { } fallback)
            {
                members.Add(new("fallbackKind", DeckViewValue.FromToken(ContentContributor.KindToken(fallback))));
            }

            _ = builder.Set(s_alternate, DeckViewValue.FromObject(new DeckViewObject(members)));
        }

        string[] uris = [.. node.Preserved.Select(static payload => payload.ExtensionUri).OfType<string>().Distinct(System.StringComparer.Ordinal)];
        if (uris.Length > 0)
        {
            _ = builder.Set(s_extensions, DeckViewValue.FromArray(uris.Select(DeckViewValue.FromText)));
        }

        if (node.IsUserDrawn)
        {
            _ = builder.Set(s_userDrawn, DeckViewValue.FromBoolean(true));
        }

        if (node.IsPhoto)
        {
            _ = builder.Set(s_photo, DeckViewValue.FromBoolean(true));
        }

        if (node.BlackWhiteMode is { } mode)
        {
            string name = mode.ToString();
            _ = builder.Set(s_blackWhite, DeckViewValue.FromToken(char.ToLowerInvariant(name[0]) + name[1..]));
        }
    }
}
