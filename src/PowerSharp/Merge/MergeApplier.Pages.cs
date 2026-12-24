// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.Formats.Pptx.Animation;
using PowerSharp.Formatting;
using PowerSharp.Shapes;

namespace PowerSharp.Diffing;

// What a page has: its own properties and its shapes.
internal sealed partial class MergeApplier
{
    private void MergePage(SlideBase ancestor, SlideBase own, SlideBase theirs)
    {
        SavedPage? was = _savedBase.Find(ancestor);
        SavedPage? now = _savedOurs.Find(own);
        SavedPage? other = _savedTheirs.Find(theirs);
        if (was is null || now is null || other is null || SavedPage.AreEqual(was, other))
        {
            return;
        }

        var pair = new PagePair(this, ancestor, own, theirs) { Was = was, Now = now, Other = other };
        MergeShapes(pair);

        // The timing names shapes by their IDs, so it comes after them.
        foreach (string property in was.Properties.Keys.Union(other.Properties.Keys).Union(now.Properties.Keys).OrderBy(static name => name == "timing").ThenBy(static name => name, StringComparer.Ordinal).ToArray())
        {
            MergePageProperty(pair, property);
        }
    }

    private void MergePageProperty(PagePair pair, string property)
    {
        if (property is "notesSlide" or "comments")
        {
            // They have their own merge.
            return;
        }

        string? was = pair.Was!.Properties.GetValueOrDefault(property);
        string? now = pair.Now!.Properties.GetValueOrDefault(property);
        string? other = pair.Other!.Properties.GetValueOrDefault(property);
        MergeDecision decision = ConflictResolver.Decide(was, now, other);
        if (decision == MergeDecision.Keep)
        {
            return;
        }

        MergePlace place = PlaceOf(KindOf(pair.Own), pair.Ancestor, pair.Own, pair.Their);
        if (decision == MergeDecision.Conflict)
        {
            if (property == "theme" && pair is { Ancestor: SlideMaster old, Own: SlideMaster mine, Their: SlideMaster another })
            {
                MergeTheme(place, old, mine, another);
                return;
            }

            (string name, JsonElement a, JsonElement b, JsonElement c) = DescribeProperty(pair, property, was, now, other);
            if (_conflicts.Add(place, name, a, b, c, canCopy: pair.Own is Slide) != MergeResolution.Theirs)
            {
                return;
            }
        }

        if (TakePageProperty(pair, property))
        {
            if (property != "layout")
            {
                // A layout can have another ID in the merged deck.
                _checks.Add(new Check(null, null, null, property, pair.Own, pair.Their) { BasePage = pair.Ancestor });
            }
        }
        else
        {
            (string name, JsonElement a, JsonElement b, JsonElement c) = DescribeProperty(pair, property, was, now, other);
            _conflicts.Refuse(place, name, a, b, c);
        }
    }

    // The names of the diff where it has one.
    private static (string Name, JsonElement Was, JsonElement Now, JsonElement Other) DescribeProperty(PagePair pair, string property, string? was, string? now, string? other)
    {
        return property switch
        {
            "@name" => ("name", ChangeSink.Quote(pair.Ancestor.Name), ChangeSink.Quote(pair.Own.Name), ChangeSink.Quote(pair.Their.Name)),
            "@show" => ("hidden", Hidden(pair.Ancestor), Hidden(pair.Own), Hidden(pair.Their)),
            "bg" => ("background", Background(pair.Ancestor), Background(pair.Own), Background(pair.Their)),
            "layout" => ("layout", Layout(pair.Ancestor), Layout(pair.Own), Layout(pair.Their)),
            _ => (property.TrimStart('@'), Shorten(was), Shorten(now), Shorten(other)),
        };

        static JsonElement Hidden(SlideBase page)
        {
            return JsonElement.Parse(page is Slide { Hidden: true } ? "true" : "false");
        }

        static JsonElement Background(SlideBase page)
        {
            return ChangeSink.Quote(ShapeDetector.Describe(page.BackgroundOrNull?.Properties?.Fill) ?? (page.BackgroundOrNull?.StyleReference is { } style ? "style " + Number((int)style.Index) : null));
        }

        static JsonElement Layout(SlideBase page)
        {
            return ChangeSink.Quote((page as Slide)?.Layout?.Name);
        }
    }

    private bool TakePageProperty(PagePair pair, string property)
    {
        SlideBase own = pair.Own;
        SlideBase theirs = pair.Their;
        switch (property)
        {
            case "@name":
                own.Name = theirs.Name;
                return true;
            case "@show" when own is Slide slide:
                slide.Hidden = ((Slide)theirs).Hidden;
                return true;
            case "@showMasterSp" when own is Slide slide:
                slide.ShowMasterShapes = ((Slide)theirs).ShowMasterShapes;
                return true;
            case "@showMasterPhAnim" when own is Slide slide:
                slide.ShowMasterPlaceholderAnimations = ((Slide)theirs).ShowMasterPlaceholderAnimations;
                return true;
            case "@showMasterSp" when own is SlideLayout layout:
                layout.ShowMasterShapes = ((SlideLayout)theirs).ShowMasterShapes;
                return true;
            case "@showMasterPhAnim" when own is SlideLayout layout:
                layout.ShowMasterPlaceholderAnimations = ((SlideLayout)theirs).ShowMasterPlaceholderAnimations;
                return true;
            case "clrMapOvr" when own is Slide slide:
                slide.ColorMapOverride = ((Slide)theirs).ColorMapOverride?.Clone();
                return true;
            case "clrMapOvr" when own is SlideLayout layout:
                layout.ColorMapOverride = ((SlideLayout)theirs).ColorMapOverride?.Clone();
                return true;
            case "clrMap" when own is SlideMaster master:
                master.ColorMap = ((SlideMaster)theirs).ColorMap.Clone();
                return true;
            case "bg":
                TakeBackground(own, theirs);
                return true;
            case "transition":
                PageAnimationMapper.CopyTransition(theirs, own);
                PageCloner.ImportSounds(theirs, _importer);
                return true;
            case "timing" when pair.HasTheirIds:
                PageAnimationMapper.CopyTiming(theirs, own);
                PageCloner.ImportSounds(theirs, _importer);
                return true;
            case "layout" when own is Slide slide && theirs is Slide { Layout: { } layout }:
                slide.Layout = _layouts.GetValueOrDefault(layout) ?? CounterpartOf(layout);
                return true;
            case "theme" when own is SlideMaster master:
                master.Theme = ((SlideMaster)theirs).Theme.Clone();
                return true;
            default:
                return false;
        }
    }

    private void TakeBackground(SlideBase own, SlideBase theirs)
    {
        SlideBackground target = own.Background;
        SlideBackground? source = theirs.BackgroundOrNull;
        target.SetReadDetails(null);
        target.Properties = source?.Properties is { } properties ? _importer.Images.Map(properties) : null;
        target.StyleReference = source?.StyleReference;
        if (source?.BlackWhiteModeToken is { } token)
        {
            target.SetBlackWhiteModeFromToken(token);
        }
        else
        {
            target.BlackWhiteMode = null;
        }
    }

    // Both sides changed the theme: its colors and fonts are decided one by one.
    private void MergeTheme(MergePlace place, SlideMaster ancestor, SlideMaster own, SlideMaster theirs)
    {
        PowerSharp.Themes.Theme was = ancestor.Theme;
        PowerSharp.Themes.Theme now = own.Theme;
        PowerSharp.Themes.Theme other = theirs.Theme;
        MergePlace theme = place with { Kind = DiffElementKind.Theme };
        foreach (PowerSharp.Themes.ThemeColorSlot slot in Enum.GetValues<PowerSharp.Themes.ThemeColorSlot>())
        {
            if (Takes(theme, "colors." + slot, was.Colors[slot].ToString(), now.Colors[slot].ToString(), other.Colors[slot].ToString()))
            {
                now.Colors[slot] = other.Colors[slot];
            }
        }

        MergeFonts("fonts.major", was.Fonts.Major, now.Fonts.Major, other.Fonts.Major);
        MergeFonts("fonts.minor", was.Fonts.Minor, now.Fonts.Minor, other.Fonts.Minor);
        if (Takes(theme, "name", was.Name, now.Name, other.Name))
        {
            now.Name = other.Name;
        }

        _ = _bothThemes.Add(ancestor);
        if (_themeResidues.Contains(ancestor))
        {
            _conflicts.Refuse(theme, MergeConflict.Content, ChangeSink.Quote(was.Formats.Name), ChangeSink.Quote(now.Formats.Name), ChangeSink.Quote(other.Formats.Name));
        }

        void MergeFonts(string path, PowerSharp.Themes.ThemeFontCollection a, PowerSharp.Themes.ThemeFontCollection b, PowerSharp.Themes.ThemeFontCollection c)
        {
            if (Takes(theme, path + ".latin", a.Latin.Typeface, b.Latin.Typeface, c.Latin.Typeface))
            {
                b.Latin = c.Latin;
            }

            if (Takes(theme, path + ".eastAsian", a.EastAsian.Typeface, b.EastAsian.Typeface, c.EastAsian.Typeface))
            {
                b.EastAsian = c.EastAsian;
            }

            if (Takes(theme, path + ".complexScript", a.ComplexScript.Typeface, b.ComplexScript.Typeface, c.ComplexScript.Typeface))
            {
                b.ComplexScript = c.ComplexScript;
            }
        }
    }

    // Whether the merged deck gets the value of theirs; a conflict about something without a copy is recorded.
    private bool Takes(MergePlace place, string property, string? was, string? now, string? other)
    {
        return ConflictResolver.Decide(was, now, other) switch
        {
            MergeDecision.Take => true,
            MergeDecision.Conflict => _conflicts.Add(place, property, ChangeSink.Quote(was), ChangeSink.Quote(now), ChangeSink.Quote(other), canCopy: false) == MergeResolution.Theirs,
            _ => false,
        };
    }

    /// <summary>A page in the three decks.</summary>
    private sealed class PagePair
    {
        private readonly Dictionary<Shape, Shape> _ownOf = new(ReferenceEqualityComparer.Instance);

        internal PagePair(MergeApplier applier, SlideBase ancestor, SlideBase own, SlideBase theirs)
        {
            Ancestor = ancestor;
            Own = own;
            Their = theirs;
            Ours = applier._ours.Shapes(ancestor, own);
            Theirs = applier._theirs.Shapes(ancestor, theirs);
            foreach (Shape shape in Theirs.Side)
            {
                if (Theirs.BaseOf(shape) is { } was && Ours.SideOf(was) is { } mine)
                {
                    _ownOf.Add(shape, mine);
                }
            }
        }

        public SlideBase Ancestor { get; }

        public SlideBase Own { get; }

        public SlideBase Their { get; }

        public ShapePairs Ours { get; }

        public ShapePairs Theirs { get; }

        public SavedPage? Was { get; init; }

        public SavedPage? Now { get; init; }

        public SavedPage? Other { get; init; }

        /// <summary>Gets the shapes that came from theirs whole, whose connectors have to be glued again.</summary>
        public List<(Connector Own, Connector Their)> Connectors { get; } = [];

        /// <summary>Gets a value indicating whether every shape of theirs that is in the merged page has the same ID there.</summary>
        public bool HasTheirIds => Theirs.Side.All(shape => _ownOf.TryGetValue(shape, out Shape? own) && own.Tree is not null && own.Id == shape.Id);

        public Shape? OwnOf(Shape? theirs)
        {
            return theirs is null ? null : _ownOf.GetValueOrDefault(theirs);
        }

        public void Know(Shape theirs, Shape own)
        {
            _ownOf[theirs] = own;
        }
    }
}
