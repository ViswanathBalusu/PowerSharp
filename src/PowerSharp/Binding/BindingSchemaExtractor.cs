// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using PowerSharp.Binding.Expressions;
using PowerSharp.Charts;
using PowerSharp.Pictures;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Binding;

/// <summary>
/// Reads which data a template uses and writes it as a JSON schema (FR-ENH-048). It reads the same tags and markers in the same places as <see cref="TemplateBinder"/>.
/// </summary>
/// <remarks>
/// A path inside of a repetition belongs to the item, although binding also looks in the scopes around it. When one of those has a member of the same name, the schema has the member in both places
/// and requires it only in the outer one. Paths inside of a condition, and the paths of conditions, are not required.
/// </remarks>
internal sealed class BindingSchemaExtractor
{
    // Deeper paths are allowed in a template, but no data of this kind is written by hand, and a reader of the schema has a limit of depth.
    private const int MaxLevels = 100;

    private readonly BindingSession _session = new(BindOptions.Default, CancellationToken.None);
    private readonly DataNode _root = new();
    private readonly List<Requirement> _requirements = [];

    private BindingSchemaExtractor()
    {
    }

    /// <summary>Describes the data of a template.</summary>
    /// <param name="template">The template.</param>
    /// <returns>The schema.</returns>
    /// <exception cref="BindingException">A tag or a marker is not valid.</exception>
    public static JsonElement Extract(Presentation template)
    {
        var extractor = new BindingSchemaExtractor();
        foreach (Slide slide in template.Slides)
        {
            extractor.ReadSlide(slide);
        }

        if (extractor._session.Errors.Count > 0)
        {
            TemplateBinder.Fail(template, extractor._session.Errors);
        }

        extractor.ApplyRequirements();
        return extractor.Write();
    }

    private void ReadSlide(Slide slide)
    {
        if (SlideMarkers.Find(slide, _session) is not { } markers)
        {
            return;
        }

        var place = new Place([_root], IsOptional: false);
        if (markers.Each is { } each)
        {
            place = Enter(place, each);
        }

        foreach (BindingMarker condition in markers.Conditions.SelectMany(static item => item.Conditions))
        {
            UseCondition(place, condition.Path);
        }

        place = place with { IsOptional = place.IsOptional || markers.Conditions.Count > 0 };
        ReadShapes(slide.Shapes.Shapes, place, isOnSlide: true);
        if (slide.Notes is { } notes)
        {
            ReadShapes(notes.Shapes.Shapes, place, isOnSlide: false);
        }

        _session.Current = null;
    }

    private void ReadShapes(IEnumerable<Shape> shapes, Place place, bool isOnSlide)
    {
        foreach (Shape shape in shapes)
        {
            _session.Current = shape;
            var markers = BindingMarkers.Read(shape, _session);
            Place inner = place;
            foreach (BindingMarker condition in markers?.Conditions ?? [])
            {
                UseCondition(place, condition.Path);

                // The condition of a slide was applied to all of it.
                inner = place with { IsOptional = place.IsOptional || !isOnSlide || !markers!.IsMarkerOnly() };
            }

            if (markers?.Value is { } value)
            {
                ReadValue(shape, value, inner);
                continue;
            }

            switch (shape)
            {
                case GroupShape group:
                    ReadShapes(group.Shapes, inner, isOnSlide);
                    break;
                case AutoShape { TextBody: { } body }:
                    ReadText([body], inner);
                    break;
                case Table table:
                    ReadTable(table, inner);
                    break;
                default:
                    break;
            }
        }
    }

    private void ReadValue(Shape shape, BindingMarker marker, Place place)
    {
        if (Use(place, marker.Path) is { } node)
        {
            node.Uses |= shape switch
            {
                PictureFrame or AutoShape { Placeholder.Type: PlaceholderType.Picture } => DataUses.Picture,
                ChartFrame => DataUses.Chart,
                _ => DataUses.Text,
            };
        }
    }

    private void ReadTable(Table table, Place place)
    {
        foreach (TableRow row in table.Rows)
        {
            TextBody[] bodies = [.. row.CellList.Where(static cell => !cell.MergeState.IsContinuation && cell.TextBody is not null).Select(static cell => cell.TextBody!)];
            if (RowBlock.Find(row) is not null)
            {
                // The block of a row starts in one cell and ends in another.
                ReadText(bodies, place);
                continue;
            }

            foreach (TextBody body in bodies)
            {
                ReadText([body], place);
            }
        }
    }

    private void ReadText(IReadOnlyList<TextBody> bodies, Place place)
    {
        var open = new Stack<(BindingBlockKind Block, Place Around, bool HasElse)>();
        try
        {
            foreach (Paragraph paragraph in bodies.SelectMany(static body => body.Paragraphs))
            {
                foreach (BindingNode node in ParagraphTokenScanner.Scan(paragraph)?.Nodes ?? [])
                {
                    if (!ReadNode(node, open, ref place))
                    {
                        _session.Fail("The tag '" + node + "' does not belong to an open block.", ["the tags of a block in their order"], "'" + node + "'");
                        return;
                    }
                }
            }
        }
        catch (Exception exception) when (exception is BindingSyntaxException or BindingFilterException)
        {
            _session.Fail(exception);
            return;
        }

        if (open.TryPeek(out (BindingBlockKind Block, Place Around, bool HasElse) unclosed))
        {
            string tag = "'{{/" + BindingNode.KeywordOf(unclosed.Block) + "}}'";
            _session.Fail("A block is not closed in its text.", [tag], "the end of the text");
        }
    }

    private bool ReadNode(BindingNode node, Stack<(BindingBlockKind Block, Place Around, bool HasElse)> open, ref Place place)
    {
        switch (node)
        {
            case BindingValueNode value:
                BindingFilters.Validate(value.Filters);
                if (Use(place, value.Path) is { } used)
                {
                    used.Uses |= value.Filters is not [{ Name: { } first }, ..] ? DataUses.Text : first switch
                    {
                        "number" or "percent" or "currency" => DataUses.Number,
                        "date" => DataUses.Date,
                        _ => DataUses.Text,
                    };
                }

                return true;
            case BindingBlockOpenNode block:
                open.Push((block.Block, place, false));
                if (block.Block == BindingBlockKind.Each)
                {
                    place = Enter(place, block.Path);
                }
                else
                {
                    place = place with { IsOptional = true };
                    UseCondition(place, block.Path);
                }

                return true;
            case BindingElseNode:
                if (!open.TryPop(out (BindingBlockKind Block, Place Around, bool HasElse) current) || current.Block != BindingBlockKind.If || current.HasElse)
                {
                    return false;
                }

                open.Push(current with { HasElse = true });
                return true;
            case BindingCloseNode close:
                if (!open.TryPop(out (BindingBlockKind Block, Place Around, bool HasElse) closed) || closed.Block != close.Block)
                {
                    return false;
                }

                place = closed.Around;
                return true;
            default:
                return true;
        }
    }

    /// <summary>Goes into the items of an array.</summary>
    private Place Enter(Place place, BindingPath path)
    {
        // Something that is not data, such as "{{#each @index}}", has no items; its error comes with the binding.
        DataNode item = Use(place, path) is { } array ? array.Item() : new DataNode();
        return new Place([.. place.Scopes, item], IsOptional: false);
    }

    private void UseCondition(Place place, BindingPath path)
    {
        if (Use(place with { IsOptional = true }, path) is { } node)
        {
            node.Uses |= DataUses.Condition;
        }
    }

    /// <summary>Notes the use of a path.</summary>
    /// <returns>The node of its value, or <see langword="null"/> when the path is not data.</returns>
    private DataNode? Use(Place place, BindingPath path)
    {
        if (path.Variable != BindingLoopVariable.None || path.Parents >= place.Scopes.Count)
        {
            return null;
        }

        int scope = place.Scopes.Count - 1 - path.Parents;
        DataNode node = place.Scopes[scope];
        for (int i = 0; i < path.Segments.Count && i < MaxLevels; i++)
        {
            BindingPathSegment segment = path.Segments[i];
            if (segment.IsIndex)
            {
                node.Uses |= DataUses.Array;
                if (!place.IsOptional)
                {
                    _requirements.Add(new Requirement(node, null, segment.Index, []));
                }

                node = node.Item();
                continue;
            }

            if (!place.IsOptional)
            {
                // Only the first name is also looked for in the scopes around.
                _requirements.Add(new Requirement(node, segment.Key!, 0, i == 0 && path.Parents == 0 ? [.. place.Scopes.Take(scope)] : []));
            }

            node = node.Member(segment.Key!);
        }

        return node;
    }

    private void ApplyRequirements()
    {
        foreach (Requirement requirement in _requirements)
        {
            if (requirement.Name is null)
            {
                requirement.Node.MinItems = Math.Max(requirement.Node.MinItems, (long)requirement.Index + 1);
            }
            else if (!requirement.Around.Any(scope => scope.HasMember(requirement.Name)))
            {
                requirement.Node.Require(requirement.Name);
            }
        }
    }

    private JsonElement Write()
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { MaxDepth = MaxLevels * 16 }))
        {
            writer.WriteStartObject();
            writer.WriteString("$schema", "https://json-schema.org/draft/2020-12/schema");
            if (!_root.HasMembers && (_root.Uses & DataUses.Array) == 0)
            {
                // A template without tags takes any object.
                writer.WriteString("type", "object");
            }
            else
            {
                _root.WriteMembers(writer);
            }

            writer.WriteEndObject();
        }

        using var document = JsonDocument.Parse(buffer.WrittenMemory, new JsonDocumentOptions { MaxDepth = MaxLevels * 16 });
        return document.RootElement.Clone();
    }

    /// <summary>Where a tag stands: the items around it, from the root to the innermost, and whether a condition decides about it.</summary>
    private readonly record struct Place(IReadOnlyList<DataNode> Scopes, bool IsOptional);

    /// <summary>A member (or an index, when the name is <see langword="null"/>) that the data must have, unless one of the scopes around has the member.</summary>
    private readonly record struct Requirement(DataNode Node, string? Name, int Index, IReadOnlyList<DataNode> Around);

    /// <summary>What a template does with a value.</summary>
    [Flags]
    private enum DataUses
    {
        /// <summary>Nothing.</summary>
        None = 0,

        /// <summary>A text.</summary>
        Text = 1,

        /// <summary>A number with a filter.</summary>
        Number = 2,

        /// <summary>A date with a filter.</summary>
        Date = 4,

        /// <summary>An image.</summary>
        Picture = 8,

        /// <summary>The data of a chart.</summary>
        Chart = 16,

        /// <summary>An array.</summary>
        Array = 32,

        /// <summary>A condition.</summary>
        Condition = 64,
    }

    /// <summary>One value of the data.</summary>
    private sealed class DataNode
    {
        private readonly List<string> _names = [];
        private readonly Dictionary<string, DataNode> _members = new(StringComparer.Ordinal);
        private readonly HashSet<string> _required = new(StringComparer.Ordinal);
        private DataNode? _item;

        public DataUses Uses { get; set; }

        public long MinItems { get; set; }

        public bool HasMembers => _names.Count > 0;

        public bool HasMember(string name)
        {
            return _members.ContainsKey(name);
        }

        public void Require(string name)
        {
            _ = _required.Add(name);
        }

        public DataNode Item()
        {
            Uses |= DataUses.Array;
            return _item ??= new DataNode();
        }

        public DataNode Member(string name)
        {
            if (!_members.TryGetValue(name, out DataNode? member))
            {
                member = new DataNode();
                _members.Add(name, member);
                _names.Add(name);
            }

            return member;
        }

        public void WriteMembers(Utf8JsonWriter writer)
        {
            // The use that asks for the most wins: a value that is an object or an array for one tag cannot be a text for another one.
            if ((Uses & DataUses.Array) != 0)
            {
                writer.WriteString("type", "array");
                writer.WritePropertyName("items");
                (_item ?? new DataNode()).Write(writer);
                if (MinItems > 0)
                {
                    writer.WriteNumber("minItems", MinItems);
                }
            }
            else if (HasMembers)
            {
                WriteObject(writer);
            }
            else if ((Uses & DataUses.Chart) != 0)
            {
                WriteChart(writer);
            }
            else if ((Uses & DataUses.Picture) != 0)
            {
                writer.WriteString("type", "string");
                writer.WriteString("description", "An image: a data URI (data:image/png;base64,...; PNG, JPEG, GIF or SVG), or a reference that the caller resolves.");
            }
            else if ((Uses & DataUses.Number) != 0)
            {
                writer.WriteString("type", "number");
            }
            else if ((Uses & DataUses.Date) != 0)
            {
                writer.WriteString("type", "string");
                writer.WriteString("format", "date");
            }
            else if ((Uses & DataUses.Text) != 0)
            {
                writer.WriteStartArray("type");
                writer.WriteStringValue("string");
                writer.WriteStringValue("number");
                writer.WriteStringValue("boolean");
                writer.WriteEndArray();
            }
            else if ((Uses & DataUses.Condition) != 0)
            {
                writer.WriteString("description", "Only tested by a condition: false, null, 0, an empty text and an empty array are false, and so is a missing value.");
            }
        }

        private void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            WriteMembers(writer);
            writer.WriteEndObject();
        }

        private void WriteObject(Utf8JsonWriter writer)
        {
            writer.WriteString("type", "object");
            writer.WriteStartObject("properties");
            foreach (string name in _names)
            {
                writer.WritePropertyName(name);
                _members[name].Write(writer);
            }

            writer.WriteEndObject();
            if (_required.Count > 0)
            {
                writer.WriteStartArray("required");
                foreach (string name in _names.Where(_required.Contains))
                {
                    writer.WriteStringValue(name);
                }

                writer.WriteEndArray();
            }
        }

        private static void WriteChart(Utf8JsonWriter writer)
        {
            const string Chart = """
                {"type":"object","properties":{"categories":{"type":"array","minItems":1,"items":{"type":["string","number","null"]}},"series":{"type":"array","minItems":1,"items":{"type":"object","properties":{"name":{"type":"string"},"values":{"type":"array","items":{"type":["number","null"]}}},"required":["values"]}}},"required":["categories","series"]}
                """;
            using var document = JsonDocument.Parse(Chart);
            foreach (JsonProperty property in document.RootElement.EnumerateObject())
            {
                property.WriteTo(writer);
            }
        }
    }
}
