// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;

namespace PowerSharp.Diffing;

// Comments, sections and what the deck has itself.
internal sealed partial class MergeApplier
{
    private static readonly (string Name, Func<CoreProperties, string?> Get, Action<CoreProperties, string?> Set)[] s_core =
    [
        ("title", static core => core.Title, static (core, value) => core.Title = value),
        ("subject", static core => core.Subject, static (core, value) => core.Subject = value),
        ("creator", static core => core.Creator, static (core, value) => core.Creator = value),
        ("keywords", static core => core.Keywords, static (core, value) => core.Keywords = value),
        ("description", static core => core.Description, static (core, value) => core.Description = value),
        ("category", static core => core.Category, static (core, value) => core.Category = value),
        ("contentStatus", static core => core.ContentStatus, static (core, value) => core.ContentStatus = value),
        ("language", static core => core.Language, static (core, value) => core.Language = value),
    ];

    private static readonly (string Name, Func<Comment, object?> Get, Action<Comment, Comment> Copy)[] s_comment =
    [
        ("text", static comment => comment.Text, static (to, from) => to.Text = from.Text),
        ("status", static comment => comment.Status, static (to, from) => to.Status = from.Status),
        ("title", static comment => comment.Title, static (to, from) => to.Title = from.Title),
        ("assignedTo", static comment => comment.AssignedTo, static (to, from) => to.AssignedTo = from.AssignedTo),
        ("startDate", static comment => comment.StartDate, static (to, from) => to.StartDate = from.StartDate),
        ("dueDate", static comment => comment.DueDate, static (to, from) => to.DueDate = from.DueDate),
        ("complete", static comment => comment.Complete, static (to, from) => to.Complete = from.Complete),
        ("position", static comment => comment.Position, static (to, from) => to.Position = from.Position),
    ];

    private void MergeDeck()
    {
        CoreProperties was = BaseDeck.Properties.Core;
        CoreProperties own = _merged.Properties.Core;
        CoreProperties theirs = _theirsDeck.Properties.Core;
        var place = new MergePlace(DiffElementKind.Properties, ElementRef.Deck, ElementRef.Deck, ElementRef.Deck);
        foreach ((string name, Func<CoreProperties, string?> get, Action<CoreProperties, string?> set) in s_core)
        {
            if (Takes(place, name, get(was), get(own), get(theirs)))
            {
                set(own, get(theirs));
            }
        }

        MergeSections();

        // Everything else that a deck has, such as the size of its slides. The merge does not carry it over, so a change of theirs is a conflict unless ours has the same.
        IReadOnlyDictionary<string, string> old = _savedBase.DeckProperties();
        IReadOnlyDictionary<string, string> mine = _savedOurs.DeckProperties();
        IReadOnlyDictionary<string, string> other = _savedTheirs.DeckProperties();
        foreach (string name in old.Keys.Union(other.Keys).Order(StringComparer.Ordinal))
        {
            string? a = old.GetValueOrDefault(name);
            string? b = mine.GetValueOrDefault(name);
            string? c = other.GetValueOrDefault(name);
            if (ConflictResolver.Decide(a, b, c) != MergeDecision.Keep && !IsMadeByMerge(name, a))
            {
                _conflicts.Refuse(place, name.TrimStart('@'), Shorten(a), Shorten(b), Shorten(c));
            }
        }
    }

    // The first notes bring their master along, and the styles of tables come with the tables.
    private bool IsMadeByMerge(string name, string? was)
    {
        return name switch
        {
            "notesMaster" => was is null && _merged.NotesMaster is not null,
            "tableStyles" => _theirsDeck.TableStyles.All(style => BaseDeck.TableStyles.Any(old => old.StyleId == style.StyleId) || _merged.TableStyles.Any(own => own.StyleId == style.StyleId)),
            _ => false,
        };
    }

    private void MergeSections()
    {
        Section[] was = [.. BaseDeck.Sections];
        Section[] theirs = [.. _theirsDeck.Sections];
        foreach (Section other in theirs)
        {
            // The IDs of new sections are counted, so two sections that both sides added may have the same one.
            Section? section = Same(was, other);
            if (Same(_merged.Sections, other) is { } own && Takes(PlaceOf(DiffElementKind.Section, section, own, other), "name", section?.Name, own.Name, other.Name))
            {
                own.Name = other.Name;
            }
        }

        // Where the sections begin, by the slides that the base has.
        string a = Layout(was, static slide => slide);
        string c = Layout(theirs, slide => BaseDeck.Slides.FirstOrDefault(old => _theirs.Find(old) == slide));
        if (a == c)
        {
            return;
        }

        string b = Layout(_merged.Sections, slide => BaseDeck.Slides.FirstOrDefault(old => _ours.Find(old) == slide));
        if (b == c)
        {
            return;
        }

        var place = new MergePlace(DiffElementKind.Section, ElementRef.Deck, ElementRef.Deck, ElementRef.Deck);
        bool hasZooms = _merged.Slides.Any(static slide => slide.Shapes.Descendants().Any(static shape => shape is PowerSharp.Objects.SectionZoomFrame or PowerSharp.Objects.SummaryZoomFrame));
        if (a != b && _conflicts.Add(place, "sections", ChangeSink.Quote(a), ChangeSink.Quote(b), ChangeSink.Quote(c), canCopy: false) != MergeResolution.Theirs)
        {
            return;
        }

        if (hasZooms)
        {
            _conflicts.Refuse(place, "sections", ChangeSink.Quote(a), ChangeSink.Quote(b), ChangeSink.Quote(c));
            return;
        }

        var names = _merged.Sections.ToDictionary(static section => section.Id, static section => section.Name);
        var ids = new Dictionary<Section, Guid>(ReferenceEqualityComparer.Instance);
        _merged.Sections.Clear();
        foreach (Section section in theirs)
        {
            // The name is decided above, and may be the one of ours.
            string name = names.GetValueOrDefault(section.Id) ?? section.Name;
            Slide? first = section.Slides.Select(slide => _copies.GetValueOrDefault(slide)).FirstOrDefault(static slide => slide is { Index: >= 0 });
            if (first is not null && (_merged.Sections.Count > 0 || first.Index == 0 || section.FirstSlide?.Index != 0))
            {
                ids.Add(_merged.Sections.Add(name, first), section.Id);
            }
            else if (first is not null)
            {
                // The first section holds the slides of ours in front of it too.
                ids.Add(_merged.Sections.Add(name, _merged.Slides[0]), section.Id);
            }
            else
            {
                ids.Add(_merged.Sections.Append(name), section.Id);
            }
        }

        // A section stays the same one, so that a later diff or merge knows it.
        _merged.Sections.Reidentify([.. _merged.Sections.Select(section => ids.GetValueOrDefault(section, section.Id))], names.Keys);

        static Section? Same(IEnumerable<Section> sections, Section section)
        {
            return sections.FirstOrDefault(other => other.Id == section.Id);
        }

        static string Layout(IEnumerable<Section> sections, Func<Slide, Slide?> baseOf)
        {
            return string.Join("; ", sections.Select(section => section.Id.ToString("B") + " " + string.Join(',', section.Slides.Select(baseOf).OfType<Slide>().Select(static slide => ElementRef.Of(slide).ToString()))));
        }
    }

    private void MergeComments(Slide ancestor, Slide own, Slide theirs)
    {
        string? was = _savedBase.Find(ancestor)?.Properties.GetValueOrDefault("comments");
        string? now = _savedOurs.Find(own)?.Properties.GetValueOrDefault("comments");
        string? other = _savedTheirs.Find(theirs)?.Properties.GetValueOrDefault("comments");
        switch (ConflictResolver.Decide(was, now, other))
        {
            case MergeDecision.Keep:
                return;
            case MergeDecision.Take:
                foreach (Comment comment in own.Comments.ToArray())
                {
                    comment.Remove();
                }

                _references.CopyComments(theirs, own);
                return;
            default:
                break;
        }

        Dictionary<Comment, Comment> mine = CommentMatcher.Match(ancestor.Comments, own.Comments);
        Dictionary<Comment, Comment> others = CommentMatcher.Match(ancestor.Comments, theirs.Comments);
        Comment[] added = [.. own.Comments.Except(mine.Values)];
        foreach (Comment comment in ancestor.Comments.ToArray())
        {
            Comment? ours = mine.GetValueOrDefault(comment);
            Comment? another = others.GetValueOrDefault(comment);
            if (ours is not null && another is not null)
            {
                MergeComment(comment, ours, another);
            }
            else if (ours is not null && (!IsEdited(comment, ours) || Deleted(comment, ours, null) == MergeResolution.Theirs))
            {
                ours.Remove();
            }
            else if (another is not null && ours is null && IsEdited(comment, another) && Deleted(comment, null, another) == MergeResolution.Theirs)
            {
                _references.CopyComment(another, own);
            }
        }

        foreach (Comment comment in theirs.Comments.Except(others.Values).ToArray())
        {
            if (!added.Any(twin => !IsEdited(twin, comment) && twin.Author.Name == comment.Author.Name && twin.Created == comment.Created))
            {
                _references.CopyComment(comment, own);
            }
        }

        MergeResolution Deleted(Comment comment, Comment? ours, Comment? another)
        {
            return _conflicts.AddDeletion(PlaceOf(DiffElementKind.Comment, comment, ours, another), ChangeSink.Quote(comment.Text), ChangeSink.Quote((ours ?? another)!.Text));
        }
    }

    private static bool IsEdited(Comment was, Comment now)
    {
        return s_comment.Any(property => !Equals(property.Get(was), property.Get(now)))
            || was.Replies.Count != now.Replies.Count
            || was.Replies.Zip(now.Replies).Any(static pair => IsEdited(pair.First, pair.Second));
    }

    private void MergeComment(Comment was, Comment own, Comment theirs)
    {
        foreach ((string name, Func<Comment, object?> get, Action<Comment, Comment> copy) in s_comment)
        {
            MergeDecision decision = ConflictResolver.Decide(get(was), get(own), get(theirs));
            if (decision == MergeDecision.Take
                || (decision == MergeDecision.Conflict && _conflicts.Add(PlaceOf(DiffElementKind.Comment, was, own, theirs), name, Quote(get(was)), Quote(get(own)), Quote(get(theirs))) == MergeResolution.Theirs))
            {
                copy(own, theirs);
            }
        }

        // Replies are only ever added at the end; another change of theirs to them is a conflict.
        int count = was.Replies.Count;
        if (theirs.Replies.Count < count || was.Replies.Zip(theirs.Replies).Any(static pair => IsEdited(pair.First, pair.Second)))
        {
            _conflicts.Refuse(PlaceOf(DiffElementKind.Comment, was, own, theirs), "replies", Replies(was), Replies(own), Replies(theirs));
            return;
        }

        foreach (Comment reply in theirs.Replies.Skip(count))
        {
            if (!own.Replies.Skip(count).Any(added => added.Text == reply.Text && added.Author.Name == reply.Author.Name))
            {
                _references.CopyReply(reply, own);
            }
        }

        static JsonElement Replies(Comment comment)
        {
            return ChangeSink.Quote(string.Join('\n', comment.Replies.Select(static reply => reply.Text)));
        }

        static JsonElement Quote(object? value)
        {
            return ChangeSink.Quote(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
