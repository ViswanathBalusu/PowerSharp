// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.Charts;
using PowerSharp.Equations;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Objects;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Media;
using PowerSharp.Objects;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;
using PowerSharp.Tables;
using PowerSharp.Themes;

namespace PowerSharp.Privacy;

/// <summary>
/// Walks over every text of a presentation (T40.13.01): each with its place, its ref and the pieces that the objects hold, for example the runs of a paragraph, so that a match over several runs is found and masked in each.
/// </summary>
/// <remarks>Reading creates nothing in the model. Lazy content, such as charts and SmartArt drawings, is read, which is no change.</remarks>
internal sealed partial class TextSourceEnumerator
{
    private readonly Presentation _presentation;
    private readonly ISmartArtLayoutService? _layout;
    private readonly CancellationToken _cancellation;
    private readonly HashSet<string> _addresses = new(StringComparer.Ordinal);

    private TextSourceEnumerator(Presentation presentation, ISmartArtLayoutService? layout, CancellationToken cancellationToken)
    {
        _presentation = presentation;
        _layout = layout;
        _cancellation = cancellationToken;
    }

    /// <summary>Gets the texts.</summary>
    public List<TextSource> Sources { get; } = [];

    /// <summary>Gets the content that is no text or cannot be read.</summary>
    public List<UncoveredPlace> Uncovered { get; } = [];

    /// <summary>Gets the thumbnails of the source package, which show the text as a picture.</summary>
    public List<PartName> Thumbnails { get; } = [];

    /// <summary>Gets the addresses of the hyperlinks that were read.</summary>
    public IReadOnlyCollection<string> Addresses => _addresses;

    /// <summary>Reads the texts of a presentation.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="layout">What makes the drawing of a changed SmartArt diagram, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <param name="withAssets">Whether <see cref="Uncovered"/> lists the pictures, media, fonts and macros; to count them fills caches of the model.</param>
    /// <returns>The texts.</returns>
    public static TextSourceEnumerator Read(Presentation presentation, ISmartArtLayoutService? layout, CancellationToken cancellationToken, bool withAssets = true)
    {
        var enumerator = new TextSourceEnumerator(presentation, layout, cancellationToken);
        foreach (SlideBase page in ImageUsageTracker.EnumeratePages(presentation))
        {
            enumerator.AddPage(page);
        }

        enumerator.AddDeck();
        enumerator.AddPreserved();
        enumerator.AddParts();
        if (withAssets)
        {
            enumerator.AddAssets();
        }

        return enumerator;
    }

    /// <summary>Reads the texts of one page.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="page">The page.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static TextSourceEnumerator ReadPage(Presentation presentation, SlideBase page, CancellationToken cancellationToken)
    {
        var enumerator = new TextSourceEnumerator(presentation, null, cancellationToken);
        enumerator.AddPage(page);
        return enumerator;
    }

    /// <summary>Reads, without pictures, media, fonts and macros, what is not in the pages.</summary>
    /// <param name="presentation">The presentation.</param>
    /// <param name="uncovered">What the pages have that was not searched.</param>
    /// <param name="addresses">The addresses of the hyperlinks of the pages.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    public static TextSourceEnumerator ReadWithoutPages(
        Presentation presentation, IEnumerable<UncoveredPlace> uncovered, IEnumerable<string> addresses, CancellationToken cancellationToken)
    {
        var enumerator = new TextSourceEnumerator(presentation, null, cancellationToken);
        enumerator.Uncovered.AddRange(uncovered);
        enumerator._addresses.UnionWith(addresses);
        enumerator.AddDeck();
        enumerator.AddPreserved();
        enumerator.AddParts();
        return enumerator;
    }

    private void AddPage(SlideBase page)
    {
        _cancellation.ThrowIfCancellationRequested();
        ElementRef? reference = RefOf(page, null);
        Add(PiiPlace.Name, reference, page.Name, text => page.Name = text);
        if (page is SlideLayout layout)
        {
            Add(PiiPlace.Name, reference, layout.MatchingName, text => layout.MatchingName = text);
        }

        PiiPlace place = page switch
        {
            Slide => PiiPlace.SlideText,
            NotesSlide => PiiPlace.Notes,
            _ => PiiPlace.MasterText,
        };
        AddShapes(page.Shapes.Shapes, place, reference);
        AddCustomData(page.ExistingCustomData, reference);
        if (page is Slide { CommentsOrNull: { } comments })
        {
            foreach (Comment comment in comments)
            {
                AddComment(comment, reference);
                foreach (Comment reply in comment.Replies)
                {
                    AddComment(reply, reference);
                }
            }
        }

        if (page is Slide { ControlsOrNull: { Count: > 0 } controls })
        {
            foreach (ActiveXControl control in controls)
            {
                AddControl(control, reference);
            }
        }
    }

    private void AddShapes(IReadOnlyList<Shape> shapes, PiiPlace place, ElementRef? owner)
    {
        // An explicit stack: the depth of nested groups is the file's choice.
        var pending = new Stack<Shape>();
        Push(shapes);
        while (pending.TryPop(out Shape? shape))
        {
            if (shape is GroupShape group)
            {
                Push(group.Shapes);
            }

            AddShape(shape, place, owner);
        }

        void Push(IReadOnlyList<Shape> items)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                pending.Push(items[i]);
            }
        }
    }

    private void AddShape(Shape shape, PiiPlace place, ElementRef? owner)
    {
        ElementRef? reference = RefOf(shape, owner);
        Add(PiiPlace.AltText, reference, shape.AltText, text => shape.AltText = text);
        Add(PiiPlace.AltText, reference, shape.AltTextTitle, text => shape.AltTextTitle = text);
        Add(PiiPlace.Name, reference, shape.Name, text => shape.Name = text);
        AddLink(shape, HyperlinkTrigger.Click, shape.ClickAction, reference);
        AddLink(shape, HyperlinkTrigger.Hover, shape.HoverAction, reference);
        AddCustomData(shape.ExistingCustomData, reference);
        switch (shape)
        {
            case Table table:
                foreach (TableRow row in table.Rows)
                {
                    foreach (TableCell cell in row.Cells)
                    {
                        AddBody(cell.TextBody, PiiPlace.Table, RefOf(cell, reference), null);
                    }
                }

                break;
            case SmartArtFrame frame:
                AddDiagram(frame.Diagram, reference);
                break;
            case ChartFrame frame:
                int first = Sources.Count;
                AddChart(frame.Chart, reference);
                for (int i = first; i < Sources.Count; i++)
                {
                    Sources[i].Chart = frame;
                }

                break;
            case OleObjectFrame frame:
                AddObject(frame, reference);
                break;
            case VideoFrame video:
                AddCaptions(video, reference);
                break;
            case ITextBodyOwner { TextBody: { } body }:
                AddBody(body, place, reference, null);
                break;
            default:
                break;
        }
    }

    private void AddBody(TextBody? body, PiiPlace place, ElementRef? reference, RedactionUnit? unit)
    {
        if (body is null)
        {
            return;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            if (paragraph.Items.Count > 0)
            {
                AddParagraph(paragraph, place, RefOf(paragraph, reference), unit);
            }

            AddLinks(paragraph, paragraph.EndProperties, reference, unit);
        }
    }

    private void AddParagraph(Paragraph paragraph, PiiPlace place, ElementRef? reference, RedactionUnit? unit)
    {
        var text = new StringBuilder();
        var pieces = new List<TextPiece>(paragraph.Items.Count);
        foreach (InlineItem item in paragraph.Items)
        {
            switch (item)
            {
                case Run run:
                    Append(run.Text, value => run.Text = value);
                    AddLinks(run, run.Properties, reference, unit);
                    break;
                case TextField field:
                    Append(field.CachedText, value => field.CachedText = value);
                    AddLinks(field, field.Properties, reference, unit);
                    break;
                case LineBreak lineBreak:
                    text.Append('\n');
                    AddLinks(lineBreak, lineBreak.Properties, reference, unit);
                    break;
                case MathItem math:
                    foreach (MathRun run in RunsOf(math.Content))
                    {
                        Append(run.Text, value => run.Text = value);
                    }

                    break;
                default:
                    text.Append(TextValidation.ObjectReplacement);
                    if (item is PreservedInline { Payload.Text: { } markup })
                    {
                        AddMarkup(markup, isValue: false, PiiPlace.PreservedContent, reference, null, static _ => false);
                    }

                    break;
            }
        }

        if (text.Length > 0)
        {
            Sources.Add(new ObjectTextSource(place, reference, null, text.ToString(), pieces) { Unit = unit });
        }

        void Append(string? value, Action<string> set)
        {
            if (!string.IsNullOrEmpty(value))
            {
                pieces.Add(new TextPiece(text.Length, value.Length, set));
                text.Append(value);
            }
        }
    }

    // The runs of an equation in the order of its text, without recursion.
    private static IEnumerable<MathRun> RunsOf(MathContent content)
    {
        var pending = new Stack<MathNode>();
        PushZones();
        var arguments = new List<MathArgument>();
        while (pending.TryPop(out MathNode? node))
        {
            if (node is MathRun run)
            {
                yield return run;
                continue;
            }

            arguments.Clear();
            node.CollectArguments(arguments);
            for (int i = arguments.Count - 1; i >= 0; i--)
            {
                Push(arguments[i].Nodes);
            }
        }

        void PushZones()
        {
            if (content is MathZone zone)
            {
                Push(zone.Nodes);
            }
            else if (content is MathParagraph paragraph)
            {
                for (int i = paragraph.Zones.Count - 1; i >= 0; i--)
                {
                    Push(paragraph.Zones[i].Nodes);
                }
            }
        }

        void Push(IReadOnlyList<MathNode> nodes)
        {
            for (int i = nodes.Count - 1; i >= 0; i--)
            {
                pending.Push(nodes[i]);
            }
        }
    }

    private void AddLinks(ModelNode container, RunProperties properties, ElementRef? reference, RedactionUnit? unit)
    {
        AddLink(container, HyperlinkTrigger.Click, properties.ClickHyperlink, reference, unit);
        AddLink(container, HyperlinkTrigger.Hover, properties.HoverHyperlink, reference, unit);
    }

    // Every text of a link is a source of its own, and all of them go back in one new link.
    private void AddLink(ModelNode container, HyperlinkTrigger trigger, Hyperlink? link, ElementRef? reference, RedactionUnit? owner = null)
    {
        if (link is null)
        {
            return;
        }

        var unit = new LinkUnit(_presentation, container, trigger, link, owner);
        _ = link.Rewrite(
            address =>
            {
                var target = MarkupText.ReadAddress(address);
                foreach (MarkupSegment segment in target.Segments)
                {
                    Sources.Add(new MarkupTextSource(PiiPlace.Hyperlink, reference, null, segment, unit));
                }

                unit.Addresses.Add((address, target));
                _ = _addresses.Add(address);
                return address;
            },
            text =>
            {
                int index = unit.Texts.Count;
                unit.Texts.Add(text);
                Sources.Add(new ObjectTextSource(PiiPlace.Hyperlink, reference, null, text, [new TextPiece(0, text.Length, value => unit.Texts[index] = value)]) { Unit = unit });
                return text;
            });
    }

    private void AddComment(Comment comment, ElementRef? owner)
    {
        ElementRef? reference = RefOf(comment, owner);

        // A new plain text drops the rich one, so the rich text is masked on its own and put back.
        if (comment.RichBodyXml is { Length: > 0 } rich)
        {
            string? masked = null;
            Add(PiiPlace.Comment, reference, comment.Text, text =>
            {
                string? kept = masked ?? comment.RichBodyXml;
                comment.Text = text;
                comment.RichBodyXml = kept;
            });
            AddMarkup(rich, isValue: false, PiiPlace.Comment, reference, null, markup =>
            {
                masked = markup.Write();
                comment.RichBodyXml = masked;
                return true;
            });
        }
        else
        {
            Add(PiiPlace.Comment, reference, comment.Text, text => comment.Text = text);
        }

        Add(PiiPlace.Comment, reference, comment.Title, text => comment.Title = text);
        Add(PiiPlace.Comment, reference, comment.AssignedTo, text => comment.AssignedTo = text);
    }

    private void AddCustomData(CustomData? data, ElementRef? reference)
    {
        if (data is null)
        {
            return;
        }

        TagCollection tags = data.Tags;
        foreach (Tag tag in tags.ToArray())
        {
            string name = tag.Name;
            Add(PiiPlace.Tags, reference, tag.Value, text => tags[name] = text);
            Add(PiiPlace.Tags, reference, name, text =>
            {
                if (tags.Contains(text))
                {
                    throw new ArgumentException("The name is taken.", nameof(data));
                }

                string value = tags[name];
                _ = tags.Remove(name);
                tags.Add(text, value);
                name = text;
            });
        }
    }

    private void AddControl(ActiveXControl control, ElementRef? owner)
    {
        ElementRef? reference = RefOf(control, owner);
        Add(PiiPlace.ActiveXControl, reference, control.Name, text => control.Name = text);
        foreach (ActiveXProperty property in control.Properties)
        {
            if (property.IsReadOnly)
            {
                AddBlocked(PiiPlace.ActiveXControl, reference, property.Value, PiiNotCoveredReason.NotWritable);
            }
            else
            {
                Add(PiiPlace.ActiveXControl, reference, property.Value, text => control.SetProperty(property.Name, text));
            }
        }
    }

    private void AddObject(OleObjectFrame frame, ElementRef? reference)
    {
        const PiiPlace Place = PiiPlace.EmbeddedObject;
        Add(Place, reference, frame.ObjectName, text => frame.ObjectName = text);
        Add(Place, reference, frame.PreviewTitle, text => frame.PreviewTitle = text);
        if (frame.Source is EmbeddedOle { Data: { } data })
        {
            byte[] bytes = ReadBlob(data.Data);
            if (NestedPackage.IsPackage(bytes))
            {
                _ = NestedPackage.Read(
                    bytes,
                    Place,
                    reference,
                    null,
                    content =>
                    {
                        frame.SetSource(new EmbeddedOle(data.CopyTo(_presentation, _presentation.Blobs.Add(content))));
                        return true;
                    },
                    Sources,
                    Uncovered,
                    _cancellation);
            }
            else
            {
                Uncovered.Add(new UncoveredPlace(Place, PiiNotCoveredReason.NotExamined, reference, null));
            }
        }
        else if (frame.Source is LinkedOle link)
        {
            AddBlocked(Place, reference, link.Target.OriginalString, PiiNotCoveredReason.NotWritable);
        }
    }

    private void AddCaptions(VideoFrame video, ElementRef? reference)
    {
        if (video.CaptionsOrNull is not { Count: > 0 } tracks)
        {
            return;
        }

        foreach (CaptionTrack track in tracks.ToArray())
        {
            CaptionTrack current = track;
            Add(PiiPlace.Captions, reference, track.Label, text => current.Label = text);
            string captions;
            try
            {
                captions = new UTF8Encoding(false, true).GetString(track.Content.Span);
            }
            catch (DecoderFallbackException)
            {
                Uncovered.Add(new UncoveredPlace(PiiPlace.Captions, PiiNotCoveredReason.NotExamined, reference, null));
                continue;
            }

            Add(PiiPlace.Captions, reference, captions, text =>
            {
                (string label, string? language, Guid id) = (current.Label, current.Language, current.Id);
                tracks.Remove(current);
                current = tracks.AddContent(label, language, Encoding.UTF8.GetBytes(text), id);
            });
        }
    }

    private void AddDiagram(SmartArtDiagram diagram, ElementRef? reference)
    {
        var unit = new DiagramUnit(diagram, _layout, _cancellation);
        foreach (SmartArtPoint point in diagram.Data.Points)
        {
            AddBody(point.TextBody, PiiPlace.SmartArt, reference, unit);
            if (point.PropertySet is { } properties)
            {
                Add(PiiPlace.SmartArt, reference, properties.PlaceholderText, text => properties.PlaceholderText = text, unit);
            }
        }

        if (diagram.Drawing is not { } drawing)
        {
            return;
        }

        // The drawing is a copy of the data, so that it is made anew or dropped and not masked.
        foreach (SmartArtDrawingShape shape in drawing.Shapes)
        {
            Drop(shape.Name);
            foreach (Paragraph paragraph in shape.Text?.Paragraphs ?? [])
            {
                Drop(string.Concat(paragraph.Items.Select(static item => item is Run run ? run.Text : item is TextField field ? field.CachedText : "\n")));
            }

            if (shape.NonVisualProperties?.Text is { } markup)
            {
                foreach (MarkupSegment segment in MarkupText.Read(markup).Segments)
                {
                    Drop(segment.Text);
                }
            }
        }

        void Drop(string? text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                Sources.Add(new DroppedTextSource(PiiPlace.SmartArt, reference, text, unit));
            }
        }
    }

    private void AddDeck()
    {
        ElementRef deck = ElementRef.Deck;
        foreach (CommentAuthor author in _presentation.CommentAuthorsOrNull ?? Enumerable.Empty<CommentAuthor>())
        {
            Add(PiiPlace.CommentAuthor, deck, author.Name, text => author.Name = text);
            Add(PiiPlace.CommentAuthor, deck, author.Initials, text => author.Initials = text);
            Add(PiiPlace.CommentAuthor, deck, author.UserId, text => author.UserId = text);
            Add(PiiPlace.CommentAuthor, deck, author.ProviderId, text => author.ProviderId = text);
        }

        foreach (Section section in _presentation.SectionsOrNull ?? Enumerable.Empty<Section>())
        {
            Add(PiiPlace.Name, RefOf(section, deck), section.Name, text => section.Name = text);
        }

        foreach (CustomShow show in _presentation.CustomShowsOrNull ?? Enumerable.Empty<CustomShow>())
        {
            Add(PiiPlace.Name, deck, show.Name, text => show.Name = text);
        }

        foreach (TableStyle style in _presentation.TableStylesOrNull ?? Enumerable.Empty<TableStyle>())
        {
            Add(PiiPlace.Name, deck, style.Name, text => style.Name = text);
        }

        foreach (SlideMaster master in _presentation.Masters)
        {
            if (master.ThemeOrNull is not { } theme)
            {
                continue;
            }

            ElementRef? reference = RefOf(master, deck);
            Add(PiiPlace.Name, reference, theme.Name, text => theme.Name = text);
            Add(PiiPlace.Name, reference, theme.Colors.Name, text => theme.Colors.Name = text);
            Add(PiiPlace.Name, reference, theme.Fonts.Name, text => theme.Fonts.Name = text);
            Add(PiiPlace.Name, reference, theme.Formats.Name, text => theme.Formats.Name = text);
        }

        AddCustomData(_presentation.ExistingCustomData, deck);
        AddProperties(deck);
        foreach (CustomXmlPart part in _presentation.ExistingCustomXmlParts ?? Enumerable.Empty<CustomXmlPart>())
        {
            string xml;
            try
            {
                xml = part.GetXml();
            }
            catch (Exception exception) when (exception is DecoderFallbackException or NotSupportedException or InvalidOperationException && exception is not ObjectDisposedException)
            {
                Uncovered.Add(new UncoveredPlace(PiiPlace.CustomXml, PiiNotCoveredReason.NotExamined, deck, null));
                continue;
            }

            AddMarkup(xml, isValue: false, PiiPlace.CustomXml, deck, null, markup =>
            {
                part.SetXml(markup.Write());
                return true;
            });
        }
    }

    private void AddProperties(ElementRef deck)
    {
        if (_presentation.ExistingProperties is not { } properties)
        {
            return;
        }

        CoreProperties core = properties.Core;
        ExtendedProperties extended = properties.Extended;
        const PiiPlace Place = PiiPlace.DocumentProperties;
        Add(Place, deck, core.Title, text => core.Title = text);
        Add(Place, deck, core.Subject, text => core.Subject = text);
        Add(Place, deck, core.Creator, text => core.Creator = text);
        Add(Place, deck, core.Keywords, text => core.Keywords = text);
        Add(Place, deck, core.Description, text => core.Description = text);
        Add(Place, deck, core.Category, text => core.Category = text);
        Add(Place, deck, core.ContentStatus, text => core.ContentStatus = text);
        Add(Place, deck, core.ContentType, text => core.ContentType = text);
        Add(Place, deck, core.Identifier, text => core.Identifier = text);
        Add(Place, deck, core.Version, text => core.Version = text);
        Add(Place, deck, core.LastModifiedBy, text => core.LastModifiedBy = text);
        Add(Place, deck, extended.Company, text => extended.Company = text);
        Add(Place, deck, extended.Manager, text => extended.Manager = text);
        Add(Place, deck, extended.Template, text => extended.Template = text);
        Add(Place, deck, extended.HyperlinkBase, text => extended.HyperlinkBase = text);
        for (int i = 0; i < extended.TitlesOfParts.Count; i++)
        {
            int index = i;
            Add(Place, deck, extended.TitlesOfParts[i], text =>
            {
                string[] titles = [.. extended.TitlesOfParts];
                titles[index] = text;
                extended.SetTitlesOfParts(titles);
            });
        }

        foreach (CustomProperty property in properties.Custom.ToArray())
        {
            AddCustomProperty(properties.Custom, property, deck);
        }
    }

    private void AddCustomProperty(CustomPropertyCollection owner, CustomProperty property, ElementRef deck)
    {
        const PiiPlace Place = PiiPlace.CustomProperties;
        CustomProperty current = property;
        if (property.Value.TryGet(out string? text))
        {
            Add(Place, deck, text, value => current.Value = PropertyValue.From(value));
        }
        else if (property.Value.TryGetRaw(out string? xml))
        {
            AddMarkup(xml, isValue: false, Place, deck, null, markup =>
            {
                current.Value = PropertyValue.FromRaw(markup.Write());
                return true;
            });
        }
        else if (property.Value.TryGet(out decimal number))
        {
            // A number that holds, for example, a card number becomes a text.
            Add(Place, deck, number.ToString(CultureInfo.InvariantCulture), value => current.Value = PropertyValue.From(value));
        }

        Add(Place, deck, property.LinkTarget, value => current.LinkTarget = value);
        Add(Place, deck, property.Name, value =>
        {
            if (owner.Contains(value))
            {
                throw new ArgumentException("The name is taken.", nameof(property));
            }

            (PropertyValue kept, string? link) = (current.Value, current.LinkTarget);
            _ = owner.Remove(current.Name);
            current = owner.Set(value, kept);
            current.LinkTarget = link;
        });
    }

    private void AddPreserved()
    {
        var seen = new HashSet<ModelNode>(ReferenceEqualityComparer.Instance);
        foreach (ModelNode holder in _presentation.GetPreservedHolders())
        {
            AddPreserved(holder, seen);
        }

        foreach (SlideBase page in ImageUsageTracker.EnumeratePages(_presentation))
        {
            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape is ChartFrame { ChartIfRead: { } chart })
                {
                    foreach (ModelNode holder in chart.PreservedHolders)
                    {
                        AddPreserved(holder, seen);
                    }
                }
            }
        }
    }

    private void AddPreserved(ModelNode holder, HashSet<ModelNode> seen)
    {
        if (holder.PreservedOrNull is not { Count: > 0 } content || !seen.Add(holder))
        {
            return;
        }

        ElementRef? reference = null;
        for (ModelNode? node = holder; node is not null && reference is null; node = node.Parent)
        {
            reference = RefOf(node, null);
        }

        foreach (PreservedPayload payload in content.SnapshotPayloads())
        {
            if (payload.Text is not { } text)
            {
                Uncovered.Add(new UncoveredPlace(PiiPlace.PreservedContent, PiiNotCoveredReason.NotExamined, reference, null));
                continue;
            }

            AddMarkup(text, payload.Kind == PreservedKind.Attribute, PiiPlace.PreservedContent, reference, null, markup => content.Replace(
                payload,
                payload.WithText(markup.Write(), payload.RelationshipReferences.Select(place => place with { ValueStart = markup.Map(place.ValueStart) }))));
        }
    }

    // What the model holds and no detector reads. A search of the saved file lists the same things by their part names.
    private void AddAssets()
    {
        ElementRef deck = ElementRef.Deck;
        AddAll(PiiPlace.Image, _presentation.ImagesOrNull?.Count ?? 0);
        AddAll(PiiPlace.Media, _presentation.MediaOrNull?.Count ?? 0);
        AddAll(PiiPlace.Font, _presentation.EmbeddedFontList.Count);

        // A project that nobody has opened is there as it was in the file; it is not opened only to say so.
        AddAll(PiiPlace.Macro, _presentation.IsVbaProjectUntouched || _presentation.VbaProject is not null ? 1 : 0);

        void AddAll(PiiPlace place, int count)
        {
            for (int i = 0; i < count; i++)
            {
                Uncovered.Add(new UncoveredPlace(place, PiiNotCoveredReason.NotExamined, deck, null));
            }
        }
    }

    // The parts that no model holds: preserved ones, and those that could not be read.
    private void AddParts()
    {
        var names = new SortedSet<PartName>(Comparer<PartName>.Create(static (left, right) => string.CompareOrdinal(left.Value, right.Value)));
        if (_presentation.PreservedPartsOrNull is { } preserved)
        {
            // The redactor reads the operation log on its own, and removes it.
            HashSet<PartName> logs = [.. EmbeddedOperationLogPart.Find(_presentation).Select(static part => part.Name)];
            foreach (PreservedPart part in preserved.Parts.Where(part => !logs.Contains(part.Name)))
            {
                AddPart(part.Name, part.ContentType, part.OpenRead, names);
            }
        }

        if (_presentation.SourcePackage is not { } source)
        {
            return;
        }

        foreach (Relationship relationship in source.Content.Tracker?.PackageRelationships ?? [])
        {
            if (CommentPartsWiring.KindOf(relationship) == PartKind.Thumbnail && relationship.ResolvedTarget is { } thumbnail && !_presentation.IsPreservedPartRemoved(thumbnail))
            {
                Thumbnails.Add(thumbnail);
            }
        }

        // The addresses that only kept content leads to; those of the model are there already.
        foreach (SourcePart part in source.Content.Tracker?.Parts ?? [])
        {
            foreach (Relationship relationship in part.Relationships.Select(_presentation.WithReplacedTarget))
            {
                if (relationship.TargetMode == TargetMode.External && _addresses.Add(relationship.Target))
                {
                    var address = MarkupText.ReadAddress(relationship.Target);
                    string old = relationship.Target;
                    var unit = new MarkupUnit(address, changed =>
                    {
                        _presentation.ReplaceLinkTarget(old, changed.Write());
                        return true;
                    });
                    Sources.AddRange(address.Segments.Select(segment => new MarkupTextSource(PiiPlace.Hyperlink, null, part.Name.Value, segment, unit)));
                }
            }
        }

        foreach (PartName name in source.Content.KeptRaw)
        {
            if (source.Package.GetPart(name) is { } part)
            {
                AddPart(name, part.ContentType, part.OpenRead, names);
            }
        }
    }

    private void AddPart(PartName name, string contentType, Func<Stream> open, SortedSet<PartName> seen)
    {
        _cancellation.ThrowIfCancellationRequested();
        if (_presentation.IsPreservedPartRemoved(name) || !seen.Add(name))
        {
            return;
        }

        byte[] bytes;
        using (Stream stream = _presentation.FindReplacedPart(name)?.OpenRead() ?? open())
        using (var content = new MemoryStream())
        {
            stream.CopyTo(content);
            bytes = content.ToArray();
        }

        if (NestedPackage.IsPackage(bytes))
        {
            _ = NestedPackage.Read(
                bytes,
                PiiPlace.PreservedContent,
                null,
                name.Value,
                changed =>
                {
                    _presentation.ReplacePreservedPart(name, changed);
                    return true;
                },
                Sources,
                Uncovered,
                _cancellation);
        }
        else if (!PackageContent.IsMarkup(name.Value) && !contentType.EndsWith("xml", StringComparison.OrdinalIgnoreCase))
        {
            if (bytes.Length > 0)
            {
                Uncovered.Add(new UncoveredPlace(PackageContent.Classify(name.Value), PiiNotCoveredReason.NotExamined, null, name.Value));
            }
        }
        else if (!MarkupBytes.TryRead(bytes, out string text, out Encoding encoding))
        {
            Uncovered.Add(new UncoveredPlace(PiiPlace.PackagePart, PiiNotCoveredReason.NotExamined, null, name.Value));
        }
        else
        {
            AddMarkup(text, isValue: false, PiiPlace.PreservedContent, null, name.Value, markup =>
            {
                _presentation.ReplacePreservedPart(name, MarkupBytes.Write(markup.Write(), encoding));
                return true;
            });
        }
    }

    private void Add(PiiPlace place, ElementRef? reference, string? text, Action<string> set, RedactionUnit? unit = null)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Sources.Add(new ObjectTextSource(place, reference, null, text, [new TextPiece(0, text.Length, set)]) { Unit = unit });
        }
    }

    private void AddBlocked(PiiPlace place, ElementRef? reference, string? text, PiiNotCoveredReason reason)
    {
        if (!string.IsNullOrEmpty(text))
        {
            Sources.Add(new ObjectTextSource(place, reference, null, text, []) { Blocked = reason });
        }
    }

    private void AddMarkup(string text, bool isValue, PiiPlace place, ElementRef? reference, string? partName, Func<MarkupText, bool> commit)
    {
        var markup = MarkupText.Read(text, isValue);
        if (!markup.IsComplete)
        {
            Uncovered.Add(new UncoveredPlace(place, PiiNotCoveredReason.NotExamined, reference, partName));
        }

        var unit = new MarkupUnit(markup, commit);
        foreach (MarkupSegment segment in markup.Segments)
        {
            Sources.Add(new MarkupTextSource(place, reference, partName, segment, unit));
        }
    }

    private byte[] ReadBlob(BlobId id)
    {
        using Stream stream = _presentation.Blobs.Get(id).OpenRead();
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }

    private static ElementRef? RefOf(object node, ElementRef? fallback)
    {
        return ElementRef.TryOf(node, out ElementRef? reference) ? reference : fallback;
    }

    private sealed class LinkUnit(Presentation presentation, ModelNode container, HyperlinkTrigger trigger, Hyperlink link, RedactionUnit? owner) : RedactionUnit
    {
        public List<(string Old, MarkupText New)> Addresses { get; } = [];

        public List<string> Texts { get; } = [];

        public override bool Commit()
        {
            int address = 0;
            int text = 0;
            HyperlinkQuery.SetSlot(container, trigger, link.Rewrite(_ => Addresses[address++].New.Write(), _ => Texts[text++]));

            // Markup that is kept as it was read can lead to the same address by its relationship.
            foreach ((string old, MarkupText target) in Addresses)
            {
                if (target.Write() is var changed && !string.Equals(changed, old, StringComparison.Ordinal))
                {
                    presentation.ReplaceLinkTarget(old, changed);
                }
            }

            return owner?.Commit() ?? true;
        }
    }

    private sealed class DiagramUnit(SmartArtDiagram diagram, ISmartArtLayoutService? layout, CancellationToken cancellationToken) : RedactionUnit
    {
        public override bool Commit()
        {
            // Without the old drawing first, so that nothing of it stays when the service cannot make a new one.
            diagram.RemoveDrawing();
            _ = layout is not null && diagram.TryRefreshDrawing(layout, out _, cancellationToken);
            return true;
        }
    }
}
