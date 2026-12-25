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
using PowerSharp.Primitives.Diagnostics;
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
    private readonly Dictionary<CustomXmlPart, CustomXmlPart> _customXml = new(ReferenceEqualityComparer.Instance);
    private readonly IReadOnlyList<CloneHook> _hooks;
    private readonly DiagnosticsReporter? _reporter;
    private ShapeHomeImport? _home;
    private bool _dropsLink;

    /// <summary>Initializes the import of one shape with everything inside it.</summary>
    /// <param name="source">The presentation of the shape.</param>
    /// <param name="target">The presentation that receives the copy.</param>
    /// <param name="mapTarget">Gives the slide or custom show of <paramref name="target"/> for one of <paramref name="source"/> that a link leads to, or <see langword="null"/> when it has none; <see langword="null"/> when nothing has a counterpart.</param>
    /// <param name="hooks">The clone hooks, or <see langword="null"/> for those of the chapters (<see cref="CloneHooks.All"/>).</param>
    /// <param name="reporter">Receives the warnings of the import besides the presentation, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.</exception>
    public ShapeImporter(Presentation source, Presentation target, Func<ModelNode, ModelNode?>? mapTarget = null, IReadOnlyList<CloneHook>? hooks = null, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(target);
        _source = source;
        Target = target;
        _mapTarget = TextImport.MapTargets(target, mapTarget);
        Images = new ImageImporter(source, target);
        _hooks = hooks ?? CloneHooks.All;
        _reporter = reporter;
    }

    /// <summary>Gets the presentation that the copy is made from.</summary>
    public Presentation Source => _source;

    /// <summary>Gets the presentation that receives the copy.</summary>
    public Presentation Target { get; }

    /// <summary>Gets what copies blobs.</summary>
    public BlobTransfer Blobs => field ??= new BlobTransfer(_source.Blobs, Target.Blobs);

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

        _home = HomeFor(home);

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
        bool isInChart = false;
        foreach ((ModelNode source, _) in nodes)
        {
            switch (source)
            {
                case Shape inside:
                    shape = inside;
                    isInChart = false;
                    Enter(inside);
                    details = _home?.Source.Readers.GetTextDetails(inside);
                    break;
                case TextBody { Parent: ChartElement }:
                    // Its relationships are those of the chart part, which comes along as a whole. The same identifier in the part of the page means something else.
                    isInChart = true;
                    break;
                case TextBody body:
                    isInChart = false;
                    details = body.Parent is TableCell ? CellTextBodyMapping.GetDetails(body) : details;
                    break;
                case RunProperties properties when _home is not null && !isInChart:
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

    /// <summary>Gives the detached copy of a shape the images and embedded data of the target, through the clone hooks of the chapters.</summary>
    /// <param name="clone">The copy.</param>
    public void MapContent(Shape clone)
    {
        foreach (CloneHook hook in _hooks)
        {
            hook.OnShape?.Invoke(this, clone);
        }
    }

    /// <summary>Gives the copy of a zoom, which leads to the copy of its slide. A zoom to anything that does not come along is replaced by its picture, as it would lead nowhere.</summary>
    /// <param name="zoom">The zoom.</param>
    /// <returns>The detached copy.</returns>
    public Shape MapZoom(GraphicFrame zoom)
    {
        if (zoom is SlideZoomFrame slide && _mapTarget(slide.Target) is Slide target)
        {
            var copy = (SlideZoomFrame)((IDetachedCopy)slide).CopyContent();
            copy.Target = target;
            return copy;
        }

        _dropsLink = true;
        return (zoom as ZoomFrame)?.Image is { } image ? new PictureFrame { Fill = (PictureFill)Images.Map(image) } : new AutoShape();
    }

    /// <summary>Gives the custom XML part of the target for one that the customer data of the source refers to; it gets another item ID when the target uses its own (FR-DOM-202).</summary>
    /// <param name="part">The part of the source.</param>
    /// <returns>The part of the target.</returns>
    public CustomXmlPart MapPart(CustomXmlPart part)
    {
        if (!_customXml.TryGetValue(part, out CustomXmlPart? own))
        {
            own = Target.CustomXmlParts.AddLoaded(Blobs.Import(part.Blob), part.ItemId, part.SchemaReferences, reporter: null);
            _customXml.Add(part, own);
        }

        return own;
    }

    /// <summary>Starts the copy of what a page itself keeps of its part: the relationships that its preserved content names are taken from there.</summary>
    /// <param name="page">The page of the source.</param>
    public void EnterPage(SlideBase page)
    {
        _home = PageShapeReaders.FindPageHome(_source, page) is { } home ? HomeFor(home) : null;
    }

    /// <summary>Records what the copy of a page needs to write the preserved content of the page itself.</summary>
    /// <param name="source">The page of the source.</param>
    /// <param name="clone">The copy.</param>
    public void CopyPageState(SlideBase source, SlideBase clone)
    {
        CopyUsages(source, clone);
        if (source.BackgroundOrNull is { } background)
        {
            CopyUsages(background, clone.Background);
        }

        EnterPage(source);
        if (_home is { } home)
        {
            home.Complete();
            Target.CopiedPages.AddOrUpdate(clone, home.Home);
        }
    }

    /// <summary>Ends the import when every page has been copied.</summary>
    public void Complete()
    {
        foreach (CloneHook hook in _hooks)
        {
            hook.OnCompleted?.Invoke(this);
        }
    }

    /// <summary>Reports a problem to the import and to the presentation that receives the copy.</summary>
    /// <param name="descriptor">The diagnostic.</param>
    /// <param name="elementRef">The element in the target, or <see langword="null"/>.</param>
    public void Report(DiagnosticDescriptor descriptor, string? elementRef)
    {
        Target.EditDiagnostics?.Report(descriptor, elementRef: elementRef, deduplicationKey: elementRef is null ? null : descriptor.Code.Value + ":" + elementRef);
        _reporter?.Report(descriptor, elementRef: elementRef, deduplicationKey: elementRef);
    }

    /// <summary>Returns whether a link was dropped since the last call.</summary>
    /// <returns><see langword="true"/> when one was.</returns>
    public bool TakeDroppedLink()
    {
        bool dropped = _dropsLink;
        _dropsLink = false;
        return dropped;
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

        _styles.Clear();
    }

    /// <summary>Copies what is kept beside the model once the copy is in its tree.</summary>
    /// <param name="nodes">The nodes of the original with their copies, a shape before the nodes inside it.</param>
    public void CopyKeptState(IReadOnlyList<(ModelNode Source, ModelNode Clone)> nodes)
    {
        foreach (ShapeHomeImport home in _homes.Values)
        {
            home.Complete();
            _dropsLink |= home.TakeDroppedPageLink();
        }

        if (_homes.Count > 0)
        {
            RegisterCloneListener();
        }

        var state = new ShapeReadStateCloner(_source, Target, home => _homes[home.Readers].Home);
        foreach ((ModelNode source, ModelNode clone) in nodes)
        {
            if (source is ZoomFrame or SummaryZoomFrame)
            {
                // The copy of a zoom, or what stands for it, is written from the model.
                continue;
            }

            CopyUsages(source, clone);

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
        if (TakeDroppedLink())
        {
            Report(DiagnosticDescriptors.ImportLinkDropped, HyperlinkQuery.FormatRef(nodes[0].Clone));
        }
    }

    private void CopyUsages(ModelNode source, ModelNode clone)
    {
        Images.CopyPreservedUsages(source, clone);
        if (_source.IsPreservedHolder(source))
        {
            Target.RegisterPreservedHolder(clone);
        }
    }

    private ShapeHomeImport HomeFor(ShapeHome home)
    {
        if (!_homes.TryGetValue(home.Readers, out ShapeHomeImport? import))
        {
            import = new ShapeHomeImport(home, _source.SourcePackage, Images, Target.Blobs);
            _homes.Add(home.Readers, import);
        }

        return import;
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
