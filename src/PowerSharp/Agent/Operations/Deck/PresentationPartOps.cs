// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.AgentInterface.Operations.Deck;

/// <summary>The pages that <c>setHeaderFooter</c> changes.</summary>
[JsonConverter(typeof(HeaderFooterPagesConverter))]
public enum HeaderFooterPages
{
    /// <summary>The slides.</summary>
    Slides,

    /// <summary>The notes pages.</summary>
    Notes,

    /// <summary>The handouts.</summary>
    Handouts,

    /// <summary>All of them.</summary>
    All,
}

internal sealed class HeaderFooterPagesConverter() : JsonStringEnumConverter<HeaderFooterPages>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Visibility and text of a footer or header.</summary>
public sealed record HeaderFooterTextJson
{
    /// <summary>Gets whether the item is shown; true when a text is given without it.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets the text.</summary>
    public string? Text { get; init; }
}

/// <summary>Visibility of the slide number.</summary>
public sealed record SlideNumberItemJson
{
    /// <summary>Gets whether the number is shown.</summary>
    public required bool Visible { get; init; }
}

/// <summary>A date that updates itself.</summary>
public sealed record AutoDateJson
{
    /// <summary>Gets the field type: datetime or datetime1 to datetime13; datetime by default.</summary>
    public string? Format { get; init; }

    /// <summary>Gets the language tag, such as en-US.</summary>
    public string? Language { get; init; }
}

/// <summary>The date item: a fixed text or an automatic date, not both.</summary>
public sealed record DateItemJson
{
    /// <summary>Gets whether the date is shown; true when a text or a format is given without it.</summary>
    public bool? Visible { get; init; }

    /// <summary>Gets the fixed text.</summary>
    public string? FixedText { get; init; }

    /// <summary>Gets the automatic date.</summary>
    public AutoDateJson? Auto { get; init; }
}

/// <summary>Sets headers, footers, dates and slide numbers (<c>setHeaderFooter</c>, FR-DOM-402); the same as <see cref="PresentationHeaderFooter.Apply"/>.</summary>
public sealed record SetHeaderFooterOperation() : DeckOperation("setHeaderFooter")
{
    /// <summary>Gets the pages.</summary>
    public required HeaderFooterPages Scope { get; init; }

    /// <summary>Gets the refs of the slides, or of the slides whose notes pages are meant; every slide by default.</summary>
    public IReadOnlyList<string>? Slides { get; init; }

    /// <summary>Gets the footer.</summary>
    public HeaderFooterTextJson? Footer { get; init; }

    /// <summary>Gets the slide number.</summary>
    public SlideNumberItemJson? SlideNumber { get; init; }

    /// <summary>Gets the date.</summary>
    public DateItemJson? DateTime { get; init; }

    /// <summary>Gets the header, which only notes pages and handouts have.</summary>
    public HeaderFooterTextJson? Header { get; init; }

    /// <summary>Gets whether title slides are left out.</summary>
    public bool? ExcludeTitleSlides { get; init; }
}

/// <summary>The way the show runs.</summary>
[JsonConverter(typeof(ShowModeConverter))]
public enum ShowMode
{
    /// <summary>A speaker shows the slides on the full screen.</summary>
    Present,

    /// <summary>A person browses in a window.</summary>
    Browse,

    /// <summary>It runs by itself.</summary>
    Kiosk,
}

internal sealed class ShowModeConverter() : JsonStringEnumConverter<ShowMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>The slides of a show: all, those from one number to another, or a custom show.</summary>
[JsonConverter(typeof(ShowRangeJsonConverter))]
public sealed record ShowRangeJson
{
    private ShowRangeJson(int? from, int? to, uint? customShow)
    {
        From = from;
        To = to;
        CustomShow = customShow;
    }

    /// <summary>Gets every slide.</summary>
    public static ShowRangeJson All { get; } = new(null, null, null);

    /// <summary>Gets the number of the first slide, from 1.</summary>
    public int? From { get; }

    /// <summary>Gets the number of the last slide.</summary>
    public int? To { get; }

    /// <summary>Gets the ID of the custom show.</summary>
    public uint? CustomShow { get; }

    /// <summary>Gives the slides from one number to another.</summary>
    /// <param name="from">The first, from 1.</param>
    /// <param name="to">The last.</param>
    /// <returns>The range.</returns>
    public static ShowRangeJson Slides(int from, int to)
    {
        return new ShowRangeJson(from, to, null);
    }

    /// <summary>Gives a custom show.</summary>
    /// <param name="id">Its ID.</param>
    /// <returns>The range.</returns>
    public static ShowRangeJson OfCustomShow(uint id)
    {
        return new ShowRangeJson(null, null, id);
    }
}

internal sealed class ShowRangeJsonConverter : JsonConverter<ShowRangeJson>
{
    public override ShowRangeJson Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        const string Wrong = "range is all, {from, to} or {customShow: id}.";
        if (reader.TokenType == JsonTokenType.String)
        {
            return reader.ValueTextEquals("all"u8) ? ShowRangeJson.All : throw new JsonException(Wrong);
        }

        if (reader.TokenType != JsonTokenType.StartObject)
        {
            throw new JsonException(Wrong);
        }

        int? from = null;
        int? to = null;
        uint? show = null;
        while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
        {
            string? name = reader.GetString();
            if (!reader.Read() || reader.TokenType != JsonTokenType.Number)
            {
                throw new JsonException(Wrong);
            }

            if (name == "from" && reader.TryGetInt32(out int first))
            {
                from = first;
            }
            else if (name == "to" && reader.TryGetInt32(out int last))
            {
                to = last;
            }
            else if (name == "customShow" && reader.TryGetUInt32(out uint id))
            {
                show = id;
            }
            else
            {
                throw new JsonException(Wrong);
            }
        }

        return show is { } custom && from is null && to is null ? ShowRangeJson.OfCustomShow(custom)
            : show is null && from is { } start && to is { } end ? ShowRangeJson.Slides(start, end)
            : throw new JsonException(Wrong);
    }

    public override void Write(Utf8JsonWriter writer, ShowRangeJson value, JsonSerializerOptions options)
    {
        if (value.CustomShow is { } show)
        {
            writer.WriteStartObject();
            writer.WriteNumber("customShow"u8, show);
            writer.WriteEndObject();
        }
        else if (value.From is { } from)
        {
            writer.WriteStartObject();
            writer.WriteNumber("from"u8, from);
            writer.WriteNumber("to"u8, value.To!.Value);
            writer.WriteEndObject();
        }
        else
        {
            writer.WriteStringValue("all"u8);
        }
    }
}

/// <summary>Sets how the slide show runs (<c>setSlideShowSettings</c>, FR-DOM-402). Members that are left out stay.</summary>
public sealed record SetSlideShowSettingsOperation() : DeckOperation("setSlideShowSettings")
{
    /// <summary>Gets the mode.</summary>
    public required ShowMode Mode { get; init; }

    /// <summary>Gets whether a browsed show has a scroll bar.</summary>
    public bool? ShowScrollbar { get; init; }

    /// <summary>Gets the idle time after which a kiosk show starts again, 1 to 86400 seconds.</summary>
    public int? KioskRestartSeconds { get; init; }

    /// <summary>Gets whether the show starts again after the last slide.</summary>
    public bool? Loop { get; init; }

    /// <summary>Gets whether narration plays.</summary>
    public bool? ShowNarration { get; init; }

    /// <summary>Gets whether animations play.</summary>
    public bool? ShowAnimation { get; init; }

    /// <summary>Gets whether the stored slide timings are used.</summary>
    public bool? UseTimings { get; init; }

    /// <summary>Gets the pen color.</summary>
    public ColorValueJson? PenColor { get; init; }

    /// <summary>Gets the laser pointer color.</summary>
    public ColorValueJson? LaserColor { get; init; }

    /// <summary>Gets whether media controls are shown.</summary>
    public bool? ShowMediaControls { get; init; }

    /// <summary>Gets the slides of the show.</summary>
    public ShowRangeJson? Range { get; init; }
}

/// <summary>Adds a custom show (<c>addCustomShow</c>, FR-DOM-402).</summary>
public sealed record AddCustomShowOperation() : DeckOperation("addCustomShow")
{
    /// <summary>Gets the name.</summary>
    public required string Name { get; init; }

    /// <summary>Gets the refs of the slides in show order.</summary>
    public required IReadOnlyList<string> Slides { get; init; }
}

/// <summary>Changes the name or the slides of a custom show (<c>updateCustomShow</c>, FR-DOM-402).</summary>
public sealed record UpdateCustomShowOperation() : DeckOperation("updateCustomShow")
{
    /// <summary>Gets the ID of the show.</summary>
    public required uint ShowId { get; init; }

    /// <summary>Gets the new name.</summary>
    public string? Name { get; init; }

    /// <summary>Gets the refs of the new slides.</summary>
    public IReadOnlyList<string>? Slides { get; init; }
}

/// <summary>Removes a custom show (<c>deleteCustomShow</c>, FR-DOM-402).</summary>
public sealed record DeleteCustomShowOperation() : DeckOperation("deleteCustomShow")
{
    /// <summary>Gets the ID of the show.</summary>
    public required uint ShowId { get; init; }
}

/// <summary>A guide to add.</summary>
public sealed record GuideJson
{
    /// <summary>Gets the orientation.</summary>
    [JsonConverter(typeof(GuideOrientationConverter))]
    public required DrawingGuideOrientation Orientation { get; init; }

    /// <summary>Gets the position from the left or top edge.</summary>
    public required LengthJson Position { get; init; }
}

internal sealed class GuideOrientationConverter() : JsonStringEnumConverter<DrawingGuideOrientation>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>The page whose guides change.</summary>
[JsonConverter(typeof(GuideViewConverter))]
public enum GuideView
{
    /// <summary>The slide view.</summary>
    Slide,

    /// <summary>The notes view.</summary>
    Notes,
}

internal sealed class GuideViewConverter() : JsonStringEnumConverter<GuideView>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Changes to the guides of a view.</summary>
public sealed record GuidesJson
{
    /// <summary>Gets the view.</summary>
    public required GuideView View { get; init; }

    /// <summary>Gets the guides to add.</summary>
    public IReadOnlyList<GuideJson>? Add { get; init; }

    /// <summary>Gets whether every guide of the view is removed first.</summary>
    public bool? RemoveAll { get; init; }
}

/// <summary>The spacing of the grid.</summary>
public sealed record GridSpacingJson
{
    /// <summary>Gets the horizontal spacing.</summary>
    public required LengthJson X { get; init; }

    /// <summary>Gets the vertical spacing.</summary>
    public required LengthJson Y { get; init; }
}

/// <summary>Changes the view a file opens in (<c>setViewProperties</c>, FR-DOM-402).</summary>
public sealed record SetViewPropertiesOperation() : DeckOperation("setViewProperties")
{
    /// <summary>Gets the view that was used last.</summary>
    [JsonConverter(typeof(ViewTypeConverter))]
    public ViewType? LastView { get; init; }

    /// <summary>Gets whether comments are shown.</summary>
    public bool? ShowComments { get; init; }

    /// <summary>Gets the grid spacing.</summary>
    public GridSpacingJson? GridSpacing { get; init; }

    /// <summary>Gets the changes to the guides.</summary>
    public GuidesJson? Guides { get; init; }
}

internal sealed class ViewTypeConverter() : JsonStringEnumConverter<ViewType>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

/// <summary>Sets and removes programmable tags (<c>setTags</c>, FR-DOM-402).</summary>
public sealed record SetTagsOperation() : DeckOperation("setTags")
{
    /// <summary>Gets <c>deck</c> or the ref of a page or a shape.</summary>
    public required string Target { get; init; }

    /// <summary>Gets the tags to set.</summary>
    public IReadOnlyDictionary<string, string>? Set { get; init; }

    /// <summary>Gets the names of the tags to remove.</summary>
    public IReadOnlyList<string>? Remove { get; init; }
}

/// <summary>Adds a custom XML part (<c>addCustomXmlPart</c>, FR-DOM-402).</summary>
public sealed record AddCustomXmlPartOperation() : DeckOperation("addCustomXmlPart")
{
    /// <summary>Gets the XML document.</summary>
    public required string Xml { get; init; }

    /// <summary>Gets the ID of the data store item; a new one by default.</summary>
    public Guid? ItemId { get; init; }

    /// <summary>Gets the schema namespaces.</summary>
    public IReadOnlyList<string>? SchemaRefs { get; init; }

    /// <summary>Gets the refs of pages or shapes that refer to the part; the deck always does.</summary>
    public IReadOnlyList<string>? AttachTo { get; init; }
}

/// <summary>Removes a custom XML part (<c>deleteCustomXmlPart</c>, FR-DOM-402).</summary>
public sealed record DeleteCustomXmlPartOperation() : DeckOperation("deleteCustomXmlPart")
{
    /// <summary>Gets the ID of the data store item.</summary>
    public required Guid ItemId { get; init; }
}

/// <summary>Validates and applies the operations on the header and footer, the show, the view and the custom data.</summary>
internal static class PresentationPartOps
{
    private const string HeaderCode = "PSA0705";
    private const string RangeCode = "PSA0706";
    private const string ShowCode = "PSA0707";
    private const string ShowNameCode = "PSA0708";
    private const string TagCode = "PSA0709";
    private const string XmlCode = "PSA0710";
    private const string ItemCode = "PSA0711";
    private const int MaxListed = 1000;

    public static void ValidateHeaderFooter(SetHeaderFooterOperation operation, ValidationContext context)
    {
        List<Slide>? slides = null;
        if (operation.Slides is { } refs && !SlideTargets.TryResolve(context, refs, out slides))
        {
            return;
        }

        if (operation.DateTime is { FixedText: not null, Auto: not null })
        {
            context.Report(PsaCodes.SchemaViolation, "/dateTime", "dateTime has a fixed text or an automatic date, not both.", null, ["fixedText", "auto"], "both", "Leave one of them out.");
            return;
        }

        if (operation.DateTime?.Auto is { } auto)
        {
            if (Field(auto.Format) is null)
            {
                context.Report(PsaCodes.ValueOutOfRange, "/dateTime/auto/format", "The format is not a date and time field type.", null, ["datetime", "datetime1 to datetime13"], Primitives.Diagnostics.MessageText.Sanitize(auto.Format), "Use datetime1 for a short date.");
                return;
            }

            try
            {
                _ = new RunProperties { Language = auto.Language };
            }
            catch (ArgumentException)
            {
                context.Report(PsaCodes.ValueOutOfRange, "/dateTime/auto/language", "The language is not a language tag.", null, ["a tag such as en-US"], Primitives.Diagnostics.MessageText.Sanitize(auto.Language), "Give a BCP 47 tag or leave language out.");
                return;
            }
        }

        foreach ((string? text, string pointer) in ((string?, string)[])[(operation.Footer?.Text, "/footer/text"), (operation.Header?.Text, "/header/text"), (operation.DateTime?.FixedText, "/dateTime/fixedText")])
        {
            if (text is not null && !Text.TextOperationErrors.CheckCharacters(context, text, pointer, oneParagraph: false))
            {
                return;
            }
        }

        // The model checks every page before it changes one, so the check is its own plan.
        try
        {
            _ = Plan(context.Presentation, operation, slides);
        }
        catch (InvalidOperationException exception)
        {
            context.Report(HeaderCode, operation.Header is null ? "/scope" : "/header", exception.Message, null, ["items the pages can show"], null, "Use scope notes or handouts for header items, or choose pages whose layout has the item.");
        }
    }

    public static void ApplyHeaderFooter(SetHeaderFooterOperation operation, ApplyContext context)
    {
        List<Slide>? slides = operation.Slides is { } refs ? [.. refs.Select(context.ResolveReference<Slide>)] : null;
        context.ReportChanging(ElementRef.Deck);
        foreach (Slide slide in slides ?? [.. context.Presentation.Slides])
        {
            context.ReportChanging(ElementRef.Of(slide));
        }

        Plan(context.Presentation, operation, slides).Run();
        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateShow(SetSlideShowSettingsOperation operation, ValidationContext context)
    {
        if (operation.KioskRestartSeconds is { } seconds)
        {
            _ = context.CheckRange<int>(seconds, 1, 86400, "/kioskRestartSeconds");
        }

        if (operation.Range is { CustomShow: { } id } && context.Presentation.CustomShows.FindById(id) is null)
        {
            context.Report(RangeCode, "/range/customShow", "No custom show has this ID.", null, ["the ID of a custom show"], id.ToString(CultureInfo.InvariantCulture), "Add the show first with addCustomShow.");
        }
        else if (operation.Range is { From: { } from, To: { } to } && (from < 1 || to < from || to > context.Presentation.Slides.Count))
        {
            context.Report(RangeCode, "/range", "The range is not a range of the slides.", null, ["1 <= from <= to <= " + context.Presentation.Slides.Count.ToString(CultureInfo.InvariantCulture)], null, "Give slide numbers that exist.");
        }
    }

    public static void ApplyShow(SetSlideShowSettingsOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        SlideShowSettings settings = context.Presentation.SlideShow;
        settings.Mode = operation.Mode switch
        {
            ShowMode.Browse => SlideShowMode.Browsed,
            ShowMode.Kiosk => SlideShowMode.Kiosk,
            _ => SlideShowMode.Presenter,
        };
        settings.ShowScrollbar = operation.ShowScrollbar ?? settings.ShowScrollbar;
        settings.KioskRestart = operation.KioskRestartSeconds is { } seconds ? TimeSpan.FromSeconds(seconds) : settings.KioskRestart;
        settings.Loop = operation.Loop ?? settings.Loop;
        settings.ShowNarration = operation.ShowNarration ?? settings.ShowNarration;
        settings.ShowAnimation = operation.ShowAnimation ?? settings.ShowAnimation;
        settings.UseTimings = operation.UseTimings ?? settings.UseTimings;
        settings.PenColor = operation.PenColor?.Color ?? settings.PenColor;
        settings.LaserColor = operation.LaserColor?.Color ?? settings.LaserColor;
        settings.ShowMediaControls = operation.ShowMediaControls ?? settings.ShowMediaControls;
        if (operation.Range is { } range)
        {
            settings.Range = range.CustomShow is { } id ? SlideShowRange.FromCustomShow(context.Presentation.CustomShows.FindById(id)!)
                : range.From is { } from ? SlideShowRange.FromSlides(from, range.To!.Value)
                : SlideShowRange.All;
        }

        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateAddShow(AddCustomShowOperation operation, ValidationContext context)
    {
        CheckShowName(context, operation.Name, null);
        CheckShowSlides(context, operation.Slides);
    }

    public static void ApplyAddShow(AddCustomShowOperation operation, ApplyContext context)
    {
        Slide[] slides = [.. operation.Slides.Select(context.ResolveReference<Slide>)];
        context.ReportChanging(ElementRef.Deck);
        _ = context.Presentation.CustomShows.Add(operation.Name, slides);
        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateUpdateShow(UpdateCustomShowOperation operation, ValidationContext context)
    {
        if (!TryShow(context, operation.ShowId, out CustomShow? show))
        {
            return;
        }

        if (operation.Name is { } name)
        {
            CheckShowName(context, name, show);
        }

        if (operation.Slides is { } slides)
        {
            CheckShowSlides(context, slides);
        }
    }

    public static void ApplyUpdateShow(UpdateCustomShowOperation operation, ApplyContext context)
    {
        CustomShow show = context.Presentation.CustomShows.FindById(operation.ShowId)!;
        Slide[]? slides = operation.Slides is { } refs ? [.. refs.Select(context.ResolveReference<Slide>)] : null;
        context.ReportChanging(ElementRef.Deck);
        show.Name = operation.Name ?? show.Name;
        if (slides is not null)
        {
            show.SetSlides(slides);
        }

        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateDeleteShow(DeleteCustomShowOperation operation, ValidationContext context)
    {
        _ = TryShow(context, operation.ShowId, out _);
    }

    public static void ApplyDeleteShow(DeleteCustomShowOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        _ = context.Presentation.CustomShows.Remove(context.Presentation.CustomShows.FindById(operation.ShowId)!);
        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateView(SetViewPropertiesOperation operation, ValidationContext context)
    {
        if (operation.GridSpacing is { } spacing)
        {
            CheckLength(context, spacing.X, "/gridSpacing/x", new Length(1), Length.FromInches(10));
            CheckLength(context, spacing.Y, "/gridSpacing/y", new Length(1), Length.FromInches(10));
        }

        if (operation.Guides is not { Add: { } added } guides)
        {
            return;
        }

        if (added.Count > MaxListed)
        {
            _ = context.CheckRange<int>(added.Count, 0, MaxListed, "/guides/add");
            return;
        }

        Size2D page = guides.View == GuideView.Notes ? context.Presentation.NotesSize : new Size2D(context.Presentation.SlideSize.Width, context.Presentation.SlideSize.Height);
        for (int i = 0; i < added.Count; i++)
        {
            CheckLength(
                context, added[i].Position, "/guides/add/" + i.ToString(CultureInfo.InvariantCulture) + "/position",
                Length.Zero, added[i].Orientation == DrawingGuideOrientation.Vertical ? page.Width : page.Height);
        }
    }

    public static void ApplyView(SetViewPropertiesOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        ViewProperties view = context.Presentation.ViewProperties;
        view.LastView = operation.LastView ?? view.LastView;
        view.ShowComments = operation.ShowComments ?? view.ShowComments;
        if (operation.GridSpacing is { } spacing)
        {
            view.GridSpacing = new Size2D(spacing.X.Resolve(default), spacing.Y.Resolve(default));
        }

        if (operation.Guides is { } guides)
        {
            DrawingGuideCollection collection = guides.View == GuideView.Notes
                ? (view.Notes ??= new CommonSlideViewProperties()).Guides
                : (view.Slide ??= new CommonSlideViewProperties()).Guides;
            if (guides.RemoveAll == true)
            {
                collection.Clear();
            }

            foreach (GuideJson guide in guides.Add ?? [])
            {
                _ = collection.Add(guide.Orientation, guide.Position.Resolve(default));
            }
        }

        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateTags(SetTagsOperation operation, ValidationContext context)
    {
        if (!IsDeck(operation.Target) && context.TryResolveTarget(operation.Target, "/target", out object? node) && node is not (SlideBase or Shape or Presentation))
        {
            context.Report(PsaCodes.WrongTargetKind, "/target", "Only the deck, pages and shapes have tags.", null, ["deck", "a page", "a shape"], node.GetType().Name, "Give deck, a slide, layout or master ref, or a shape ref.");
        }

        foreach ((string name, string value) in operation.Set ?? ReadOnlyDictionary<string, string>.Empty)
        {
            if (name.Length is 0 or > TagCollection.MaxNameLength)
            {
                context.Report(TagCode, "/set", "A tag name has 1 to 255 characters.", null, ["1 to 255 characters"], name.Length.ToString(CultureInfo.InvariantCulture), "Shorten the name.");
            }
            else if (value is not null)
            {
                _ = Text.TextOperationErrors.CheckCharacters(context, name, "/set", oneParagraph: true);
                _ = Text.TextOperationErrors.CheckCharacters(context, value, "/set", oneParagraph: false);
            }
        }
    }

    public static void ApplyTags(SetTagsOperation operation, ApplyContext context)
    {
        (TagCollection tags, ElementRef reference) = TagsOf(context, operation.Target);
        context.ReportChanging(reference);
        foreach (string name in operation.Remove ?? [])
        {
            _ = tags.Remove(name);
        }

        foreach ((string name, string value) in (operation.Set ?? ReadOnlyDictionary<string, string>.Empty).OrderBy(static pair => pair.Key, StringComparer.Ordinal))
        {
            if (value is null)
            {
                _ = tags.Remove(name);
            }
            else if (tags.Contains(name))
            {
                tags[name] = value;
            }
            else
            {
                tags.Add(name, value);
            }
        }

        context.ReportChanged(reference);
    }

    public static void ValidateAddXml(AddCustomXmlPartOperation operation, ValidationContext context)
    {
        try
        {
            _ = context.Presentation.CustomXmlParts.CheckWellFormed(CustomXmlPart.Encode(operation.Xml), "xml");
        }
        catch (ArgumentException)
        {
            context.Report(XmlCode, "/xml", "The custom XML part is not well-formed.", null, ["a well-formed XML document without a document type"], null, "Send one root element, and no DOCTYPE.");
        }
        catch (ResourceLimitExceededException)
        {
            context.Report(PsaCodes.ValueOutOfRange, "/xml", "The custom XML exceeds a size limit.", null, ["a smaller document"], null, "Send less data in one part.");
        }

        if (operation.ItemId is { } id && context.Presentation.CustomXmlParts.FindByItemId(id) is not null)
        {
            context.Report(ItemCode, "/itemId", "Another custom XML part already has this item ID.", null, ["a new ID"], id.ToString("D"), "Leave itemId out, or delete the other part first.");
        }

        _ = context.CheckRange<int>(operation.SchemaRefs?.Count ?? 0, 0, MaxListed, "/schemaRefs");
        _ = context.CheckRange<int>(operation.AttachTo?.Count ?? 0, 0, MaxListed, "/attachTo");
        for (int i = 0; i < Math.Min(operation.AttachTo?.Count ?? 0, MaxListed); i++)
        {
            string pointer = "/attachTo/" + i.ToString(CultureInfo.InvariantCulture);
            if (context.TryResolveTarget(operation.AttachTo![i], pointer, out object? node) && node is not (SlideBase or Shape))
            {
                context.Report(PsaCodes.WrongTargetKind, pointer, "Only pages and shapes refer to a custom XML part.", null, ["a page", "a shape"], node.GetType().Name, "Give a slide or shape ref.");
            }
        }
    }

    public static void ApplyAddXml(AddCustomXmlPartOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        CustomXmlPartCollection parts = context.Presentation.CustomXmlParts;
        CustomXmlPart part = operation.ItemId is { } id ? parts.Add(id, operation.Xml) : parts.Add(operation.Xml);
        if (operation.SchemaRefs is { } schemas)
        {
            part.SetSchemaReferences(schemas);
        }

        foreach (string target in operation.AttachTo ?? [])
        {
            object node = context.ResolveTarget<object>(target);
            (node is Shape shape ? shape.CustomData : ((SlideBase)node).CustomData).AddPart(part);
        }

        context.ReportChanged(ElementRef.Deck);
    }

    public static void ValidateDeleteXml(DeleteCustomXmlPartOperation operation, ValidationContext context)
    {
        if (context.Presentation.CustomXmlParts.FindByItemId(operation.ItemId) is null)
        {
            context.Report(PsaCodes.UnknownTarget, "/itemId", "No custom XML part has this item ID.", null, ["the ID of a part"], operation.ItemId.ToString("D"), "Describe the deck to get the parts.");
        }
    }

    public static void ApplyDeleteXml(DeleteCustomXmlPartOperation operation, ApplyContext context)
    {
        context.ReportChanging(ElementRef.Deck);
        context.Presentation.CustomXmlParts.FindByItemId(operation.ItemId)!.Remove();
        context.ReportChanged(ElementRef.Deck);
    }

    private static HeaderFooterPlan Plan(Presentation presentation, SetHeaderFooterOperation operation, List<Slide>? slides)
    {
        DateItemJson? date = operation.DateTime;
        var settings = new HeaderFooterSettings(
            operation.Footer?.Visible,
            operation.Footer?.Text,
            operation.SlideNumber?.Visible,
            date?.Visible,
            date?.FixedText is { } text ? DateTimeItem.Fixed(text) : date?.Auto is { } auto ? DateTimeItem.Auto(Field(auto.Format)!.Value, auto.Language) : null,
            operation.Header?.Visible,
            operation.Header?.Text,
            operation.ExcludeTitleSlides ?? false,
            operation.Scope switch
            {
                HeaderFooterPages.Notes => HeaderFooterScope.Notes,
                HeaderFooterPages.Handouts => HeaderFooterScope.Handouts,
                HeaderFooterPages.All => HeaderFooterScope.All,
                _ => HeaderFooterScope.Slides,
            });
        return presentation.HeaderFooter.Plan(settings, slides);
    }

    private static FieldType? Field(string? format)
    {
        if (format is null or "datetime")
        {
            return FieldType.DateTime;
        }

        return format.StartsWith("datetime", StringComparison.Ordinal)
            && int.TryParse(format.AsSpan(8), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
            && number is >= 1 and <= 13
            && format == "datetime" + number.ToString(CultureInfo.InvariantCulture)
                ? FieldType.DateTimeFormat(number)
                : null;
    }

    private static bool TryShow(ValidationContext context, uint id, out CustomShow? show)
    {
        show = context.Presentation.CustomShows.FindById(id);
        if (show is null)
        {
            context.Report(ShowCode, "/showId", "No custom show has this ID.", null, ["the ID of a custom show"], id.ToString(CultureInfo.InvariantCulture), "Describe the deck to get the custom shows.");
        }

        return show is not null;
    }

    private static void CheckShowName(ValidationContext context, string name, CustomShow? self)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            context.Report(PsaCodes.ValueOutOfRange, "/name", "A custom show needs a name.", null, ["a name"], "empty", "Name the show.");
        }
        else if (context.Presentation.CustomShows.FindByName(name) is { } other && !ReferenceEquals(other, self))
        {
            context.Report(ShowNameCode, "/name", "Another custom show already has this name.", null, ["a new name"], Primitives.Diagnostics.MessageText.Sanitize(name), "Choose another name.");
        }
        else
        {
            _ = Text.TextOperationErrors.CheckCharacters(context, name, "/name", oneParagraph: true);
        }
    }

    // A show may hold a slide more than once, so the list is not checked as a selection.
    private static void CheckShowSlides(ValidationContext context, IReadOnlyList<string> refs)
    {
        if (refs.Count is 0 or > MaxListed)
        {
            _ = context.CheckRange<int>(refs.Count, 1, MaxListed, "/slides");
            return;
        }

        for (int i = 0; i < refs.Count; i++)
        {
            _ = context.TryResolveTarget(refs[i], "/slides/" + i.ToString(CultureInfo.InvariantCulture), out Slide? _);
        }
    }

    private static void CheckLength(ValidationContext context, LengthJson value, string pointer, Length minimum, Length maximum)
    {
        if (value.TryResolve(context, pointer, null, out Length length))
        {
            _ = context.CheckRange(length, minimum, maximum, pointer);
        }
    }

    private static bool IsDeck(string target)
    {
        return string.Equals(target, "deck", StringComparison.Ordinal);
    }

    private static (TagCollection Tags, ElementRef Reference) TagsOf(ApplyContext context, string target)
    {
        if (IsDeck(target))
        {
            return (context.Presentation.CustomData.Tags, ElementRef.Deck);
        }

        return context.ResolveTarget<object>(target) switch
        {
            Shape shape => (shape.CustomData.Tags, ElementRef.Of(shape)),
            SlideBase page => (page.CustomData.Tags, ElementRef.Of(page)),
            _ => (context.Presentation.CustomData.Tags, ElementRef.Deck),
        };
    }
}
