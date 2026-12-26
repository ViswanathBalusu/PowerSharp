// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;
using PowerSharp.SmartArt;

namespace PowerSharp;

/// <summary>
/// Chooses the layout of the target for each slide of an import, and copies masters and layouts when the policy asks for it (spec 07 section 6.7 step 2, FR-DOM-281, FR-DOM-282, T07.14.03).
/// The slides of one import share what it copied.
/// </summary>
internal sealed class LayoutResolver
{
    private readonly Presentation _target;
    private readonly CloneOptions _options;
    private readonly ShapeImporter _importer;
    private readonly ContentHasher _sourceHashes;
    private readonly ContentHasher _targetHashes;
    private readonly Dictionary<SlideLayout, SlideLayout> _layouts = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<SlideMaster, SlideMaster> _masters = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideMaster> _added = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<SlideLayout> _kept = new(ReferenceEqualityComparer.Instance);

    /// <summary>Initializes the resolver of one import.</summary>
    /// <param name="importer">The import.</param>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">The master or the layout of the options is not one of the target.</exception>
    public LayoutResolver(ShapeImporter importer, CloneOptions options)
    {
        ArgumentNullException.ThrowIfNull(importer);
        ArgumentNullException.ThrowIfNull(options);
        _importer = importer;
        _target = importer.Target;
        _options = options;
        _sourceHashes = new ContentHasher(importer.Source);
        _targetHashes = new ContentHasher(importer.Target);
        ThrowIfInvalid(importer.Target, options);
    }

    /// <summary>Gets the masters that were there and are used.</summary>
    public List<SlideMaster> ReusedMasters { get; } = [];

    /// <summary>Gets the masters that were copied.</summary>
    public List<SlideMaster> CopiedMasters { get; } = [];

    /// <summary>Gets the layouts that were there and are used.</summary>
    public List<SlideLayout> ReusedLayouts { get; } = [];

    /// <summary>Gets the layouts that were copied.</summary>
    public List<SlideLayout> CopiedLayouts { get; } = [];

    /// <summary>Checks that what the options name belongs to the presentation.</summary>
    /// <param name="target">The presentation.</param>
    /// <param name="options">The options.</param>
    /// <exception cref="ArgumentException">Something does not.</exception>
    public static void ThrowIfInvalid(Presentation target, CloneOptions options)
    {
        if (options.TargetMaster is { } master && !target.Masters.Contains(master))
        {
            throw new ArgumentException("CloneOptions.TargetMaster is not one of the slide masters of the presentation that receives the slides.", nameof(options));
        }

        if (options.TargetSection is { } section && target.SectionsOrNull?.Contains(section) != true)
        {
            throw new ArgumentException("CloneOptions.TargetSection is not one of the sections of the presentation that receives the slides.", nameof(options));
        }

        if (options.Layout is ImportLayoutPolicy.UseLayoutPolicy { Layout: var layout } && (layout.Master is not { } owner || !target.Masters.Contains(owner)))
        {
            throw new ArgumentException("The layout of ImportLayoutPolicy.UseLayout is not one of the layouts of the presentation that receives the slides.", nameof(options));
        }
    }

    /// <summary>Gives the layout for the copy of a slide.</summary>
    /// <param name="slide">The slide of the source.</param>
    /// <param name="isSourceLook">Whether the layout has the content of the layout of the slide, so that the placeholders are bound as they are.</param>
    /// <returns>The layout of the target.</returns>
    public SlideLayout Resolve(Slide slide, out bool isSourceLook)
    {
        ArgumentNullException.ThrowIfNull(slide);
        if (_options.Layout is ImportLayoutPolicy.UseLayoutPolicy { Layout: var chosen })
        {
            isSourceLook = false;
            return Reuse(chosen);
        }

        if (slide.Layout is not { } source)
        {
            isSourceLook = false;
            return Reuse(FirstOf(TargetMaster));
        }

        if (!_layouts.TryGetValue(source, out SlideLayout? layout))
        {
            layout = _options.Layout is ImportLayoutPolicy.KeepSourceFormattingPolicy || TargetMaster is null ? Keep(source) : Match(source, TargetMaster);
            _layouts.Add(source, layout);
        }

        isSourceLook = _kept.Contains(layout);
        return layout;
    }

    private SlideMaster? TargetMaster => _options.TargetMaster ?? (_target.Masters.Count > 0 ? _target.Masters[0] : null);

    private SlideLayout Keep(SlideLayout source)
    {
        SlideMaster master = KeepMaster(source.Master ?? throw new ArgumentException("The layout '" + source.Name + "' of an imported slide has no master."));
        string hash = _sourceHashes.Hash(source);
        SlideLayout? equal = _added.Contains(master) ? null : master.Layouts.FirstOrDefault(layout => _targetHashes.Hash(layout) == hash);
        SlideLayout kept = equal is null ? Copy(source, master) : Reuse(equal);
        _ = _kept.Add(kept);
        return kept;
    }

    private SlideMaster KeepMaster(SlideMaster source)
    {
        if (_masters.TryGetValue(source, out SlideMaster? known))
        {
            return known;
        }

        string hash = _sourceHashes.Hash(source);
        SlideMaster? master = _target.Masters.FirstOrDefault(candidate => !_added.Contains(candidate) && _targetHashes.Hash(candidate) == hash);
        if (master is null)
        {
            master = PageCloner.Clone(source, _importer, withLayouts: false);
            _target.Masters.AttachLast(master);
            _ = _added.Add(master);
            CopiedMasters.Add(master);
        }

        _masters.Add(source, master);
        return master;
    }

    private SlideLayout Match(SlideLayout source, SlideMaster master)
    {
        SlideLayout? sameType = null;
        SlideLayout? sameName = null;
        foreach (SlideLayout layout in master.Layouts)
        {
            bool isType = string.Equals(layout.LayoutTypeToken, source.LayoutTypeToken, StringComparison.Ordinal);
            bool isName = string.Equals(layout.Name, source.Name, StringComparison.OrdinalIgnoreCase);
            if (isType && isName)
            {
                return Reuse(layout);
            }

            sameType ??= isType ? layout : null;
            sameName ??= isName ? layout : null;
        }

        return (sameType ?? sameName) is { } match ? Reuse(match)
            : _options.AllowCopyMissingLayout ? Copy(source, master)
            : Reuse(FirstOf(master));
    }

    private static SlideLayout FirstOf(SlideMaster? master)
    {
        return (master is { Layouts.Count: > 0 } ? master.Layouts[0] : null) ?? throw new InvalidOperationException("The slides cannot be imported: the master that they are matched with has no layouts.");
    }

    private SlideLayout Copy(SlideLayout source, SlideMaster master)
    {
        SlideLayout copy = PageCloner.Clone(source, _importer);
        master.Layouts.AttachLast(copy);
        SmartArtThemeFonts.OnCopied(source, copy);
        CopiedLayouts.Add(copy);
        NoteMaster(master);
        return copy;
    }

    private SlideLayout Reuse(SlideLayout layout)
    {
        if (!ReusedLayouts.Contains(layout) && !CopiedLayouts.Contains(layout))
        {
            ReusedLayouts.Add(layout);
        }

        NoteMaster(layout.Master!);
        return layout;
    }

    private void NoteMaster(SlideMaster master)
    {
        if (!_added.Contains(master) && !ReusedMasters.Contains(master))
        {
            ReusedMasters.Add(master);
        }
    }
}
