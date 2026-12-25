// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Deck;
using PowerSharp.AgentInterface.Operations.Layouts;
using PowerSharp.AgentInterface.Operations.Sections;
using PowerSharp.AgentInterface.Operations.Slides;

namespace PowerSharp.Agents;

/// <summary>
/// The operations that make a deck look like an earlier one: the slides with their notes, comments, layouts and themes, the notes master, the size of the slides, the sections, the
/// custom shows and the properties. The restored slides are copies with IDs of their own, because an ID never names two slides (FR-AIX-034).
/// </summary>
internal sealed class SnapshotRestorePlan
{
    private readonly List<(string Name, int First)> _sections = [];
    private readonly List<(string Name, int Index)> _emptySections = [];
    private readonly List<(string Name, int[] Slides)> _shows = [];

    private SnapshotRestorePlan(IReadOnlyList<DeckOperation> operations)
    {
        Operations = operations;
    }

    /// <summary>Gets the operations that need no ref of a restored slide.</summary>
    internal IReadOnlyList<DeckOperation> Operations { get; }

    /// <summary>Gets a value indicating whether something is left that names restored slides or comes after what does.</summary>
    internal bool NeedsRefs => _sections.Count + _emptySections.Count + _shows.Count > 0;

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

        // Without slides there may still be a notes master to bring back.
        bool hasNotesMaster = (present.NotesMaster ?? snapshot.NotesMaster) is not null;
        if (snapshot.Slides.Count > 0 || hasNotesMaster)
        {
            operations.Add(new ImportSlidesOperation
            {
                Source = new SlideSourceJson { Handle = handle },
                Slides = SlideSelectionJson.All,
                Position = 0,
                LayoutPolicy = SlideLayoutPolicy.KeepSourceFormatting,
                ReplaceNotesMaster = hasNotesMaster ? true : null,
            });
        }

        if (snapshot.Slides.Count > 0)
        {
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

        for (int i = 0; i < snapshot.Sections.Count; i++)
        {
            // An empty section has no slide that it could be put in front of, so it gets its place once the others are there.
            Section section = snapshot.Sections[i];
            if (section.FirstSlide is { } first)
            {
                plan._sections.Add((section.Name, places[first]));
            }
            else
            {
                plan._emptySections.Add((section.Name, i));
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
            .. _emptySections.Select(static section => new AddSectionOperation { Name = section.Name, Index = section.Index }),
            .. _shows.Select(show => new AddCustomShowOperation { Name = show.Name, Slides = [.. show.Slides.Select(place => slides[place])] }),
        ];
    }

    private static string RefOf(Section section)
    {
        return string.Create(CultureInfo.InvariantCulture, $"section:{section.RefNumber}");
    }

    private static SetPropertiesOperation? PropertiesOf(Presentation present, Presentation snapshot)
    {
        CoreProperties now = present.Properties.Core;
        CoreProperties then = snapshot.Properties.Core;
        var core = new Dictionary<string, string?>(StringComparer.Ordinal);
        Add(core, "title", now.Title, then.Title);
        Add(core, "subject", now.Subject, then.Subject);
        Add(core, "author", now.Creator, then.Creator);
        Add(core, "keywords", now.Keywords, then.Keywords);
        Add(core, "description", now.Description, then.Description);
        Add(core, "category", now.Category, then.Category);
        Add(core, "contentStatus", now.ContentStatus, then.ContentStatus);
        Add(core, "contentType", now.ContentType, then.ContentType);
        Add(core, "language", now.Language, then.Language);
        Add(core, "identifier", now.Identifier, then.Identifier);
        Add(core, "version", now.Version, then.Version);
        var extended = new Dictionary<string, string?>(StringComparer.Ordinal);
        Add(extended, "company", present.Properties.Extended.Company, snapshot.Properties.Extended.Company);
        Add(extended, "manager", present.Properties.Extended.Manager, snapshot.Properties.Extended.Manager);
        Add(extended, "hyperlinkBase", present.Properties.Extended.HyperlinkBase, snapshot.Properties.Extended.HyperlinkBase);
        Dictionary<string, CustomPropertyJson?> custom = CustomOf(present.Properties.Custom, snapshot.Properties.Custom);
        return core.Count + extended.Count + custom.Count == 0 ? null : new SetPropertiesOperation
        {
            Core = core.Count == 0 ? null : core,
            Extended = extended.Count == 0 ? null : extended,
            Custom = custom.Count == 0 ? null : custom,
        };

        static void Add(Dictionary<string, string?> changes, string name, string? value, string? earlier)
        {
            if (value != earlier)
            {
                changes.Add(name, earlier);
            }
        }
    }

    private static Dictionary<string, CustomPropertyJson?> CustomOf(CustomPropertyCollection present, CustomPropertyCollection snapshot)
    {
        var changes = new Dictionary<string, CustomPropertyJson?>(StringComparer.Ordinal);
        foreach (CustomProperty property in present.Where(property => !snapshot.Contains(property.Name)))
        {
            changes.Add(property.Name, null);
        }

        foreach (CustomProperty property in snapshot)
        {
            // A kind that the operation cannot write, which is none that the dialogs of PowerPoint offer, stays as it is now.
            if ((!present.TryGet(property.Name, out CustomProperty? now) || now.Value != property.Value) && JsonOf(property.Value) is { } value)
            {
                changes.Add(property.Name, value);
            }
        }

        return changes;
    }

    private static CustomPropertyJson? JsonOf(PropertyValue value)
    {
        return value.TryGet(out string? text) ? Of(CustomPropertyType.String, text)
            : value.TryGet(out int number) ? Of(CustomPropertyType.Int32, number.ToString(CultureInfo.InvariantCulture))
            : value.TryGet(out long large) ? Of(CustomPropertyType.Int64, large.ToString(CultureInfo.InvariantCulture))
            : value.TryGet(out double real) && double.IsFinite(real) ? Of(CustomPropertyType.Double, real.ToString("R", CultureInfo.InvariantCulture))
            : value.TryGet(out bool truth) ? Of(CustomPropertyType.Bool, truth ? "true" : "false")
            : value.TryGet(out DateTimeOffset time) ? Of(CustomPropertyType.DateTime, time.ToString("O", CultureInfo.InvariantCulture))
            : null;

        static CustomPropertyJson Of(CustomPropertyType type, string value)
        {
            return new CustomPropertyJson { Type = type, Value = value };
        }
    }
}
