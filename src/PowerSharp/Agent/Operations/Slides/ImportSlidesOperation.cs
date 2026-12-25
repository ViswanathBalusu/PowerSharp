// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Blobs;

namespace PowerSharp.AgentInterface.Operations.Slides;

/// <summary>Where <c>importSlides</c> takes slides from: exactly one of a deck that the host has open, and a presentation that is embedded in the target.</summary>
public sealed record SlideSourceJson
{
    /// <summary>Gets the handle of the deck, a key of <see cref="ApplyOptions.SourceDecks"/>.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Handle { get; init; }

    /// <summary>Gets the blob ref of a presentation file that the target holds, such as an embedded deck: at least 8 of the hexadecimal digits of its hash, with or without <c>blob:</c> in front.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Blob { get; init; }
}

/// <summary>The slides of the source: all of them, or a list of refs.</summary>
[JsonConverter(typeof(SlideSelectionJsonConverter))]
public sealed record SlideSelectionJson
{
    private SlideSelectionJson(IReadOnlyList<string>? refs)
    {
        Refs = refs;
    }

    /// <summary>Gets the selection of every slide.</summary>
    public static SlideSelectionJson All { get; } = new(refs: null);

    /// <summary>Gets the refs, or <see langword="null"/> for every slide.</summary>
    public IReadOnlyList<string>? Refs { get; }

    /// <summary>Selects slides by their refs in the source.</summary>
    /// <param name="refs">The refs.</param>
    /// <returns>The selection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="refs"/> is <see langword="null"/>.</exception>
    public static SlideSelectionJson Of(params IReadOnlyList<string> refs)
    {
        ArgumentNullException.ThrowIfNull(refs);
        return new SlideSelectionJson([.. refs]);
    }
}

/// <summary>Reads and writes <see cref="SlideSelectionJson"/>.</summary>
internal sealed class SlideSelectionJsonConverter : JsonConverter<SlideSelectionJson>
{
    /// <inheritdoc/>
    public override SlideSelectionJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String && reader.ValueTextEquals("all"u8))
        {
            return SlideSelectionJson.All;
        }

        return reader.TokenType == JsonTokenType.StartArray
            ? SlideSelectionJson.Of(JsonSerializer.Deserialize(ref reader, SlideOperationJsonContext.Default.IReadOnlyListString)!)
            : throw new JsonException("slides is all, or a list of slide refs of the source.");
    }

    /// <inheritdoc/>
    public override void Write(Utf8JsonWriter writer, SlideSelectionJson value, JsonSerializerOptions options)
    {
        if (value.Refs is { } refs)
        {
            JsonSerializer.Serialize(writer, refs, SlideOperationJsonContext.Default.IReadOnlyListString);
        }
        else
        {
            writer.WriteStringValue("all"u8);
        }
    }
}

/// <summary>The look that imported slides get (spec 07 section 6.7).</summary>
[JsonConverter(typeof(SlideLayoutPolicyConverter))]
public enum SlideLayoutPolicy
{
    /// <summary>They take the matching layouts of the target.</summary>
    MatchDestination,

    /// <summary>They keep their look; their master, layouts and theme are copied unless the target has the same.</summary>
    KeepSourceFormatting,

    /// <summary>They all take one layout of the target.</summary>
    UseLayout,
}

/// <summary>Writes <see cref="SlideLayoutPolicy"/> as its camel-case name.</summary>
internal sealed class SlideLayoutPolicyConverter() : JsonStringEnumConverter<SlideLayoutPolicy>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Copies slides of another presentation into this one (<c>importSlides</c>, FR-DOM-404); the same as <see cref="Importer.ImportSlides"/>.</summary>
public sealed record ImportSlidesOperation() : DeckOperation("importSlides")
{
    /// <summary>Gets where the slides come from.</summary>
    public required SlideSourceJson Source { get; init; }

    /// <summary>Gets the slides: all, or refs of the source such as slide:257.</summary>
    public required SlideSelectionJson Slides { get; init; }

    /// <summary>Gets the position of the first copy from 0; the end by default, or the end of the section.</summary>
    public int? Position { get; init; }

    /// <summary>Gets the look that the slides get; <see cref="SlideLayoutPolicy.MatchDestination"/> by default.</summary>
    public SlideLayoutPolicy? LayoutPolicy { get; init; }

    /// <summary>Gets the layout of this presentation that the slides take with the policy useLayout.</summary>
    public LayoutSelectorJson? Layout { get; init; }

    /// <summary>Gets the ref of the master whose layouts the slides take.</summary>
    public string? TargetMaster { get; init; }

    /// <summary>Gets a value indicating whether the notes are copied; <see langword="true"/> by default.</summary>
    public bool? IncludeNotes { get; init; }

    /// <summary>Gets a value indicating whether the comments are copied; <see langword="true"/> by default.</summary>
    public bool? IncludeComments { get; init; }

    /// <summary>
    /// Gets a value indicating whether the notes master of the source, with its theme, takes the place of the one here; <see langword="false"/> by default. When the source has none, the one here
    /// goes unless a slide has notes.
    /// </summary>
    public bool? ReplaceNotesMaster { get; init; }

    /// <summary>Gets the ref of the section of this presentation that the slides join.</summary>
    public string? Section { get; init; }
}

/// <summary>The source decks of one batch: those that the host gave, and those opened from blobs, which are open until the batch ends.</summary>
/// <param name="decks">The decks of the host by handle, or <see langword="null"/>.</param>
internal sealed class ImportSources(IReadOnlyDictionary<string, Presentation>? decks) : IDisposable
{
    private readonly Dictionary<BlobId, (Presentation? Deck, string? Problem)> _opened = [];
    private readonly List<IDisposable> _streams = [];

    /// <summary>Gets the handles of the host.</summary>
    public IEnumerable<string> Handles => decks?.Keys ?? [];

    /// <summary>Finds a source.</summary>
    /// <param name="source">The source, with exactly one member.</param>
    /// <param name="target">The presentation that the batch changes.</param>
    /// <param name="deck">The source deck.</param>
    /// <param name="problem">What is wrong when there is none.</param>
    /// <returns><see langword="true"/> when the source can be read.</returns>
    public bool TryGet(SlideSourceJson source, Presentation target, [NotNullWhen(true)] out Presentation? deck, [NotNullWhen(false)] out string? problem)
    {
        deck = null;
        if (source.Handle is { } handle)
        {
            problem = decks is null || !decks.TryGetValue(handle, out deck) ? "No open deck has this handle."
                : ReferenceEquals(deck, target) ? "The handle is that of the deck itself."
                : null;
            deck = problem is null ? deck : null;
            return deck is not null;
        }

        string digits = source.Blob!.StartsWith("blob:", StringComparison.Ordinal) ? source.Blob["blob:".Length..] : source.Blob;
        if (digits.Length is < 8 or > 64 || !digits.All(char.IsAsciiHexDigit))
        {
            problem = "A blob ref has 8 to 64 hexadecimal digits.";
            return false;
        }

        BlobId[] found = [.. target.Blobs.GetIds().Where(id => id.ToString().StartsWith(digits, StringComparison.OrdinalIgnoreCase)).Take(2)];
        if (found.Length != 1)
        {
            problem = found.Length == 0 ? "The presentation holds no such blob." : "The digits name more than one blob; give more of them.";
            return false;
        }

        if (!_opened.TryGetValue(found[0], out (Presentation? Deck, string? Problem) entry))
        {
            entry = Open(target.Blobs.Get(found[0]));
            _opened.Add(found[0], entry);
        }

        deck = entry.Deck;
        problem = entry.Problem;
        return deck is not null;
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        foreach ((Presentation? deck, _) in _opened.Values)
        {
            deck?.Dispose();
        }

        _opened.Clear();
        _streams.ForEach(static stream => stream.Dispose());
        _streams.Clear();
    }

    private (Presentation? Deck, string? Problem) Open(IBlobSource blob)
    {
        Stream stream = blob.OpenRead();
        _streams.Add(stream);
        try
        {
            return (Presentation.Load(stream), null);
        }
        catch (Exception exception) when (exception is (PowerSharpException and not ResourceLimitExceededException) or InvalidDataException)
        {
            return (null, "The blob cannot be read as a presentation.");
        }
    }
}

/// <summary>Validates and applies <see cref="ImportSlidesOperation"/>.</summary>
internal static class ImportSlidesOperations
{
    private const int MaxListed = 40;

    /// <summary>Checks the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Validate(ImportSlidesOperation operation, ValidationContext context)
    {
        SlideMaster? master = null;
        bool good = operation.TargetMaster is null || context.TryResolveTarget(operation.TargetMaster, "/targetMaster", out master);
        _ = operation.Position is not { } position || context.CheckIndex(position, context.Presentation.Slides.Count, allowEnd: true, "/position");
        _ = SlideTargets.CheckSection(context, operation.Section);
        bool uses = operation.LayoutPolicy == SlideLayoutPolicy.UseLayout;
        if (uses != operation.Layout is not null)
        {
            context.Report(
                PsaCodes.SchemaViolation, "/layout", uses ? "The policy useLayout needs a layout." : "A layout is given without the policy useLayout.", null, [uses ? "a layout" : "no layout"], uses ? "none" : "a layout",
                "Give layout together with layoutPolicy useLayout, or leave both out.");
        }
        else if (good && operation.Layout is { } layout)
        {
            _ = LayoutSelection.TryResolve(layout, context, "/layout", master, null, [], out _);
        }

        SlideSourceJson source = operation.Source;
        if (source.Handle is null == source.Blob is null)
        {
            context.Report(PsaCodes.SchemaViolation, "/source", "source needs exactly one of handle and blob.", null, ["handle", "blob"], source.Handle is null ? "none" : "both", "Give the handle of an open deck, or the blob ref of an embedded presentation.");
            return;
        }

        if (!context.Sources.TryGet(source, context.Presentation, out Presentation? deck, out string? problem))
        {
            string[] handles = [.. context.Sources.Handles.Order(StringComparer.Ordinal).Take(MaxListed).Select(MessageText.Sanitize)];
            context.Report(
                SlideErrors.SourceUnavailable, source.Handle is null ? "/source/blob" : "/source/handle", PsaCodes.Format(SlideErrors.SourceUnavailable, problem), null, handles, MessageText.Sanitize(source.Handle ?? source.Blob!),
                handles.Length == 0 ? "The host has no other deck open; ask for the file, or copy slides of this deck with duplicateSlide." : "Use one of the open decks: " + string.Join(", ", handles) + ". Slides of this deck are copied with duplicateSlide.");
            return;
        }

        CheckRefs(operation, context, deck);
    }

    /// <summary>Applies the operation.</summary>
    /// <param name="operation">The operation.</param>
    /// <param name="context">The context.</param>
    public static void Apply(ImportSlidesOperation operation, ApplyContext context)
    {
        Presentation presentation = context.Presentation;
        if (!context.Sources.TryGet(operation.Source, presentation, out Presentation? deck, out string? problem))
        {
            throw new InvalidOperationException(problem);
        }

        SlideMaster? master = operation.TargetMaster is null ? null : context.ResolveReference<SlideMaster>(operation.TargetMaster);
        Section? section = SlideTargets.SectionOf(context, operation.Section);
        var options = new CloneOptions
        {
            Layout = operation.LayoutPolicy switch
            {
                SlideLayoutPolicy.KeepSourceFormatting => ImportLayoutPolicy.KeepSourceFormatting,
                SlideLayoutPolicy.UseLayout => ImportLayoutPolicy.UseLayout(LayoutSelection.Resolve(operation.Layout!, context, master, null, [])),
                _ => ImportLayoutPolicy.MatchDestination,
            },
            IncludeNotes = operation.IncludeNotes ?? true,
            IncludeComments = operation.IncludeComments ?? true,
            ReplaceNotesMaster = operation.ReplaceNotesMaster ?? false,
            TargetMaster = master,
            TargetSection = section,
        };
        Slide[] slides = operation.Slides.Refs is { } refs ? [.. refs.Select(reference => Find(deck, reference, context.Resolver)!)] : [.. deck.Slides];
        ElementRef? notesMaster = presentation.NotesMaster is { } before ? ElementRef.Of(before) : null;
        if (options.ReplaceNotesMaster && notesMaster is not null)
        {
            context.ReportChanging(notesMaster);
        }

        ImportResult result = presentation.Importer.ImportSlides(deck, slides, operation.Position ?? presentation.Slides.Count, options);
        foreach (Slide slide in result.Slides)
        {
            context.ReportCreated(ElementRef.Of(slide));
        }

        foreach (SlideMaster copied in result.CopiedMasters)
        {
            context.ReportCreated(ElementRef.Of(copied));
        }

        foreach (SlideLayout copied in result.CopiedLayouts)
        {
            context.ReportCreated(ElementRef.Of(copied));
        }

        if (section is not null)
        {
            context.ReportChanged(SlideTargets.RefOf(section));
        }

        if (options.ReplaceNotesMaster)
        {
            ReportNotesMaster(notesMaster, presentation.NotesMaster, context);
        }
    }

    private static void ReportNotesMaster(ElementRef? before, NotesMaster? after, ApplyContext context)
    {
        if (after is null && before is not null)
        {
            context.ReportDeleted(before);
        }
        else if (after is not null && before is null)
        {
            context.ReportCreated(ElementRef.Of(after));
        }
        else if (after is not null)
        {
            context.ReportChanged(ElementRef.Of(after));
        }
    }

    private static void CheckRefs(ImportSlidesOperation operation, ValidationContext context, Presentation deck)
    {
        if (operation.Slides.Refs is not { } refs)
        {
            return;
        }

        if (refs.Count == 0)
        {
            context.Report(PsaCodes.SchemaViolation, "/slides", "slides is empty; list the refs of one or more slides, or give all.", null, ["all", "one or more slide refs"], "none", "Give slides as all, or as a list of refs such as slide:257.");
        }

        for (int i = 0; i < refs.Count; i++)
        {
            if (Find(deck, refs[i], context.Resolver) is not null)
            {
                continue;
            }

            string[] known = [.. deck.Slides.Take(MaxListed).Select(static slide => ElementRef.Of(slide).ToString())];
            context.Report(
                SlideErrors.RefNotInSource, "/slides/" + i.ToString(CultureInfo.InvariantCulture), PsaCodes.Format(SlideErrors.RefNotInSource, null), null, known, MessageText.Sanitize(refs[i]),
                known.Length == 0 ? "The source has no slides." : "Use refs of the source, not of this deck: " + string.Join(", ", known) + ".");
        }
    }

    private static Slide? Find(Presentation deck, string reference, RefResolver resolver)
    {
        return RefAliases.TryNormalize(deck, reference, out ElementRef? normalized) && resolver.TryResolve(deck, normalized, out object? node, out _) ? node as Slide : null;
    }
}
