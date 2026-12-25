// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Media;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Resources;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp;

/// <summary>
/// The external targets that the model itself holds (spec 05 section 4.12, T05.16.01, FR-DIA-244): linked pictures and picture fills, the targets of hyperlinks, and the
/// external relationships of content that is kept as it was read. Every presentation starts with <see cref="Default"/>, so that <see cref="Presentation.GetExternalResources"/>
/// is never empty for a deck that has one of them; linked media, OLE objects and chart workbooks add a source of their own when their model lands.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is listed.</b> The links of the blips (<c>Blip.Link</c>) of every picture fill: the fill of a picture frame, of a shape, connector or group, of a table background and of a
/// table cell, of picture bullets (in shapes and table cells), of a page background, and the fills that these hold in a fill overlay, an alpha-modulate container or an effect graph. The targets of the hyperlinks of shapes and
/// text that point outside the presentation: the address of a <see cref="HyperlinkActionType.Url"/> link, the path of an open-file, open-presentation or program link, and the
/// target that an unknown action kept. The external relationships of the parts that a load copies as they were read (<see cref="PreservedPartCopier"/>), with the part that holds
/// each, and of the relationships of owned parts that no reader of the model claimed.
/// </para>
/// <para>
/// <b>Order.</b> The pages in the order of <see cref="ImageUsageTracker.EnumeratePages"/> (slides, layouts, masters, notes master, handout master), the same as the usages of images,
/// so that one order serves both lists. On a page: the background, then the shapes depth first in drawing order (a group before its content); for each shape its pictures, in the
/// order of <see cref="ImageUsageTracker"/> (the fill of a picture frame, the fill, the effects, and for a table its background, its effects and its cells), then its hyperlinks in
/// the order of <see cref="HyperlinkQuery"/> (click, hover, then its text in document order). The relationships of preserved content follow the pages, in the order of the package.
/// </para>
/// <para>
/// <b>One entry for each use.</b> A target that is used in two places is listed twice, with the owner of each use; two uses by one owner (a click and a hover link to one address)
/// are two equal entries. Entries are not merged, because the inventory answers "where", and a count of distinct targets is one <c>Distinct</c> away.
/// </para>
/// <para>
/// <b>Targets as written.</b> A target is the text the document holds: <see cref="Uri.OriginalString"/> of a link, so that a Windows path or a relative path is not turned into a
/// <c>file:</c> URL, and the target of a relationship exactly as the package writes it. A link with an empty target is not listed, because it names nothing.
/// </para>
/// <para>
/// <b>Nothing is fetched.</b> The source reads the model and the relationships that the loader handed over. It opens nothing and asks no resolver.
/// </para>
/// <para>
/// <b>What it cannot see</b> is reported by <see cref="Presentation.ExternalResourceGaps"/>: the relationships that preserved payloads name by identifier, and what a reader declares
/// that it kept without recording it (the link of a linked SVG picture).
/// </para>
/// </remarks>
internal static class ModelExternalResourceSources
{
    // The last step of the relationship type of a link to an external workbook.
    private const string ExternalLinkPathType = "externalLinkPath";

    // The key of what PageMemo keeps for the source.
    private static readonly object s_itemsOfPage = new();

    /// <summary>Gets the source of the model, which every presentation registers first. It keeps no state, so one instance serves all presentations.</summary>
    internal static IExternalResourceSource Default { get; } = new ModelSource();

    private static ExternalResourceInfo[] ReadPage(SlideBase page)
    {
        var items = new List<ExternalResourceInfo>();
        AddPage(page, items);
        return [.. items];
    }

    private static void AddPage(SlideBase page, List<ExternalResourceInfo> items)
    {
        if (page.BackgroundOrNull?.Properties is { } background)
        {
            AddFill(background.Fill, page, null, items);
            AddEffects(background.Effects, page, null, items);
        }

        AddText(page, null, items);

        foreach (Shape shape in page.Shapes.Descendants())
        {
            if (shape is PictureFrame frame)
            {
                AddFill(frame.Fill, frame, null, items);
            }

            if (shape is MediaFrame { Source: LinkedMedia media } played && IsTarget(media.Target.OriginalString))
            {
                items.Add(new ExternalResourceInfo(played.MediaKind == MediaKind.Video ? ResourceKind.Video : ResourceKind.Audio, RefOf(played, null), media.Target.OriginalString, null));
            }

            AddFill(ImageUsageTracker.GetFormatFill(shape), shape, null, items);
            AddEffects(ImageUsageTracker.GetFormatEffects(shape), shape, null, items);
            AddText(shape, null, items);
            if (shape is Table table)
            {
                AddTable(table, items);
            }

            AddHyperlinks(shape, items);
        }
    }

    private static void AddTable(Table table, List<ExternalResourceInfo> items)
    {
        AddFill(table.Background, table, null, items);
        AddEffects(table.Effects, table, null, items);
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.Cells)
            {
                // A cell is addressed below its table; the table stands in for a cell that has no address.
                AddFill(cell.FormatOrNull?.Fill, cell, table, items);
                AddText(cell, table, items);
            }
        }
    }

    // The linked pictures of the runs and of the picture bullets: the bullet holds the image alone, and the link stays with what the reader kept of the blip.
    private static void AddText(ModelNode host, ModelNode? fallback, List<ExternalResourceInfo> items)
    {
        foreach ((ParagraphProperties owner, _) in BulletImages.OfHost(host))
        {
            if (owner.Bullet is not Bullet.Picture { FormatState: PictureBulletState state })
            {
                continue;
            }

            foreach (RawRelationship relationship in state.Relationships)
            {
                if (relationship.Link is { } link && IsTarget(link.OriginalString))
                {
                    items.Add(new ExternalResourceInfo(ResourceKind.Image, RefOf(host, fallback), link.OriginalString, null));
                }
            }
        }

        foreach (RunProperties run in RunImages.OfHost(host))
        {
            RunImages.Visit(run, fill => AddFill(fill, host, fallback, items), effects => AddEffects(effects, host, fallback, items));
        }
    }

    private static void AddFill(Fill? fill, ModelNode owner, ModelNode? fallback, List<ExternalResourceInfo> items)
    {
        // The walk (and its closure) starts only for a picture fill, which is the rare case.
        if (fill is PictureFill)
        {
            AddPictureFill(fill, owner, fallback, items);
        }
    }

    private static void AddPictureFill(Fill fill, ModelNode owner, ModelNode? fallback, List<ExternalResourceInfo> items)
    {
        ImageHandles.VisitBlips(fill, blip => AddBlip(blip, owner, fallback, items));
    }

    private static void AddEffects(EffectProperties? effects, ModelNode owner, ModelNode? fallback, List<ExternalResourceInfo> items)
    {
        if (effects is EffectList { FillOverlay: not null } or EffectDag)
        {
            AddEffectLinks(effects, owner, fallback, items);
        }
    }

    private static void AddEffectLinks(EffectProperties effects, ModelNode owner, ModelNode? fallback, List<ExternalResourceInfo> items)
    {
        int first = items.Count;
        ImageHandles.VisitBlips(
            effects,
            blip => AddBlip(blip, owner, fallback, items),
            relationship =>
            {
                // The text of a graph is written back whole: a link that only the text names (the tree is not complete) is in use too, once.
                if (relationship.Link is { } link && IsTarget(link.OriginalString) && !Contains(items, first, link.OriginalString))
                {
                    items.Add(new ExternalResourceInfo(ResourceKind.Image, RefOf(owner, fallback), link.OriginalString, null));
                }
            });
    }

    private static void AddBlip(Blip blip, ModelNode owner, ModelNode? fallback, List<ExternalResourceInfo> items)
    {
        if (blip.Link is { } link && IsTarget(link.OriginalString))
        {
            items.Add(new ExternalResourceInfo(ResourceKind.Image, RefOf(owner, fallback), link.OriginalString, null));
        }
    }

    private static void AddHyperlinks(Shape shape, List<ExternalResourceInfo> items)
    {
        foreach (HyperlinkUse use in HyperlinkQuery.OfShape(shape, null))
        {
            if (TargetOf(use.Value) is { } target && IsTarget(target))
            {
                items.Add(new ExternalResourceInfo(ResourceKind.Other, use.ContainerRef ?? RefOf(shape, null), target, null) { IsHyperlink = true });
            }
        }
    }

    // The address that a hyperlink points to outside the presentation, or null for a link that goes to a slide or a custom show, runs a macro, plays media or does nothing.
    private static string? TargetOf(Hyperlink link)
    {
        return link.ActionType switch
        {
            HyperlinkActionType.Url => link.Url,
            HyperlinkActionType.OpenFile or HyperlinkActionType.OpenPresentation or HyperlinkActionType.Program => link.Path,
            HyperlinkActionType.Unknown => link.RawTarget,
            _ => null,
        };
    }

    private static void AddPreserved(Presentation presentation, List<ExternalResourceInfo> items)
    {
        if (presentation.PreservedPartsOrNull is not { } preserved)
        {
            return;
        }

        // The relationships of owned parts that no reader claimed come first, as their owners are the model's parts; then the parts that are copied as they were read.
        foreach (PreservedLink link in preserved.Links)
        {
            if (link.Relationship.TargetMode == TargetMode.External && IsTarget(link.Relationship.Target))
            {
                items.Add(ItemOf(link.Relationship, link.Owner?.Value, null));
            }
        }

        foreach (PreservedPart part in preserved.Parts)
        {
            foreach (Relationship relationship in part.Relationships)
            {
                if (relationship.TargetMode == TargetMode.External && IsTarget(relationship.Target))
                {
                    items.Add(ItemOf(relationship, part.Name.Value, part.Kind));
                }
            }
        }
    }

    private static ExternalResourceInfo ItemOf(Relationship relationship, string? partName, PartKind? holder)
    {
        ResourceKind kind = KindOf(relationship.Type, holder, out bool hyperlink);
        return new ExternalResourceInfo(kind, null, relationship.Target, relationship.Id) { SourcePartName = partName, IsHyperlink = hyperlink };
    }

    // The kind from the last step of the relationship type. A chart part's link to an OLE object or package is its workbook.
    private static ResourceKind KindOf(string relationshipType, PartKind? holder, out bool hyperlink)
    {
        int slash = relationshipType.LastIndexOf('/');
        string name = slash < 0 ? relationshipType : relationshipType[(slash + 1)..];
        bool chart = holder is PartKind.Chart or PartKind.ChartEx;
        hyperlink = name == "hyperlink";
        return name switch
        {
            "image" or "hdphoto" => ResourceKind.Image,
            "audio" => ResourceKind.Audio,
            "video" => ResourceKind.Video,
            "oleObject" or "package" => chart ? ResourceKind.Workbook : ResourceKind.OleObject,
            ExternalLinkPathType => ResourceKind.Workbook,
            "stylesheet" => ResourceKind.Stylesheet,
            _ => ResourceKind.Other,
        };
    }

    internal static string? RefOf(ModelNode owner, ModelNode? fallback)
    {
        if (ElementRef.TryOf(owner, out ElementRef? reference) || (fallback is not null && ElementRef.TryOf(fallback, out reference)))
        {
            return reference.ToString();
        }

        return null;
    }

    private static bool IsTarget(string text)
    {
        return text.Length > 0;
    }

    private static bool Contains(List<ExternalResourceInfo> items, int from, string target)
    {
        for (int i = from; i < items.Count; i++)
        {
            if (string.Equals(items[i].Target, target, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private sealed class ModelSource : IEmbeddableResourceSource
    {
        public bool TryEmbed(Presentation presentation, ExternalResourceInfo item, EmbeddedResourceContent content)
        {
            return BeginEmbedding(presentation)(item, content);
        }

        public Func<ExternalResourceInfo, EmbeddedResourceContent, bool> BeginEmbedding(Presentation presentation)
        {
            return new ModelLinkEmbedder(presentation).TryEmbed;
        }

        public IEnumerable<ExternalResourceInfo> GetExternalResources(Presentation presentation)
        {
            ArgumentNullException.ThrowIfNull(presentation);
            var items = new List<ExternalResourceInfo>();
            var memo = PageMemo.For(presentation);
            foreach (SlideBase page in ImageUsageTracker.EnumeratePages(presentation))
            {
                items.AddRange(memo.Get(page, s_itemsOfPage, ReadPage));
            }

            AddPreserved(presentation, items);
            return items;
        }
    }
}
