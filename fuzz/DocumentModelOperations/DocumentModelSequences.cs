// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Shapes;

namespace PowerSharp.Fuzz.DocumentModel;

/// <summary>
/// The operation-sequence fuzzer of the document model (T07.24.04, TR-DOM-015): every two bytes of the input pick one call of the typed API or one agent operation and its
/// targets, and after every step <see cref="Presentation.ValidateModel"/> must find nothing (INV-DOM-1 to INV-DOM-8). The fuzz target "document-model" runs it in the nightly
/// campaign; the unit tests replay the seeds.
/// </summary>
internal static class DocumentModelSequences
{
    /// <summary>The number of steps one input can take.</summary>
    internal const int MaxSteps = 48;

    private const int StepKinds = 34;
    private static readonly OperationEngine s_engine = new(OperationRegistry.Core);

    /// <summary>The built-in seeds: each runs every kind of step once, in another order.</summary>
    internal static IReadOnlyList<byte[]> Seeds { get; } =
    [
        Seed(1, 0),
        Seed(5, 3),
        Seed(7, 1),
        Seed(11, 2),
        Seed(13, 5),
    ];

    /// <summary>Runs the sequence of <paramref name="input"/> and returns the number of steps that changed the deck.</summary>
    /// <exception cref="InvalidOperationException">An invariant is broken, or an operation failed with an unexpected exception.</exception>
    internal static int Run(ReadOnlySpan<byte> input)
    {
        using var deck = Presentation.Create();
        _ = deck.EnableHistory(HistoryOptions.Default);
        int changed = 0;
        int steps = Math.Min(input.Length / 2, MaxSteps);
        for (int i = 0; i < steps; i++)
        {
            int kind = input[2 * i] % StepKinds;
            int pick = input[(2 * i) + 1];
            long before = deck.Version;
            Step(deck, kind, pick, i);
            changed += deck.Version == before ? 0 : 1;
            IReadOnlyList<ModelFinding> findings = deck.ValidateModel();
            if (findings.Count > 0)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture, $"Step {i} (kind {kind}, pick {pick}) breaks the model: {string.Join("; ", findings.Select(static finding => finding.ToString()))}"));
            }
        }

        return changed;
    }

    private static byte[] Seed(int stride, int shift)
    {
        byte[] seed = new byte[MaxSteps * 2];
        for (int i = 0; i < MaxSteps; i++)
        {
            seed[2 * i] = (byte)((i < 6 ? 0 : (i * stride) + shift) % StepKinds);
            seed[(2 * i) + 1] = (byte)((i * 31) + shift);
        }

        return seed;
    }

    private static void Step(Presentation deck, int kind, int pick, int step)
    {
        Slide? slide = deck.Slides.Count == 0 ? null : deck.Slides[pick % deck.Slides.Count];
        SlideMaster master = deck.Masters[pick % deck.Masters.Count];
        SlideLayout layout = master.Layouts[(pick / 3) % master.Layouts.Count];
        string number = step.ToString(CultureInfo.InvariantCulture);
        switch (kind)
        {
            case 0 when deck.Slides.Count < 24:
                _ = deck.Slides.Add(layout);
                break;
            case 1 when slide is not null:
                deck.Slides.Remove(slide);
                break;
            case 2 when slide is not null:
                deck.Slides.Move(slide, pick / 7 % deck.Slides.Count);
                break;
            case 3 when slide is not null:
                _ = deck.Sections.Add("Section " + number, slide);
                break;
            case 4 when deck.Sections.Count > 0:
                deck.Sections.Remove(deck.Sections[pick % deck.Sections.Count]);
                break;
            case 5 when master.Layouts.Count < 24:
                _ = master.Layouts.Add(SlideLayoutType.Blank, "Layout " + number);
                break;
            case 6:
                _ = master.Layouts.RemoveUnused();
                break;
            case 7 when master.Layouts.Count > 1:
                master.Layouts.Remove(layout, master.Layouts.First(other => other != layout));
                break;
            case 8 when deck.Masters.Count < 4:
                _ = deck.Masters.AddClone(master);
                break;
            case 9 when deck.Masters.Count > 1:
                deck.Masters.Remove(master, deck.Masters.First(other => other != master));
                break;
            case 10:
                _ = deck.Masters.RemoveUnused(ignorePreserve: pick % 2 == 0);
                break;
            case 11 when slide is not null:
                Comment added = slide.Comments.Add(deck.CommentAuthors.Add("Ada " + number, "A"), "Look", new CommentOptions { Storage = pick % 2 == 0 ? CommentStorage.Modern : CommentStorage.Legacy });
                if (pick % 3 == 0)
                {
                    _ = added.AddReply(added.Author, "Done");
                }

                break;
            case 12 when slide is not null && slide.Comments.Count > 0:
                slide.Comments[pick % slide.Comments.Count].Remove();
                break;
            case 13 when slide is not null && deck.CustomShows.Count < 8:
                _ = deck.CustomShows.Add("Show " + number, [slide, deck.Slides[pick / 5 % deck.Slides.Count]]);
                break;
            case 14 when slide is not null && slide.Shapes.Shapes.Count > 0:
                slide.Shapes.Shapes[0].ClickAction = Hyperlink.ToSlide(deck.Slides[pick / 5 % deck.Slides.Count]);
                break;
            case 15 when slide is not null:
                slide.CustomData.Tags[pick % 2 == 0 ? "kind" : "KIND"] = number;
                break;
            case 16 when slide is not null && deck.CustomXmlParts.Count < 8:
                slide.CustomData.AddPart(deck.CustomXmlParts.Add(new Guid(step + 1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1), "<d/>"));
                break;
            case 17 when slide is not null:
                _ = slide.EnsureNotes();
                break;
            case 18:
                _ = deck.History!.Undo();
                break;
            case 19:
                _ = deck.History!.Redo();
                break;
            case 20 when slide is not null && deck.Slides.Count < 24:
                Apply(deck, $$"""{ "op": "duplicateSlides", "slides": [ "{{ElementRef.Of(slide)}}" ] }""");
                break;
            case 21 when slide is not null:
                Apply(deck, $$"""{ "op": "deleteSlides", "slides": [ "{{ElementRef.Of(slide)}}" ] }""");
                break;
            case 22 when slide is not null:
                Apply(deck, $$"""{ "op": "addSection", "name": "Part {{number}}", "beforeSlide": "{{ElementRef.Of(slide)}}" }""");
                break;
            case 23 when slide is not null:
                Apply(deck, $$"""{ "op": "addComment", "slide": "{{ElementRef.Of(slide)}}", "text": "Check", "author": { "name": "Grace" } }""");
                break;
            case 24:
                Apply(deck, $$"""{ "op": "convertComments", "to": "{{(pick % 2 == 0 ? "modern" : "legacy")}}" }""");
                break;
            case 25 when slide is not null:
                Apply(deck, $$"""{ "op": "addCustomShow", "name": "Run {{number}}", "slides": [ "{{ElementRef.Of(slide)}}" ] }""");
                break;
            case 26 when deck.CustomShows.Count > 0:
                Apply(deck, $$"""{ "op": "deleteCustomShow", "showId": {{deck.CustomShows[pick % deck.CustomShows.Count].Id.ToString(CultureInfo.InvariantCulture)}} }""");
                break;
            case 27:
                Apply(deck, """{ "op": "removeUnusedLayouts" }""");
                break;
            case 28:
                Apply(deck, """{ "op": "removeUnusedMasters" }""");
                break;
            case 29 when master.Layouts.Count < 24:
                Apply(deck, $$"""{ "op": "addLayout", "master": "{{ElementRef.Of(master)}}", "type": "blank", "name": "Added {{number}}" }""");
                break;
            case 30:
                Apply(deck, $$"""{ "op": "deleteLayout", "layout": "{{ElementRef.Of(layout)}}" }""");
                break;
            case 31:
                Apply(deck, $$"""{ "op": "setTags", "target": "deck", "set": { "step": "{{number}}" } }""");
                break;
            case 32 when slide is not null:
                Apply(deck, $$"""{ "op": "setHeaderFooter", "scope": "slides", "slides": [ "{{ElementRef.Of(slide)}}" ], "footer": { "text": "f{{number}}" } }""");
                break;
            case 33:
                Apply(deck, """{ "op": "removeHyperlinks", "scope": "deck" }""");
                break;
            default:
                break;
        }
    }

    // A rejected batch is a documented answer of an operation; an applier that throws is not.
    private static void Apply(Presentation deck, string operation)
    {
        ApplyResult result = s_engine.ApplyJson(deck, "{ \"ops\": [ " + operation + " ] }");
        if (result.Errors.FirstOrDefault(static error => error.Code == "PSA3809") is { } failure)
        {
            throw new InvalidOperationException("An operation failed: " + operation + ": " + failure.Message);
        }
    }
}
