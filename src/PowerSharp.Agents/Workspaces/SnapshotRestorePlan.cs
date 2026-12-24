// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Operations.Layouts;
using PowerSharp.AgentInterface.Operations.Sections;
using PowerSharp.AgentInterface.Operations.Slides;

namespace PowerSharp.Agents;

/// <summary>
/// The operations that make a deck look like an earlier one: the slides with their notes, comments, layouts and themes, the size of the slides, the sections, the custom shows and
/// the properties. The restored slides are copies with IDs of their own, because an ID never names two slides (FR-AIX-034).
/// </summary>
internal sealed class SnapshotRestorePlan
{
    private readonly List<(string Name, int First)> _sections = [];
    private readonly List<(string Name, int[] Slides)> _shows = [];

    private SnapshotRestorePlan(IReadOnlyList<DeckOperation> operations)
    {
        Operations = operations;
    }

    /// <summary>Gets the operations that need no ref of a restored slide.</summary>
    internal IReadOnlyList<DeckOperation> Operations { get; }

    /// <summary>Gets a value indicating whether something is left that names restored slides.</summary>
    internal bool NeedsRefs => _sections.Count + _shows.Count > 0;

    /// <summary>Plans the way from one deck to the other. Neither is changed.</summary>
    internal static SnapshotRestorePlan Create(Presentation present, Presentation snapshot, string handle)
    {
        var operations = new List<DeckOperation>();
        operations.AddRange(present.CustomShows.Select(static show => new DeleteCustomShowOperation { ShowId = show.Id }));
        operations.AddRange(present.Sections.Select(static section => new DeleteSectionOperation { Section = RefOf(section) }));
        if (present.Slides.Count > 0)
        {
            operations.Add(new DeleteSlideOperation { Slides = [.. present.Slides.Select(static slide => ElementRef.Of(slide).ToString())] });
        }

        if ((present.SlideSize.Width, present.SlideSize.Height) != (snapshot.SlideSize.Width, snapshot.SlideSize.Height))
        {
            // The slides of the snapshot have been made for its size.
            operations.Add(new SetSlideSizeOperation { Width = LengthJson.FromLength(snapshot.SlideSize.Width), Height = LengthJson.FromLength(snapshot.SlideSize.Height), Scaling = SlideScaling.None });
        }

        if (snapshot.Slides.Count > 0)
        {
            operations.Add(new ImportSlidesOperation
            {
                Source = new SlideSourceJson { Handle = handle },
                Slides = SlideSelectionJson.All,
                Position = 0,
                LayoutPolicy = SlideLayoutPolicy.KeepSourceFormatting,
            });

            // A theme that was changed since comes back as a master of its own; without this, new slides would still get the changed one.
            operations.Add(new RemoveUnusedMastersOperation());
        }

        if (present.FirstSlideNumber != snapshot.FirstSlideNumber)
        {
            operations.Add(new SetFirstSlideNumberOperation { Value = snapshot.FirstSlideNumber });
        }

        if (PropertiesOf(present, snapshot) is { } properties)
        {
            operations.Add(properties);
        }

        var plan = new SnapshotRestorePlan(operations);
        var places = new Dictionary<Slide, int>();
        for (int i = 0; i < snapshot.Slides.Count; i++)
        {
            places.Add(snapshot.Slides[i], i);
        }

        foreach (Section section in snapshot.Sections)
        {
            // An empty section has no slide that it could be put in front of.
            if (section.FirstSlide is { } first)
            {
                plan._sections.Add((section.Name, places[first]));
            }
        }

        foreach (CustomShow show in snapshot.CustomShows.Where(static show => show.Slides.Count > 0))
        {
            plan._shows.Add((show.Name, [.. show.Slides.Select(slide => places[slide])]));
        }

        return plan;
    }

    /// <summary>Adds what names restored slides.</summary>
    /// <param name="created">The elements that a dry run of <see cref="Operations"/> created. The slides are in the order of the snapshot.</param>
    internal IReadOnlyList<DeckOperation> Complete(IReadOnlyList<ElementRef> created)
    {
        string[] slides = [.. created.Where(static item => item.Scope.Kind == RefScopeKind.Slide && item == new ElementRef(item.Scope)).Select(static item => item.ToString())];
        return
        [
            .. Operations,
            .. _sections.Select(section => new AddSectionOperation { Name = section.Name, FirstSlide = slides[section.First] }),
            .. _shows.Select(show => new AddCustomShowOperation { Name = show.Name, Slides = [.. show.Slides.Select(place => slides[place])] }),
        ];
    }

    private static string RefOf(Section section)
    {
        return string.Create(System.Globalization.CultureInfo.InvariantCulture, $"section:{section.RefNumber}");
    }

    private static SetPropertiesOperation? PropertiesOf(Presentation present, Presentation snapshot)
    {
        CoreProperties now = present.Properties.Core;
        CoreProperties then = snapshot.Properties.Core;
        var changes = new Dictionary<string, string?>(StringComparer.Ordinal);
        Add("title", now.Title, then.Title);
        Add("subject", now.Subject, then.Subject);
        Add("author", now.Creator, then.Creator);
        Add("keywords", now.Keywords, then.Keywords);
        Add("description", now.Description, then.Description);
        Add("category", now.Category, then.Category);
        Add("contentStatus", now.ContentStatus, then.ContentStatus);
        Add("language", now.Language, then.Language);
        return changes.Count == 0 ? null : new SetPropertiesOperation { Core = changes };

        void Add(string name, string? value, string? earlier)
        {
            if (value != earlier)
            {
                changes.Add(name, earlier);
            }
        }
    }
}
