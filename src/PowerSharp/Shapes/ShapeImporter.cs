// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using PowerSharp.Charts;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Tables;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Tables;

namespace PowerSharp.Shapes;

/// <summary>
/// Brings along what a shape of another presentation refers to there (spec 09 FR-SHP-254, spec 01 section 6.1, T09.08.07): <see cref="ShapeCloner"/> copies the shape by the clone rules and asks this class
/// about everything that belongs to a presentation. After the import nothing of the copy leads to the source presentation, which may be changed or disposed.
/// </summary>
/// <remarks>
/// <para>
/// <b>Theme and layout.</b> The copy follows the presentation it comes to (<c>MatchDestination</c>, FR-DOM-281): scheme colors, theme fonts and style references keep their names and take the values of the
/// theme there, and a placeholder binds to the placeholder of its type on the layout there. The frame stays where it was.
/// </para>
/// <para>
/// <b>Resources.</b> Images, embedded data and the parts behind kept content go into the blob store of the target, once for each content. The definition of a table style that the target does not have comes along
/// with its identifier; one that the target has under the same identifier is used as it is.
/// </para>
/// <para>
/// <b>Links.</b> A link to a slide or custom show goes through the function that the caller gives, which knows the counterparts; without a counterpart it becomes <see cref="Hyperlink.None"/> and
/// <c>PS0717</c> is reported (FR-DOM-284). A zoom has no meaning without its slide, so it is refused.
/// </para>
/// </remarks>
internal sealed class ShapeImporter
{
    private readonly Presentation _source;
    private readonly Func<ModelNode, ModelNode?> _mapTarget;
    private readonly Dictionary<PageShapeReaders, ShapeHomeImport> _homes = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<Shape, List<(string RelationshipId, ImageReference Image)>> _keptImages = new(ReferenceEqualityComparer.Instance);
    private readonly List<TableStyle> _styles = [];
    private ShapeHomeImport? _home;
    private bool _dropsLink;

    /// <summary>Initializes the import of one shape with everything inside it.</summary>
    /// <param name="source">The presentation of the shape.</param>
    /// <param name="target">The presentation that receives the copy.</param>
    /// <param name="mapTarget">Gives the slide or custom show of <paramref name="target"/> for one of <paramref name="source"/> that a link leads to, or <see langword="null"/> when it has none; <see langword="null"/> when nothing has a counterpart.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    public ShapeImporter(Presentation source, Presentation target, Func<ModelNode, ModelNode?>? mapTarget = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        _source = source;
        Target = target;
        _mapTarget = TextImport.MapTargets(target, mapTarget);
        Images = new ImageImporter(source, target);
    }

    /// <summary>Gets the presentation that receives the copy.</summary>
    public Presentation Target { get; }

    /// <summary>Gets the importer of the images.</summary>
    public ImageImporter Images { get; }

    /// <summary>Checks that a shape and the shapes inside it can be without their presentation, before anything is copied.</summary>
    /// <param name="shape">The shape.</param>
    /// <exception cref="InvalidOperationException">It is or holds a zoom.</exception>
    public static void ThrowIfNotImportable(Shape shape)
    {
        foreach (Shape inside in ShapeCollection.ListSubtrees([shape]))
        {
            if (inside is ZoomFrame or SummaryZoomFrame)
            {
                throw new InvalidOperationException(inside.DiagnosticName + " cannot be copied into another presentation: a zoom shows slides or sections of its own presentation.");
            }
        }
    }

    /// <summary>Starts the copy of a shape: the relationships that are mapped from now on are those of the part that it was read from.</summary>
    /// <param name="original">The shape.</param>
    public void Enter(Shape original)
    {
        _home = null;
        if (PageShapeReaders.FindHome(_source, original) is not { } home)
        {
            return;
        }

        if (!_homes.TryGetValue(home.Readers, out _home))
        {
            _home = new ShapeHomeImport(home, _source.SourcePackage, Images, Target.Blobs);
            _homes.Add(home.Readers, _home);
        }

        if (!_keptImages.ContainsKey(original))
        {
            _keptImages.Add(original, _home.CarryShape(original));
        }
    }

    /// <summary>Takes along what the extensions of the hyperlinks of the text refer to, which the readers keep beside the model.</summary>
    /// <param name="nodes">The nodes of the original with their copies, a shape before the nodes inside it.</param>
    public void CarryLinkExtensions(IReadOnlyList<(ModelNode Source, ModelNode Clone)> nodes)
    {
        Shape? shape = null;
        TextBodyReadResult? details = null;
        foreach ((ModelNode source, _) in nodes)
        {
            switch (source)
            {
                case Shape inside:
                    shape = inside;
                    Enter(inside);
                    details = _home?.Source.Readers.GetTextDetails(inside);
                    break;
                case TextBody { Parent: TableCell } body:
                    details = CellTextBodyMapping.GetDetails(body);
                    break;
                case RunProperties properties when _home is not null:
                    List<(string RelationshipId, ImageReference Image)> images = _keptImages[shape!];
                    _home.CarryExtensions(details?.HyperlinkExtensionsOf(properties) ?? default, images);
                    _home.CarryExtensions(ListStyleMapper.GetHyperlinkExtensions(properties), images);
                    break;
                default:
                    break;
            }
        }
    }

    /// <summary>Takes a relationship along that kept content of the shape names. The identifier stays, because the save translates it.</summary>
    /// <param name="id">The identifier in the part that the shape was read from.</param>
    /// <returns>The identifier.</returns>
    /// <exception cref="InvalidOperationException">Nobody knows the part.</exception>
    public string MapRelationship(string id)
    {
        if (_home is null)
        {
            throw new InvalidOperationException(
                "The shape cannot be copied into another presentation: it keeps content that refers to a part of its own page (relationship " + id + "), and what the page was read from is not known.");
        }

        _ = _home.Carry(id);
        return id;
    }

    /// <summary>Drops the links to slides and custom shows that a payload keeps as XML. The payload of alternate content stays, because it leads to its block, whose XML is changed (<see cref="ShapeHomeImport"/>).</summary>
    /// <param name="payload">The payload.</param>
    /// <returns>The payload for the copy.</returns>
    public PreservedPayload MapPayload(PreservedPayload payload)
    {
        if (payload.Kind == PreservedKind.AlternateContent)
        {
            return payload;
        }

        PreservedPayload mapped = KeptPageLinks.Drop(payload);
        _dropsLink |= !ReferenceEquals(mapped, payload);
        return mapped;
    }

    /// <summary>Gives the counterpart of a slide or custom show that a link leads to.</summary>
    /// <param name="target">The node of the source presentation.</param>
    /// <returns>The node of the target presentation, or <see langword="null"/>.</returns>
    public ModelNode? MapTarget(ModelNode target)
    {
        ModelNode? mapped = _mapTarget(target);
        _dropsLink |= mapped is null;
        return mapped;
    }

    /// <summary>Gives the table style for the copy of a table, and takes its definition along.</summary>
    /// <param name="style">The style of the original.</param>
    /// <returns>The style.</returns>
    public TableStyleReference MapStyle(TableStyleReference style)
    {
        switch (style)
        {
            case InlineTableStyleReference inline:
                return new InlineTableStyleReference(inline.Style.CopyForImport());
            case TableStyleIdReference { StyleId: var id }
                when _source.TableStyles.Find(id) is { } definition && Target.TableStyles.Find(id) is null && !_styles.Exists(known => known.StyleId == id):
                _styles.Add(definition.CopyForImport());
                return style;
            default:
                return style;
        }
    }

    /// <summary>Gives the detached copy of a shape the images and embedded data of the target.</summary>
    /// <param name="clone">The copy.</param>
    public void MapContent(Shape clone)
    {
        switch (clone)
        {
            case AutoShape { FormatOrNull: { } format }:
                format.MapImages(Images.Map, Images.Map);
                break;
            case Connector { FormatOrNull: { } format }:
                format.MapImages(Images.Map, Images.Map);
                break;
            case PictureFrame picture:
                picture.FormatOrNull?.MapImages(Images.Map, Images.Map);
                (picture as MediaFrame)?.ImportMedia(Target.Media);
                break;
            case GroupShape { FormatOrNull: { } format }:
                format.MapImages(Images.Map, Images.Map);
                break;
            case OleObjectFrame ole:
                ole.SetImported(ole.Source is EmbeddedOle { Data: { } data } ? new EmbeddedOle(CopyData(data)) : ole.Source, ole.Preview is { } preview ? (PictureFill)Images.Map(preview) : null);
                break;
            case Model3DFrame model:
                using (Stream content = _source.Blobs.Get(model.Model).OpenRead())
                {
                    model.SetImported(Target.Blobs.Add(content), model.Poster is { } poster ? (PictureFill)Images.Map(poster) : null);
                }

                break;
            case ChartFrame { ChartIfRead: { } chart }:
                // The parts of the source belong to its package; the copy has its own beside the kept graphic data.
                chart.Parts = null;
                break;
            case SmartArtFrame { Diagram: { } diagram }:
                MapDiagram(diagram);
                break;
            default:
                break;
        }
    }

    /// <summary>Binds the copy to its page once it is in its tree: a placeholder of the body class, which is bound by its index alone, gets the index of the placeholder of its type on the layout.</summary>
    /// <param name="clone">The copy.</param>
    public static void BindPlaceholders(Shape clone)
    {
        foreach (Shape shape in ShapeCollection.ListSubtrees([clone]))
        {
            if (shape.Placeholder is not { } marker || PlaceholderMatcher.FindCounterpart(shape) is not SlideLayout layout)
            {
                continue;
            }

            Shape? sameIndex = null;
            Shape? sameType = null;
            foreach (Shape candidate in layout.Shapes.Descendants())
            {
                if (candidate.Placeholder is { } other)
                {
                    bool isSameType = other.Type == marker.Type;
                    if (other.EffectiveIndex == marker.EffectiveIndex && (isSameType || sameIndex is null))
                    {
                        sameIndex = candidate;
                    }

                    if (isSameType)
                    {
                        sameType ??= candidate;
                    }
                }
            }

            if (sameIndex?.Placeholder?.Type == marker.Type)
            {
                continue;
            }

            if (sameType is not null)
            {
                shape.Placeholder = marker with { Index = sameType.Placeholder!.Value.Index };
            }
            else if (sameIndex is not null && PlaceholderMatcher.ClassOf(sameIndex.Placeholder!.Value.Type) != PlaceholderMatcher.ClassOf(marker.Type))
            {
                // The placeholder of another kind that happens to have the index is none for this one.
                shape.Placeholder = marker with { Index = Placeholder.NoLayoutCounterpart };
            }
        }
    }

    /// <summary>Adds the table styles that came along, before the copy that names them is in its tree.</summary>
    public void AddStyles()
    {
        foreach (TableStyle style in _styles)
        {
            Target.TableStyles.AttachLast(style);
        }
    }

    /// <summary>Copies what is kept beside the model once the copy is in its tree.</summary>
    /// <param name="nodes">The nodes of the original with their copies, a shape before the nodes inside it.</param>
    public void CopyKeptState(IReadOnlyList<(ModelNode Source, ModelNode Clone)> nodes)
    {
        foreach (ShapeHomeImport home in _homes.Values)
        {
            home.Complete();
            _dropsLink |= home.DropsPageLink;
        }

        if (_homes.Count > 0)
        {
            RegisterCloneListener();
        }

        var state = new ShapeReadStateCloner(_source, home => _homes[home.Readers].Home);
        foreach ((ModelNode source, ModelNode clone) in nodes)
        {
            Images.CopyPreservedUsages(source, clone);
            if (_source.IsPreservedHolder(source))
            {
                Target.RegisterPreservedHolder(clone);
            }

            state.OnNodeCloned(source, clone);
            if (source is Shape shape && _keptImages.TryGetValue(shape, out List<(string RelationshipId, ImageReference Image)>? images))
            {
                foreach ((string relationshipId, ImageReference image) in images)
                {
                    Target.Images.AddPreservedUsage(image, clone, relationshipId);
                }
            }
        }

        state.OnCompleted();
        if (_dropsLink)
        {
            Target.EditDiagnostics?.Report(DiagnosticDescriptors.ImportLinkDropped, elementRef: HyperlinkQuery.FormatRef(nodes[0].Clone));
        }
    }

    // The data of a loaded object is read from its package on demand, which the copy must not depend on.
    private OleEmbeddedData CopyData(OleEmbeddedData data)
    {
        using Stream content = _source.Blobs.Get(data.Data).OpenRead();
        return data.CopyTo(Target, Target.Blobs.Add(content));
    }

    private void MapDiagram(SmartArtDiagram diagram)
    {
        diagram.Data.Background.Area.MapImages(Images.Map, Images.Map);
        diagram.Data.Background.Whole.MapImages(Images.Map, Images.Map);
        foreach (SmartArtPoint point in diagram.Data.Points)
        {
            point.ShapeProperties?.Format.MapImages(Images.Map, Images.Map);
        }

        foreach (SmartArtDrawingShape shape in diagram.Drawing?.Shapes ?? [])
        {
            shape.Properties.Format.MapImages(Images.Map, Images.Map);
        }
    }

    // A presentation that was made in memory has no state beside the model until the first import; its clones need it from then on.
    private void RegisterCloneListener()
    {
        foreach (IShapeCloneListener listener in Target.ShapeCloneListeners)
        {
            if (listener is ShapeReadStateCloner)
            {
                return;
            }
        }

        Target.RegisterShapeCloneListener(new ShapeReadStateCloner(Target.SourcePackage));
    }
}