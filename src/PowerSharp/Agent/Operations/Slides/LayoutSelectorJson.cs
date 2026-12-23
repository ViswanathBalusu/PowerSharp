// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>
/// How an operation names a layout (spec 07 section 12.3): by its ref, by its name, by its type, or by what the slide is for. In JSON it is a ref, or an object with exactly one of <c>name</c>,
/// <c>type</c> and <c>hint</c>. Names and types are looked for on the master of the slide concerned first, then on the other masters.
/// </summary>
[JsonConverter(typeof(LayoutSelectorJsonConverter))]
public sealed record LayoutSelectorJson
{
    private LayoutSelectorJson()
    {
    }

    /// <summary>Gets the ref of the layout, or <see langword="null"/>.</summary>
    public string? Ref { get; private init; }

    /// <summary>Gets the name of the layout, or <see langword="null"/>.</summary>
    public string? Name { get; private init; }

    /// <summary>Gets the type token of the layout, such as <c>titleOnly</c>, or <see langword="null"/>.</summary>
    public string? Type { get; private init; }

    /// <summary>Gets what the slide is for, or <see langword="null"/>.</summary>
    public SlideKind? Hint { get; private init; }

    /// <summary>Names a layout by its ref.</summary>
    /// <param name="reference">The ref, such as <c>layout:2147483649</c>.</param>
    /// <returns>The selector.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="reference"/> is <see langword="null"/>.</exception>
    public static LayoutSelectorJson FromRef(string reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        return new LayoutSelectorJson { Ref = reference };
    }

    /// <summary>Names a layout by its name; the case of letters does not matter when no name matches exactly.</summary>
    /// <param name="name">The name.</param>
    /// <returns>The selector.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="name"/> is <see langword="null"/>.</exception>
    public static LayoutSelectorJson FromName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new LayoutSelectorJson { Name = name };
    }

    /// <summary>Names a layout by its type token, as a DeckView shows it.</summary>
    /// <param name="type">The token, such as <c>obj</c> or <c>titleOnly</c>.</param>
    /// <returns>The selector.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="type"/> is <see langword="null"/>.</exception>
    public static LayoutSelectorJson FromType(string type)
    {
        ArgumentNullException.ThrowIfNull(type);
        return new LayoutSelectorJson { Type = type };
    }

    /// <summary>Takes the layout that fits a kind of slide and the given content best (FR-DOM-408).</summary>
    /// <param name="hint">What the slide is for.</param>
    /// <returns>The selector.</returns>
    public static LayoutSelectorJson FromHint(SlideKind hint)
    {
        return new LayoutSelectorJson { Hint = hint };
    }
}

/// <summary>Reads and writes <see cref="LayoutSelectorJson"/>.</summary>
internal sealed class LayoutSelectorJsonConverter : JsonConverter<LayoutSelectorJson>
{
    private const string Expected = "A layout is a ref, or an object with one of name, type and hint.";

    /// <inheritdoc/>
    public override LayoutSelectorJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            return LayoutSelectorJson.FromRef(reader.GetString()!);
        }

        if (reader.TokenType != JsonTokenType.StartObject || !reader.Read() || reader.TokenType != JsonTokenType.PropertyName)
        {
            throw new JsonException(Expected);
        }

        string member = reader.GetString()!;
        if (!reader.Read() || reader.TokenType != JsonTokenType.String)
        {
            throw new JsonException(Expected);
        }

        LayoutSelectorJson selector = member switch
        {
            "name" => LayoutSelectorJson.FromName(reader.GetString()!),
            "type" => LayoutSelectorJson.FromType(reader.GetString()!),
            "hint" => LayoutSelectorJson.FromHint(JsonSerializer.Deserialize(ref reader, SlideOperationJsonContext.Default.SlideKind)),
            _ => throw new JsonException(Expected),
        };
        return reader.Read() && reader.TokenType == JsonTokenType.EndObject ? selector : throw new JsonException(Expected);
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, LayoutSelectorJson value, JsonSerializerOptions options)
    {
        if (value.Ref is { } reference)
        {
            writer.WriteStringValue(reference);
            return;
        }

        writer.WriteStartObject();
        if (value.Name is { } name)
        {
            writer.WriteString("name", name);
        }
        else if (value.Type is { } type)
        {
            writer.WriteString("type", type);
        }
        else
        {
            writer.WritePropertyName("hint");
            JsonSerializer.Serialize(writer, value.Hint.GetValueOrDefault(), SlideOperationJsonContext.Default.SlideKind);
        }

        writer.WriteEndObject();
    }
}

/// <summary>Finds the layout that a <see cref="LayoutSelectorJson"/> names, and reports <c>PSA0712</c> when there is none.</summary>
internal static class LayoutSelection
{
    private const int MaxListed = 40;

    /// <summary>Finds the layout and reports an error when it is not there.</summary>
    /// <param name="selector">The selector.</param>
    /// <param name="context">The context.</param>
    /// <param name="pointer">The relative pointer of the selector.</param>
    /// <param name="only">The master that the operation names, whose layouts are the only ones that count, or <see langword="null"/>.</param>
    /// <param name="first">The master whose layouts are looked at first, or <see langword="null"/>.</param>
    /// <param name="needs">What the slide will hold, for a hint.</param>
    /// <param name="layout">The layout.</param>
    /// <returns><see langword="true"/> when there is one.</returns>
    public static bool TryResolve(
        LayoutSelectorJson selector, ValidationContext context, string pointer, SlideMaster? only, SlideMaster? first, IReadOnlyList<LayoutNeed> needs, [NotNullWhen(true)] out SlideLayout? layout)
    {
        if (selector.Ref is { } reference)
        {
            if (!context.TryResolveTarget(reference, pointer, out layout, "Give the ref of a layout, or { \"name\": ... }, { \"type\": ... } or { \"hint\": ... }."))
            {
                return false;
            }

            if (only is null || ReferenceEquals(layout.Master, only))
            {
                return true;
            }

            layout = null;
        }
        else
        {
            layout = Find(selector, context.Presentation, only, first, needs);
            if (layout is not null)
            {
                return true;
            }
        }

        IEnumerable<SlideLayout> known = only is null ? context.Presentation.Masters.SelectMany(static master => master.Layouts) : only.Layouts;
        string[] names = [.. known.Take(MaxListed).Select(static item => MessageText.Sanitize(item.Name ?? string.Empty) + " (" + MessageText.Sanitize(item.LayoutTypeToken) + ")")];
        string asked = selector.Ref ?? selector.Name ?? selector.Type ?? selector.Hint.ToString()!;
        context.Report(
            SlideErrors.LayoutNotFound,
            pointer,
            PsaCodes.Format(SlideErrors.LayoutNotFound, only is null ? null : "Only the layouts of the given master count."),
            only is null ? null : ElementRef.Of(only).ToString(),
            names,
            MessageText.Sanitize(asked),
            names.Length == 0 ? "The presentation has no layout to choose from." : "Use one of these layouts by name or type: " + string.Join(", ", names) + ".");
        return false;
    }

    /// <summary>Finds the layout again when the operation is applied.</summary>
    /// <param name="selector">The checked selector.</param>
    /// <param name="context">The context.</param>
    /// <param name="only">The master that the operation names, or <see langword="null"/>.</param>
    /// <param name="first">The master whose layouts are looked at first, or <see langword="null"/>.</param>
    /// <param name="needs">What the slide will hold, for a hint.</param>
    /// <returns>The layout.</returns>
    public static SlideLayout Resolve(LayoutSelectorJson selector, ApplyContext context, SlideMaster? only, SlideMaster? first, IReadOnlyList<LayoutNeed> needs)
    {
        return selector.Ref is { } reference
            ? context.ResolveReference<SlideLayout>(reference)
            : Find(selector, context.Presentation, only, first, needs) ?? throw new InvalidOperationException("The layout does not exist; the validator should have rejected it.");
    }

    private static SlideLayout? Find(LayoutSelectorJson selector, Presentation presentation, SlideMaster? only, SlideMaster? first, IReadOnlyList<LayoutNeed> needs)
    {
        SlideMaster[] masters = only is not null ? [only] : [.. presentation.Masters.OrderBy(master => !ReferenceEquals(master, first))];
        if (selector.Hint is { } hint)
        {
            return ByHint(presentation, hint, masters, needs);
        }

        SlideLayout[] layouts = [.. masters.SelectMany(static master => master.Layouts)];
        return selector.Name is { } name
            ? Array.Find(layouts, layout => string.Equals(layout.Name, name, StringComparison.Ordinal)) ?? Array.Find(layouts, layout => string.Equals(layout.Name, name, StringComparison.OrdinalIgnoreCase))
            : Array.Find(layouts, layout => string.Equals(layout.LayoutTypeToken, selector.Type, StringComparison.Ordinal));
    }

    // The scoring of the outline builder (spec 38 section 10.2), on the layouts of the first master that has any.
    private static SlideLayout? ByHint(Presentation presentation, SlideKind hint, SlideMaster[] masters, IReadOnlyList<LayoutNeed> needs)
    {
        if (Array.Find(masters, static master => master.Layouts.Count > 0) is not { } master)
        {
            return null;
        }

        SlideLayout[] all = [.. presentation.Masters.SelectMany(static item => item.Layouts)];
        return LayoutScorer.Rank(presentation.DescribeTemplate(), hint, needs).Select(choice => all[choice.Index]).FirstOrDefault(layout => ReferenceEquals(layout.Master, master));
    }
}

/// <summary>The error codes of the slide and section operations (spec 07 section 12.3).</summary>
internal static class SlideErrors
{
    public const string LayoutNotFound = "PSA0712";
    public const string RoleNotOnLayout = "PSA0713";
    public const string SourceUnavailable = "PSA0714";
    public const string RefNotInSource = "PSA0715";
    public const string PositionAmbiguous = "PSA0716";
}

/// <summary>The placeholders of a layout by the roles of <c>addSlide</c> (FR-DOM-403).</summary>
internal static class PlaceholderRoles
{
    private const string IndexPrefix = "idx:";

    /// <summary>Finds the placeholder of a role.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="role"><c>title</c>, <c>subtitle</c>, <c>body</c>, <c>body2</c> and so on, or <c>idx:N</c>.</param>
    /// <returns>The placeholder on the layout, or <see langword="null"/> when no placeholder that takes text has the role.</returns>
    public static Placeholder? Find(SlideLayout layout, string role)
    {
        Placeholder[] all = TextPlaceholders(layout);
        if (role.StartsWith(IndexPrefix, StringComparison.Ordinal))
        {
            return uint.TryParse(role.AsSpan(IndexPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out uint index)
                && Array.FindIndex(all, marker => marker.EffectiveIndex == index) is >= 0 and int place ? all[place] : null;
        }

        foreach ((string name, Placeholder marker) in Named(all))
        {
            if (string.Equals(name, role, StringComparison.Ordinal))
            {
                return marker;
            }
        }

        return null;
    }

    /// <summary>Lists the roles that a layout has.</summary>
    /// <param name="layout">The layout.</param>
    /// <returns>The named roles, each with its index, as in <c>body (idx:1)</c>.</returns>
    public static string[] List(SlideLayout layout)
    {
        return [.. Named(TextPlaceholders(layout)).Select(static item => item.Name + " (" + IndexPrefix + item.Marker.EffectiveIndex.ToString(CultureInfo.InvariantCulture) + ")")];
    }

    /// <summary>Gives what the content of the roles needs of a layout, to choose one for a hint.</summary>
    /// <param name="content">The content by role, or <see langword="null"/>.</param>
    /// <returns>The needs.</returns>
    public static IReadOnlyList<LayoutNeed> NeedsOf(IReadOnlyDictionary<string, TextContentJson>? content)
    {
        return content is null
            ? []
            :
            [
                .. content.OrderBy(static item => item.Key is "title" ? 0 : item.Key is "subtitle" ? 1 : 2).ThenBy(static item => item.Key.Length).ThenBy(static item => item.Key, StringComparer.Ordinal).Select(static item => new LayoutNeed(
                    item.Key switch { "title" => PieceRole.Title, "subtitle" => PieceRole.Subtitle, _ => PieceRole.Text },
                    LengthsOf(item.Value))),
            ];
    }

    private static int[] LengthsOf(TextContentJson content)
    {
        return content.Paragraphs is { } paragraphs
            ? [.. paragraphs.Select(static paragraph => paragraph.Text?.Length ?? paragraph.Runs?.Sum(static run => run.Text.Length) ?? 0)]
            : [.. (content.Text ?? string.Empty).Split('\n').Select(static line => line.Length)];
    }

    // Body-class placeholders in z-order (FR-DOM-403); a subtitle has a role of its own.
    private static IEnumerable<(string Name, Placeholder Marker)> Named(Placeholder[] markers)
    {
        int bodies = 0;
        bool title = false;
        bool subtitle = false;
        foreach (Placeholder marker in markers)
        {
            switch (marker.Type)
            {
                case PlaceholderType.Title or PlaceholderType.CenteredTitle:
                    if (!title)
                    {
                        yield return ("title", marker);
                    }

                    title = true;
                    break;
                case PlaceholderType.Subtitle when !subtitle:
                    subtitle = true;
                    yield return ("subtitle", marker);
                    break;
                default:
                    bodies++;
                    yield return (bodies == 1 ? "body" : "body" + bodies.ToString(CultureInfo.InvariantCulture), marker);
                    break;
            }
        }
    }

    // Those that a new slide gets and that hold text; a picture, chart or table is not filled with text.
    private static Placeholder[] TextPlaceholders(SlideLayout layout)
    {
        return
        [
            .. layout.Shapes.Descendants().Select(static shape => shape.Placeholder).OfType<Placeholder>().Where(static marker =>
                marker.Type is PlaceholderType.Title or PlaceholderType.CenteredTitle or PlaceholderType.Subtitle or PlaceholderType.Body or PlaceholderType.Object or PlaceholderType.Unknown),
        ];
    }
}
