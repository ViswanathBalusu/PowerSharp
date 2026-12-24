// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.DeckAsCode;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Diffing;

// The shapes of a page.
internal sealed partial class MergeApplier
{
    private const string DrawingMl = "http://schemas.openxmlformats.org/drawingml/2006/main";

    private void MergeShapes(PagePair pair)
    {
        ReAddDeleted(pair);
        AddNew(pair);
        foreach (Shape shape in pair.Ours.Base)
        {
            if (pair.Ours.SideOf(shape) is { } own && pair.Theirs.SideOf(shape) is { } theirs)
            {
                MergeShape(pair, shape, own, theirs);
            }
        }

        PlaceShapes(pair);
        RemoveDeleted(pair);
        ConnectEnds(pair);
    }

    // Ours removed what theirs edited.
    private void ReAddDeleted(PagePair pair)
    {
        foreach (Shape shape in pair.Ours.Base)
        {
            if (pair.Ours.SideOf(shape) is null
                && pair.Theirs.SideOf(shape) is { } theirs
                && Text(pair.Was, shape) != Text(pair.Other, theirs)
                && pair.OwnOf(theirs) is null
                && _conflicts.AddDeletion(PlaceOf(DiffElementKind.Shape, shape, null, theirs), Describe(shape), Describe(theirs)) == MergeResolution.Theirs)
            {
                _ = AddShape(pair, theirs, []);
            }
        }
    }

    private void AddNew(PagePair pair)
    {
        foreach (Shape shape in pair.Theirs.Side)
        {
            // A shape in a new group comes with the group.
            if (pair.Theirs.BaseOf(shape) is null && pair.OwnOf(shape) is null)
            {
                Shape[] known = shape is GroupShape ? [.. ShapeCollection.ListSubtrees([shape]).Where(inside => pair.OwnOf(inside) is not null)] : [];
                _ = AddShape(pair, shape, known);
            }
        }
    }

    // Copies a shape of theirs with what is in it. The merged deck has the known ones already, which only move into the new group.
    private Shape? AddShape(PagePair pair, Shape source, Shape[] known)
    {
        ShapeCollection target = CollectionOf(pair, source.ParentGroup);
        Shape copy;
        try
        {
            copy = target.InsertClone(target.Count, source, null, new ShapeCopyOptions(), _importer);
        }
        catch (InvalidOperationException)
        {
            _conflicts.Refuse(PlaceOf(DiffElementKind.Shape, pair.Theirs.BaseOf(source), null, source), MergeConflict.Existence, Describe(pair.Theirs.BaseOf(source)), ChangeSink.Quote(null), Describe(source));
            return null;
        }

        List<Shape> sources = ShapeCollection.ListSubtrees([source]);
        List<Shape> copies = ShapeCollection.ListSubtrees([copy]);
        var doubles = new List<Shape>();
        var pairs = new List<(Shape Source, Shape Copy)>();
        for (int i = 0; i < sources.Count; i++)
        {
            if (Array.IndexOf(known, sources[i]) >= 0)
            {
                doubles.Add(copies[i]);
                continue;
            }

            pairs.Add((sources[i], copies[i]));
            pair.Know(sources[i], copies[i]);
            if (copies[i] is Connector own)
            {
                pair.Connectors.Add((own, (Connector)sources[i]));
            }
        }

        foreach (Shape twice in doubles)
        {
            _ = twice.ParentCollection?.Remove(twice);
        }

        _ids.Settle(pairs, pair.Own.Shapes);
        foreach ((Shape from, Shape to) in pairs)
        {
            _checks.Add(new Check(pair.Theirs.BaseOf(from), to, from, null, pair.Own, pair.Their));
        }

        return copy;
    }

    private static ShapeCollection CollectionOf(PagePair pair, GroupShape? theirGroup)
    {
        // A group that ours removed is replaced by the page.
        return pair.OwnOf(theirGroup) is GroupShape { Tree: not null } group ? group.Shapes : pair.Own.Shapes.Shapes;
    }

    private void MergeShape(PagePair pair, Shape ancestor, Shape own, Shape theirs)
    {
        string? was = Text(pair.Was, ancestor);
        string? now = Text(pair.Now, own);
        string? other = Text(pair.Other, theirs);
        switch (ConflictResolver.Decide(was, now, other))
        {
            case MergeDecision.Take when own is not GroupShape && Replace(pair, ancestor, own, theirs):
                return;
            case MergeDecision.Take:
                MergeProperties(pair, ancestor, own, theirs);
                _checks.Add(new Check(ancestor, own, theirs, null, pair.Own, pair.Their));
                return;
            case MergeDecision.Conflict:
                break;
            default:
                return;
        }

        _ = _bothChanged.Add(ancestor);
        int before = _conflicts.Conflicts.Count;
        if (_residues.Contains(ancestor))
        {
            MergePlace place = PlaceOf(DiffElementKind.Shape, ancestor, own, theirs);
            MergeResolution resolution = _conflicts.Add(place, MergeConflict.Content, Describe(ancestor), Describe(own), Describe(theirs), canCopy: own is not GroupShape);
            if (resolution == MergeResolution.Theirs)
            {
                if (own is not GroupShape && Replace(pair, ancestor, own, theirs))
                {
                    return;
                }

                _conflicts.Refuse(place, MergeConflict.Content, Describe(ancestor), Describe(own), Describe(theirs));
            }
        }

        MergeProperties(pair, ancestor, own, theirs);
        if (_conflicts.Conflicts.Skip(before).Any(static conflict => conflict.Resolution == MergeResolution.Both))
        {
            KeepCopy(pair, own, theirs);
        }
    }

    private void KeepCopy(PagePair pair, Shape own, Shape theirs)
    {
        ShapeCollection siblings = own.ParentCollection!;
        try
        {
            Shape copy = siblings.InsertClone(siblings.IndexOf(own) + 1, theirs, null, new ShapeCopyOptions(), _importer);
            copy.Name = theirs.Name + Suffix;
            if (copy is Connector connector)
            {
                pair.Connectors.Add((connector, (Connector)theirs));
            }
        }
        catch (InvalidOperationException)
        {
            _conflicts.Refuse(PlaceOf(DiffElementKind.Shape, pair.Theirs.BaseOf(theirs), own, theirs), MergeConflict.Content, Describe(pair.Theirs.BaseOf(theirs)), Describe(own), Describe(theirs));
        }
    }

    // Puts a copy of the shape of theirs in the place of ours, with the ID that comments, animations and connectors know.
    private bool Replace(PagePair pair, Shape ancestor, Shape own, Shape theirs)
    {
        ShapeTree tree = own.Tree!;
        ShapeCloner cloner;
        try
        {
            cloner = new ShapeCloner(_importer, theirs, tree);
        }
        catch (InvalidOperationException)
        {
            return false;
        }

        Shape copy = cloner.Root;
        (Connector Connector, ConnectionEnd? Start, ConnectionEnd? End)[] ends = [.. tree.Descendants().OfType<Connector>().Select(static connector => (connector, connector.Start, connector.End))];
        own.ParentCollection!.ReplaceKeepingId(own, copy);
        cloner.ApplyIdentity();
        copy.CreationId = own.CreationId;
        cloner.CopyKeptState();
        copy.Placeholder = theirs.Placeholder;
        copy.IsUserDrawn = theirs.IsUserDrawn;
        copy.DeclaredTransform = theirs.DeclaredTransform;
        foreach ((Connector connector, ConnectionEnd? start, ConnectionEnd? end) in ends)
        {
            connector.SetEndsAsRead(start, end);
        }

        pair.Know(theirs, copy);
        if (copy is Connector glued)
        {
            pair.Connectors.Add((glued, (Connector)theirs));
        }

        _checks.Add(new Check(ancestor, copy, theirs, null, pair.Own, pair.Their));
        return true;
    }

    // The ends of connectors that came from theirs lead to the counterparts of the shapes there.
    private void ConnectEnds(PagePair pair)
    {
        foreach ((Connector own, Connector theirs) in pair.Connectors)
        {
            if (own.Tree is null)
            {
                continue;
            }

            own.SetEndsAsRead(Map(theirs.Start), Map(theirs.End));
            var was = pair.Theirs.BaseOf(theirs) as Connector;
            Expect("start", was?.Start, own.Start, theirs.Start);
            Expect("end", was?.End, own.End, theirs.End);

            // An end that theirs glued to a shape that ours removed.
            void Expect(string property, ConnectionEnd? before, ConnectionEnd? now, ConnectionEnd? other)
            {
                if (now is null && other is not null && before != other)
                {
                    _conflicts.Refuse(PlaceOf(DiffElementKind.Shape, was, own, theirs), property, EndOf(before), EndOf(now), EndOf(other));
                }
            }
        }

        static JsonElement EndOf(ConnectionEnd? end)
        {
            return ChangeSink.Quote(end is { } glue ? "shape:" + Number((int)glue.ShapeId) + " site " + Number(glue.SiteIndex) : null);
        }

        ConnectionEnd? Map(ConnectionEnd? end)
        {
            return end is { } glue && pair.Their.Shapes.FindById(glue.ShapeId) is { } target && pair.OwnOf(target) is { Tree: not null } own ? new ConnectionEnd(own.Id, glue.SiteIndex) : null;
        }
    }

    // Shapes that theirs added or moved go in front of the one that they follow there.
    private void PlaceShapes(PagePair pair)
    {
        foreach (Shape shape in pair.Theirs.Side)
        {
            if (pair.OwnOf(shape) is not { Tree: not null } own)
            {
                continue;
            }

            Shape? ancestor = pair.Theirs.BaseOf(shape);
            bool isNew = ancestor is null || pair.Ours.SideOf(ancestor) is null;
            if (!isNew && !pair.Theirs.IsMoved(ancestor!))
            {
                continue;
            }

            ShapeCollection target = CollectionOf(pair, shape.ParentGroup);
            Shape? previous = PreviousOf(pair, shape, target);
            int index = previous is null ? 0 : target.IndexOf(previous) + 1;
            if (ReferenceEquals(own.ParentCollection, target))
            {
                int current = target.IndexOf(own);
                index = current < index ? index - 1 : index;
                if (index == current)
                {
                    continue;
                }
            }

            if (!isNew && pair.Ours.IsMoved(ancestor!)
                && _conflicts.Add(PlaceOf(DiffElementKind.Shape, ancestor, own, shape), "index", IndexOf(ancestor!), IndexOf(own), IndexOf(shape), canCopy: false) != MergeResolution.Theirs)
            {
                continue;
            }

            try
            {
                own.MoveTo(target, index);
            }
            catch (InvalidOperationException)
            {
                _conflicts.Refuse(PlaceOf(DiffElementKind.Shape, ancestor, own, shape), "index", IndexOf(ancestor), IndexOf(own), IndexOf(shape));
            }
        }
    }

    private static JsonElement IndexOf(Shape? shape)
    {
        return shape?.ParentCollection is { } siblings ? JsonElement.Parse(Number(siblings.IndexOf(shape))) : ChangeSink.Quote(null);
    }

    private static Shape? PreviousOf(PagePair pair, Shape shape, ShapeCollection target)
    {
        ShapeCollection siblings = shape.ParentCollection!;
        for (int i = siblings.IndexOf(shape) - 1; i >= 0; i--)
        {
            if (pair.OwnOf(siblings[i]) is { } own && ReferenceEquals(own.ParentCollection, target))
            {
                return own;
            }
        }

        return null;
    }

    private void RemoveDeleted(PagePair pair)
    {
        foreach (Shape shape in pair.Ours.Base)
        {
            if (pair.Theirs.SideOf(shape) is not null || pair.Ours.SideOf(shape) is not { ParentCollection: { } siblings } own)
            {
                continue;
            }

            // What theirs kept has left the group by now, so what is still in it was removed too or is new in ours.
            bool isEdited = ShapeCollection.ListSubtrees([own]).Any(inside => pair.Ours.BaseOf(inside) is not { } was || Text(pair.Was, was) != Text(pair.Now, inside));
            if (!isEdited || _conflicts.AddDeletion(PlaceOf(DiffElementKind.Shape, shape, own, null), Describe(shape), Describe(own)) == MergeResolution.Theirs)
            {
                _ = siblings.Remove(own);
            }
        }
    }

    // Decides each property of a shape on its own.
    private void MergeProperties(PagePair pair, Shape ancestor, Shape own, Shape theirs)
    {
        MergePlace place = PlaceOf(DiffElementKind.Shape, ancestor, own, theirs);
        Shape? source = null;
        foreach (ShapeProperty property in ShapeProperty.All)
        {
            object? was = property.Get(ancestor);
            object? now = property.Get(own);
            object? other = property.Get(theirs);
            switch (ConflictResolver.Decide(was, now, other))
            {
                case MergeDecision.Take:
                    break;
                case MergeDecision.Conflict when _conflicts.Add(
                    place, property.Path, ChangeSink.Quote(property.ValueOf(ancestor)), ChangeSink.Quote(property.ValueOf(own)), ChangeSink.Quote(property.ValueOf(theirs)), canCopy: own is not GroupShape) == MergeResolution.Theirs:
                    break;
                default:
                    continue;
            }

            source ??= Import(own, theirs);
            if (source is not null)
            {
                property.Copy(own, source);
            }
        }

        if (ancestor is ITextBodyOwner a && own is ITextBodyOwner b && theirs is ITextBodyOwner c)
        {
            MergeText(pair, place, a, b, c, ancestor, own, theirs, () => (source ??= Import(own, theirs)) as ITextBodyOwner);
        }
        else if (ancestor is Table oldTable && own is Table ownTable && theirs is Table theirTable)
        {
            MergeTable(pair, place, oldTable, ownTable, theirTable, () => (source ??= Import(own, theirs)) as Table);
        }
    }

    // A copy of the shape of theirs in no tree, whose images and links are those of the merged deck. Without one, the check after the merge finds what is missing.
    private Shape? Import(Shape own, Shape theirs)
    {
        try
        {
            return new ShapeCloner(_importer, theirs, own.Tree!).Root;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private void MergeText(PagePair pair, MergePlace place, ITextBodyOwner ancestor, ITextBodyOwner own, ITextBodyOwner theirs, Shape was, Shape now, Shape other, Func<ITextBodyOwner?> import)
    {
        if (ancestor.TextBody is not { } old || own.TextBody is not { } mine || theirs.TextBody is not { } another)
        {
            return;
        }

        MergePlace text = place with { Kind = DiffElementKind.Text };
        foreach (BodyProperty property in BodyProperty.All)
        {
            object? a = property.Get(old.Properties);
            object? b = property.Get(mine.Properties);
            object? c = property.Get(another.Properties);
            MergeDecision decision = ConflictResolver.Decide(a, b, c);
            if ((decision == MergeDecision.Take || (decision == MergeDecision.Conflict
                    && _conflicts.Add(text, property.Path, Quote(a), Quote(b), Quote(c)) == MergeResolution.Theirs))
                && import()?.TextBody is { } source)
            {
                property.Copy(mine.Properties, source.Properties);
            }
        }

        XElement[] oldMarkup = ParagraphsOf(Text(_savedBase.Find(pair.Ancestor), was));
        XElement[] ownMarkup = ParagraphsOf(Text(_savedOurs.Find(pair.Own), now));
        XElement[] theirMarkup = ParagraphsOf(Text(_savedTheirs.Find(pair.Their), other));
        if (oldMarkup.Length == old.Paragraphs.Count && ownMarkup.Length == mine.Paragraphs.Count && theirMarkup.Length == another.Paragraphs.Count)
        {
            MergeParagraphs(text, old, mine, another, oldMarkup, ownMarkup, theirMarkup, () => import()?.TextBody);
        }

        static JsonElement Quote(object? value)
        {
            return ChangeSink.Quote(Convert.ToString(value, CultureInfo.InvariantCulture));
        }
    }

    private static XElement[] ParagraphsOf(string? markup)
    {
        return markup is null ? [] : [.. MarkupText.Parse(markup).Elements().Where(static element => element.Name.LocalName == "txBody").Elements(XName.Get("p", DrawingMl))];
    }

    // The three-way merge of a list of paragraphs. The markup tells whether a side changed one, so that nothing that the model of the diff does not know is overwritten.
    private void MergeParagraphs(MergePlace place, TextBody was, TextBody own, TextBody theirs, XElement[] oldMarkup, XElement[] ownMarkup, XElement[] theirMarkup, Func<TextBody?> import)
    {
        DiffOptions options = DiffOptions.Default;
        Paragraph[] mine = [.. own.Paragraphs];
        int[] ownOf = PairsOf(was, own, options);
        int[] theirOf = PairsOf(was, theirs, options);
        int[] baseOfTheirs = new int[theirs.Paragraphs.Count];
        Array.Fill(baseOfTheirs, -1);
        for (int i = 0; i < theirOf.Length; i++)
        {
            if (theirOf[i] >= 0)
            {
                baseOfTheirs[theirOf[i]] = i;
            }
        }

        Paragraph? previous = null;
        for (int j = 0; j < baseOfTheirs.Length; j++)
        {
            int i = baseOfTheirs[j];
            Paragraph? counterpart = i >= 0 && ownOf[i] >= 0 ? mine[ownOf[i]] : null;
            if (i < 0)
            {
                // New in theirs, unless ours has the same one at the same place.
                int next = previous is null ? 0 : IndexOf(own, previous) + 1;
                if (next < own.Paragraphs.Count && Array.IndexOf(mine, own.Paragraphs[next]) is >= 0 and int k && Array.IndexOf(ownOf, k) < 0 && XNode.DeepEquals(ownMarkup[k], theirMarkup[j]))
                {
                    previous = own.Paragraphs[next];
                }
                else if (Copy(j) is { } added)
                {
                    previous = own.InsertParagraph(next, added);
                }

                continue;
            }

            bool isTheirs = !XNode.DeepEquals(oldMarkup[i], theirMarkup[j]);
            if (counterpart is null)
            {
                if (isTheirs && Conflict(i, null, theirs.Paragraphs[j]) != MergeResolution.Ours && Copy(j) is { } back)
                {
                    previous = own.InsertParagraph(previous is null ? 0 : IndexOf(own, previous) + 1, back);
                }

                continue;
            }

            previous = counterpart;
            if (!isTheirs || XNode.DeepEquals(ownMarkup[ownOf[i]], theirMarkup[j]))
            {
                continue;
            }

            if (XNode.DeepEquals(oldMarkup[i], ownMarkup[ownOf[i]]) || Conflict(i, counterpart, theirs.Paragraphs[j]) == MergeResolution.Theirs)
            {
                if (Copy(j) is { } changed)
                {
                    int index = IndexOf(own, counterpart);
                    previous = own.InsertParagraph(index, changed);
                    own.RemoveParagraphAt(index + 1);
                }
            }
        }

        for (int i = 0; i < theirOf.Length; i++)
        {
            if (theirOf[i] >= 0 || ownOf[i] < 0)
            {
                continue;
            }

            Paragraph gone = mine[ownOf[i]];
            if (own.Paragraphs.Count > 1 && (XNode.DeepEquals(oldMarkup[i], ownMarkup[ownOf[i]]) || Conflict(i, gone, null) == MergeResolution.Theirs))
            {
                own.RemoveParagraphAt(IndexOf(own, gone));
            }
        }

        Paragraph? Copy(int index)
        {
            return import()?.Paragraphs[index].Clone();
        }

        MergeResolution Conflict(int index, Paragraph? ours, Paragraph? other)
        {
            var reference = new MergePlace(place.Kind, RefOf(was.Paragraphs[index]), ours is null ? place.Ours : RefOf(ours), other is null ? place.Theirs : RefOf(other));
            return _conflicts.Add(reference, "text", ChangeSink.Quote(was.Paragraphs[index].Text), ChangeSink.Quote(ours?.Text), ChangeSink.Quote(other?.Text));
        }
    }

    private static int IndexOf(TextBody body, Paragraph paragraph)
    {
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            if (ReferenceEquals(body.Paragraphs[i], paragraph))
            {
                return i;
            }
        }

        return -1;
    }

    private static int[] PairsOf(TextBody before, TextBody after, DiffOptions options)
    {
        int[] pairs = new int[before.Paragraphs.Count];
        Array.Fill(pairs, -1);
        foreach ((int i, int j) in TextDetector.Pair(before.Paragraphs, after.Paragraphs, options))
        {
            if (i >= 0)
            {
                pairs[i] = j;
            }
        }

        return pairs;
    }

    // Cells are decided one by one when no side changed the rows and columns; other changes of both sides are found by the trial.
    private void MergeTable(PagePair pair, MergePlace place, Table was, Table own, Table theirs, Func<Table?> import)
    {
        (int, int) size = (was.Rows.Count, was.Columns.Count);
        if (size != (own.Rows.Count, own.Columns.Count) || size != (theirs.Rows.Count, theirs.Columns.Count))
        {
            return;
        }

        XElement[] oldCells = CellsOf(Text(_savedBase.Find(pair.Ancestor), was));
        XElement[] ownCells = CellsOf(Text(_savedOurs.Find(pair.Own), own));
        XElement[] theirCells = CellsOf(Text(_savedTheirs.Find(pair.Their), theirs));
        int count = size.Item1 * size.Item2;
        if (oldCells.Length != count || ownCells.Length != count || theirCells.Length != count)
        {
            return;
        }

        MergePlace table = place with { Kind = DiffElementKind.Table };
        for (int i = 0; i < count; i++)
        {
            (int row, int column) = (i / size.Item2, i % size.Item2);
            if (XNode.DeepEquals(oldCells[i], theirCells[i]) || XNode.DeepEquals(ownCells[i], theirCells[i]))
            {
                continue;
            }

            string path = string.Create(CultureInfo.InvariantCulture, $"rows[{row}].cells[{column}].text");
            if ((XNode.DeepEquals(oldCells[i], ownCells[i])
                    || _conflicts.Add(table, path, Quote(was), Quote(own), Quote(theirs)) == MergeResolution.Theirs)
                && import()?[row, column].TextBody is { } source)
            {
                TextBody body = own[row, column].EnsureTextBody();
                int old = body.Paragraphs.Count;
                foreach (Paragraph paragraph in source.Paragraphs)
                {
                    _ = body.AddParagraph(paragraph.Clone());
                }

                for (int k = 0; k < old; k++)
                {
                    body.RemoveParagraphAt(0);
                }
            }

            JsonElement Quote(Table side)
            {
                return ChangeSink.Quote(TableDetector.TextOf(side[row, column].TextBody));
            }
        }
    }

    private static XElement[] CellsOf(string? markup)
    {
        return markup is null ? [] : [.. MarkupText.Parse(markup).Descendants(XName.Get("tc", DrawingMl))];
    }
}
