// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Animation;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Transactions;

/// <summary>
/// The deck of <see cref="AllocatorRollbackTests"/>: it creates one element of any kind that gets an ID, removes elements, and lists every
/// element under each ID it has.
/// </summary>
internal sealed class AllocatorTestDeck : IDisposable
{
    private readonly Slide _home;
    private readonly SlideMaster _master;
    private readonly SlideLayout _layout;
    private readonly GroupShape _group = new();
    private readonly CommentAuthor _author;
    private readonly Comment _comment;
    private readonly Paragraph _paragraph;
    private readonly SlideTiming _timing;
    private readonly int _baseShapes;

    public AllocatorTestDeck()
    {
        Presentation = NewPresentation();
        (_master, _layout) = AddMasterAndLayout(Presentation);
        _home = AddSlide(Presentation);
        _paragraph = AddTextShape(_home, "Text").EnsureTextBody().AddParagraph("x");

        // A child that stays: removing the last child of a group removes the group (FR-SHP-207).
        _group.Shapes.Add(new TextShape());
        _home.Shapes.Shapes.Add(_group);
        _author = Presentation.CommentAuthors.Add("Ada", "A");
        _comment = _home.Comments.Add(_author, "first");
        _timing = _home.GetOrCreateTiming();
        _ = Presentation.Sections.Add("first", _home);
        _baseShapes = _home.Shapes.Shapes.Count;

        // Members that are created when they are first read, so that the dumps compare content.
        _ = Presentation.CustomShows;
        _ = Presentation.CustomXmlParts;
        _ = Presentation.Blobs;
        _ = _comment.Replies;
        _ = _home.CustomData;
        _ = _timing.Root.Timing.Children;
    }

    /// <summary>Gets the kinds that <see cref="Create"/> knows: one per allocator and per place that uses it.</summary>
    public static IReadOnlyList<string> Kinds { get; } =
        ["shape", "groupedShape", "layoutShape", "slide", "master", "layout", "section", "customShow", "comment", "reply", "author", "customXml", "field", "timeNode"];

    public Presentation Presentation { get; }

    public void Dispose()
    {
        Presentation.Dispose();
    }

    /// <summary>Adds one element and returns every ID that it and what it contains got.</summary>
    public string Create(string kind)
    {
        return Create(kind, out _);
    }

    /// <summary>Adds one element and returns every ID that it and what it contains got.</summary>
    public string Create(string kind, out object element)
    {
        var known = new HashSet<object>(Elements().Select(static pair => pair.Element), ReferenceEqualityComparer.Instance);
        element = Add(kind);
        return string.Join('+', Elements().Where(pair => !known.Contains(pair.Element)).Select(static pair => pair.Id));
    }

    /// <summary>Removes one of the elements that <see cref="Create(string)"/> added, chosen by <paramref name="pick"/>.</summary>
    public bool RemoveAny(int pick)
    {
        var candidates = new List<Action>();
        candidates.AddRange(_home.Shapes.Shapes.Skip(_baseShapes).Select(shape => (Action)(() => _home.Shapes.Shapes.Remove(shape))));
        candidates.AddRange(_group.Shapes.Skip(1).Select(shape => (Action)(() => _group.Shapes.Remove(shape))));
        candidates.AddRange(Presentation.Slides.Skip(1).Select(slide => (Action)(() => Presentation.Slides.DetachItem(slide))));
        candidates.AddRange(Presentation.Sections.Skip(1).Select(section => (Action)(() => Presentation.Sections.Remove(section))));
        candidates.AddRange(Presentation.CustomShows.Select(show => (Action)(() => Presentation.CustomShows.Remove(show))));
        candidates.AddRange(_home.Comments.Skip(1).Select(static comment => (Action)comment.Remove));
        candidates.AddRange(_comment.Replies.Select(static reply => (Action)reply.Remove));
        candidates.AddRange(Presentation.CommentAuthors.Skip(1).Select(author => (Action)(() => Presentation.CommentAuthors.Remove(author))));
        candidates.AddRange(Presentation.CustomXmlParts.Select(part => (Action)(() => Presentation.CustomXmlParts.Remove(part))));
        candidates.AddRange(_timing.Root.Timing.Children.Select(node => (Action)(() => _timing.Root.Timing.Children.Remove(node))));
        if (_paragraph.Items.Count > 1)
        {
            candidates.Add(() => _paragraph.RemoveItemAt(_paragraph.Items.Count - 1));
        }

        if (candidates.Count == 0)
        {
            return false;
        }

        candidates[pick % candidates.Count]();
        return true;
    }

    /// <summary>Lists every element in the deck under each ID it has, the ID prefixed by the space it must be unique in.</summary>
    public List<(string Id, object Element)> Elements()
    {
        var result = new List<(string Id, object Element)>();
        foreach (SlideMaster master in Presentation.Masters)
        {
            AddPage(master);
            foreach (SlideLayout layout in master.Layouts)
            {
                AddPage(layout);
            }
        }

        foreach (Slide slide in Presentation.Slides)
        {
            AddPage(slide);
        }

        foreach (Section section in Presentation.Sections)
        {
            result.Add(("section:" + Text(section.RefNumber), section));
            result.Add((Text(section.Id), section));
        }

        foreach (CommentAuthor author in Presentation.CommentAuthors)
        {
            result.Add(("author:" + Id(author.LegacyId!.Value), author));
            result.Add((Text(author.ModernId!.Value), author));
        }

        result.AddRange(Presentation.CustomShows.Select(static show => ("show:" + Id(show.Id), (object)show)));
        result.AddRange(Presentation.EnumerateComments().Select(static comment => ("comment:" + Text(comment.RefNumber), (object)comment)));
        result.AddRange(Presentation.CustomXmlParts.Select(static part => (Text(part.ItemId), (object)part)));
        result.AddRange(_paragraph.Items.OfType<TextField>().Select(static field => (Text(field.Id), (object)field)));
        result.Add(("node:" + Id(_timing.Root.Timing.Id), _timing.Root));
        result.AddRange(_timing.Root.Timing.Children.Select(static node => ("node:" + Id(node.Timing.Id), (object)node)));
        return result;

        void AddPage(SlideBase page)
        {
            string id = "page:" + Id(page.PageId);
            result.Add((id, page));
            result.Add((id + "/shape:" + Id(page.Shapes.RootId), page.Shapes));
            result.AddRange(page.Shapes.Descendants().Select(shape => (id + "/shape:" + Id(shape.Id), (object)shape)));
        }
    }

    /// <summary>Writes the whole state, after building the node index of the timing, which every change drops and a lookup builds again.</summary>
    public string Dump(ModelStateDump dump)
    {
        _ = _timing.FindNode(_timing.Root.Timing.Id);
        return dump.Dump(Presentation);
    }

    public string[] LiveIds()
    {
        return [.. Elements().Select(static pair => pair.Id)];
    }

    public void AssertUniqueIds()
    {
        string[] ids = LiveIds();
        CollectionAssert.AllItemsAreUnique(ids, string.Join(", ", ids));
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static string Text(Guid value)
    {
        return "guid:" + value.ToString("D");
    }

    private object Add(string kind)
    {
        switch (kind)
        {
            case "shape":
                return AddTextShape(_home);
            case "groupedShape":
                var grouped = new TextShape();
                _group.Shapes.Add(grouped);
                return grouped;
            case "layoutShape":
                return AddTextShape(_layout);
            case "slide":
                // Filled before it is attached, as an operation that adds a slide with content does.
                var slide = new Slide(Presentation);
                _ = AddTextShape(slide);
                _ = slide.Comments.Add(_author, "on a new slide");
                _ = Presentation.PageIds.AssignNewId(slide);
                Presentation.Slides.AttachLast(slide);
                return slide;
            case "master":
                return AddMasterAndLayout(Presentation).Master;
            case "layout":
                var layout = new SlideLayout(Presentation);
                _ = Presentation.PageIds.AssignNewId(layout);
                _master.Layouts.AttachLast(layout);
                return layout;
            case "section":
                return Presentation.Sections.Append("section");
            case "customShow":
                int number = 1;
                while (Presentation.CustomShows.FindByName("show " + Text(number)) is not null)
                {
                    number++;
                }

                return Presentation.CustomShows.Add("show " + Text(number), [_home]);
            case "comment":
                return _home.Comments.Add(_author, "comment");
            case "reply":
                return _comment.AddReply(_author, "reply");
            case "author":
                return Presentation.CommentAuthors.Add("Grace", "G");
            case "customXml":
                return Presentation.CustomXmlParts.Add("<a/>");
            case "field":
                return _paragraph.AppendField(FieldType.SlideNumber);
            case "timeNode":
                var node = new ParallelTimeNode();
                _timing.Root.Timing.Children.Add(node);
                return node;
            default:
                throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown kind.");
        }
    }
}

/// <summary>Creates an element of a kind of <see cref="AllocatorTestDeck.Kinds"/>, removes one (<c>remove</c>) or only reads (<c>read</c>).</summary>
internal sealed record CreateElementOperation() : DeckOperation("createElement")
{
    /// <summary>Gets the kind.</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the operation throws after it made its change.</summary>
    public bool Fail { get; init; }

    /// <summary>Gets the number that chooses the element to remove.</summary>
    public int Pick { get; init; }
}

/// <summary>The operation module of <see cref="AllocatorRollbackTests"/>; it writes down the IDs of what it creates, also of kinds without refs.</summary>
internal sealed class AllocatorTestModule : IOperationModule
{
    private readonly AllocatorTestDeck _deck;
    private readonly List<string> _issued = [];

    public AllocatorTestModule(AllocatorTestDeck deck)
    {
        _deck = deck;
        Operations =
        [
            new OperationDescriptor<CreateElementOperation>(
                "createElement",
                "Deck",
                OperationFlags.None,
                AllocatorTestJsonContext.Default.CreateElementOperation,
                static () => JsonElement.Parse(
                    """
                    { "type": "object", "additionalProperties": false, "required": ["op", "kind"], "properties": {
                      "op": { "type": "string" }, "id": { "type": "string" }, "as": { "type": "string" }, "kind": { "type": "string" },
                      "fail": { "type": "boolean" }, "pick": { "type": "integer" } } }
                    """),
                static (_, _) => { },
                Apply),
        ];
    }

    public string Name => "PowerSharp.Tests.Allocators";

    public IReadOnlyList<OperationDescriptor> Operations { get; }

    /// <summary>Gets what an operation of the kind <c>read</c> reads.</summary>
    public Func<string>? Read { get; init; }

    public OperationEngine NewEngine()
    {
        return new OperationEngine(new OperationRegistryBuilder().Add(this).Build());
    }

    /// <summary>Returns what the operations wrote down since the last call, rolled-back ones included.</summary>
    public string[] TakeIssued()
    {
        string[] issued = [.. _issued];
        _issued.Clear();
        return issued;
    }

    private void Apply(CreateElementOperation operation, ApplyContext context)
    {
        switch (operation.Kind)
        {
            case "read":
                _issued.Add(Read!());
                break;
            case "remove":
                _issued.Add(_deck.RemoveAny(operation.Pick) ? "removed" : "nothing to remove");
                break;
            default:
                _issued.Add(_deck.Create(operation.Kind, out object element));
                if (ElementRef.TryOf(element, out ElementRef? reference))
                {
                    context.ReportCreated(reference);
                }

                break;
        }

        if (operation.Fail)
        {
            throw new InvalidOperationException("The operation fails after its change.");
        }
    }
}

/// <summary>The source-generated context of the operation of <see cref="AllocatorTestModule"/>.</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(CreateElementOperation))]
internal sealed partial class AllocatorTestJsonContext : JsonSerializerContext;
