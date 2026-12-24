// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// The common time node of a <see cref="TimeNode"/> (<c>p:cTn</c>): its ID, preset, timing, build and node type attributes, and
/// its child and sub nodes (spec 20 sections 3.2 and 3.4, FR-ANI-003, FR-ANI-020 to FR-ANI-029, FR-ANI-031, IR-ANI-005). Every time
/// node owns exactly one, which it exposes as <see cref="TimeNode.Timing"/>.
/// </summary>
/// <remarks>
/// <para>
/// The attributes are declared values (spec 01 section 6.2, FR-ANI-031, SR-ANI-019): <see langword="null"/> means that the
/// attribute is absent and is not written; a value equal to the schema default is still declared and is written as set. The
/// effective values come from <see cref="GetEffective"/>. The condition lists, the end synchronization and the iteration are
/// members of the same class (<c>CommonTimeNode.Conditions.cs</c>).
/// </para>
/// <para>
/// The enumerations (<see cref="PresetClass"/>, <see cref="Restart"/>, <see cref="Fill"/>, <see cref="SyncBehavior"/>,
/// <see cref="MasterRelation"/> and <see cref="NodeType"/>) end with <c>Unknown</c>, for a token that the schema does not define.
/// The token of such a value, and the schema token of any other, is available from the property with the suffix
/// <c>Token</c>. An unknown value only comes from a file: assigning <c>Unknown</c> throws, except when it is already the value.
/// </para>
/// </remarks>
public sealed partial class CommonTimeNode : ModelNode
{
    private uint _id;
    private bool _hasId;

    // The allocator that holds _id as reserved: the one of the timing the node was last part of, or null for an ID read from a file
    // that no timing has reserved yet.
    private TimeNodeIdAllocator? _idScope;

    // Allocated on first use: a slide has thousands of nodes, of which few have one of these values.
    private Rare? _rare;

    private int? _presetId;
    private string? _presetClass;
    private int? _presetSubtype;
    private TimeValue? _duration;
    private Ratio? _decelerate;
    private string? _fill;
    private string? _timeFilter;
    private uint? _groupId;
    private string? _nodeType;

    /// <summary>Initializes the common time node for the node that adopts it, without declared attributes and without an ID.</summary>
    internal CommonTimeNode()
    {
    }

    /// <summary>
    /// Gets the ID of the node (<c>id</c>), unique in its <see cref="SlideTiming"/> (invariant 1 of section 3.11). An ID read from a
    /// file is kept. A node that is added to a timing without an ID gets a new one, above every ID the timing ever used; an ID is
    /// never reused within the life of the timing, also not after the node was removed. The value is 0 while the node has no ID, that
    /// is while it was neither read from a file nor part of a timing.
    /// </summary>
    public uint Id => _id;

    /// <summary>Gets the ordered child nodes (<c>p:childTnLst</c>); only a time container accepts nodes (FR-ANI-004, FR-ANI-005).</summary>
    public TimeNodeList Children => Node.Children;

    /// <summary>Gets the ordered sub nodes (<c>p:subTnLst</c>), which any kind of node may have (FR-ANI-004).</summary>
    public TimeNodeList SubNodes => Node.SubNodes;

    /// <summary>
    /// Gets or sets the ID of the preset that the node was created from (<c>presetID</c>), or <see langword="null"/> when the
    /// attribute is absent.
    /// </summary>
    public int? PresetId
    {
        get => _presetId;
        set => ModelProperty.Set(this, ref _presetId, value);
    }

    /// <summary>
    /// Gets or sets the class of the preset (<c>presetClass</c>), or <see langword="null"/> when the attribute is absent. A token
    /// that the schema does not define is <see cref="EffectClass.Unknown"/> and <see cref="PresetClassToken"/> keeps it.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="EffectClass"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="EffectClass.Unknown"/> and the node does not have an unknown class.</exception>
    public EffectClass? PresetClass
    {
        get => TimingTokens.EffectClasses.ValueOf(_presetClass);
        set => SetEnum(ref _presetClass, TimingTokens.EffectClasses, value);
    }

    /// <summary>Gets the <c>presetClass</c> token that is written: the schema token or the raw token of an unknown class; <see langword="null"/> when absent.</summary>
    public string? PresetClassToken => _presetClass;

    /// <summary>
    /// Gets or sets the subtype of the preset (<c>presetSubtype</c>), which selects a variant such as a direction, or
    /// <see langword="null"/> when the attribute is absent.
    /// </summary>
    public int? PresetSubtype
    {
        get => _presetSubtype;
        set => ModelProperty.Set(this, ref _presetSubtype, value);
    }

    /// <summary>
    /// Gets or sets the simple duration of the node (<c>dur</c>): milliseconds or indefinite; <see langword="null"/> when the
    /// attribute is absent (FR-ANI-021).
    /// </summary>
    public TimeValue? Duration
    {
        get => _duration;
        set => ModelProperty.Set(this, ref _duration, value);
    }

    /// <summary>
    /// Gets or sets the number of repetitions (<c>repeatCount</c>), fractional or indefinite; <see langword="null"/> when the
    /// attribute is absent, which means one repetition (FR-ANI-022).
    /// </summary>
    public RepeatCount? RepeatCount
    {
        get => _rare?.RepeatCount;
        set => SetRare(static rare => ref rare.RepeatCount, value);
    }

    /// <summary>
    /// Gets or sets the time during which the node repeats (<c>repeatDur</c>): milliseconds or indefinite; <see langword="null"/>
    /// when the attribute is absent (FR-ANI-021).
    /// </summary>
    public TimeValue? RepeatDuration
    {
        get => _rare?.RepeatDuration;
        set => SetRare(static rare => ref rare.RepeatDuration, value);
    }

    /// <summary>
    /// Gets or sets the speed of the node's local time (<c>spd</c>), where <see cref="Ratio.One"/> is 100%; a negative value plays
    /// in reverse. <see langword="null"/> when the attribute is absent (FR-ANI-023).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is zero, which would stop time.</exception>
    public Ratio? Speed
    {
        get => _rare?.Speed;
        set
        {
            if (value is { Units: 0 })
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Speed cannot be zero: a node that does not advance never ends. Use a negative ratio to play in reverse.");
            }

            _ = SetRare(static rare => ref rare.Speed, value);
        }
    }

    /// <summary>
    /// Gets or sets the fraction of the simple duration over which the node speeds up (<c>accel</c>), from 0 to 1; <see langword="null"/>
    /// when the attribute is absent (FR-ANI-024).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 0 or above 1.</exception>
    /// <exception cref="ArgumentException">The value plus <see cref="Decelerate"/> is above 1.</exception>
    public Ratio? Accelerate
    {
        get => _rare?.Accelerate;
        set
        {
            CheckEase(value, _decelerate, nameof(Accelerate), nameof(Decelerate), nameof(value));
            _ = SetRare(static rare => ref rare.Accelerate, value);
        }
    }

    /// <summary>
    /// Gets or sets the fraction of the simple duration over which the node slows down (<c>decel</c>), from 0 to 1;
    /// <see langword="null"/> when the attribute is absent (FR-ANI-024).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is below 0 or above 1.</exception>
    /// <exception cref="ArgumentException">The value plus <see cref="Accelerate"/> is above 1.</exception>
    public Ratio? Decelerate
    {
        get => _decelerate;
        set
        {
            CheckEase(value, _rare?.Accelerate, nameof(Decelerate), nameof(Accelerate), nameof(value));
            ModelProperty.Set(this, ref _decelerate, value);
        }
    }

    /// <summary>
    /// Gets or sets whether the node plays backwards after it played forwards (<c>autoRev</c>); <see langword="null"/> when the
    /// attribute is absent (FR-ANI-025).
    /// </summary>
    public bool? AutoReverse
    {
        get => _rare?.AutoReverse;
        set => SetRare(static rare => ref rare.AutoReverse, value);
    }

    /// <summary>
    /// Gets or sets whether the node restarts when it is started while active (<c>restart</c>); <see langword="null"/> when the
    /// attribute is absent (FR-ANI-025).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TimeNodeRestart"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TimeNodeRestart.Unknown"/> and the node does not have an unknown value.</exception>
    public TimeNodeRestart? Restart
    {
        get => TimingTokens.Restarts.ValueOf(_rare?.Restart);
        set => SetRareEnum(static rare => ref rare.Restart, TimingTokens.Restarts, value);
    }

    /// <summary>Gets the <c>restart</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? RestartToken => _rare?.Restart;

    /// <summary>
    /// Gets or sets what the node does after its active duration (<c>fill</c>); <see langword="null"/> when the attribute is
    /// absent (FR-ANI-025).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TimeNodeFill"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TimeNodeFill.Unknown"/> and the node does not have an unknown value.</exception>
    public TimeNodeFill? Fill
    {
        get => TimingTokens.Fills.ValueOf(_fill);
        set => SetEnum(ref _fill, TimingTokens.Fills, value);
    }

    /// <summary>Gets the <c>fill</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? FillToken => _fill;

    /// <summary>
    /// Gets or sets how the node is synchronized with its parent (<c>syncBehavior</c>); <see langword="null"/> when the attribute
    /// is absent (FR-ANI-026).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TimeNodeSync"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TimeNodeSync.Unknown"/> and the node does not have an unknown value.</exception>
    public TimeNodeSync? SyncBehavior
    {
        get => TimingTokens.Syncs.ValueOf(_rare?.SyncBehavior);
        set => SetRareEnum(static rare => ref rare.SyncBehavior, TimingTokens.Syncs, value);
    }

    /// <summary>Gets the <c>syncBehavior</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? SyncBehaviorToken => _rare?.SyncBehavior;

    /// <summary>
    /// Gets or sets the filter of the node's time (<c>tmFilter</c>), kept verbatim; <see langword="null"/> when the attribute is
    /// absent. An empty string is a declared, empty filter (FR-ANI-027).
    /// </summary>
    public string? TimeFilter
    {
        get => _timeFilter;
        set => ModelProperty.Set(this, ref _timeFilter, value);
    }

    /// <summary>
    /// Gets or sets the filter of the events that the node handles (<c>evtFilter</c>), kept verbatim, for example
    /// <c>cancelBubble</c>; <see langword="null"/> when the attribute is absent. An empty string is a declared, empty filter
    /// (FR-ANI-027).
    /// </summary>
    public string? EventFilter
    {
        get => _rare?.EventFilter;
        set => SetRare(static rare => ref rare.EventFilter, value);
    }

    /// <summary>
    /// Gets or sets whether the node's target is displayed while the node is active (<c>display</c>); <see langword="null"/> when
    /// the attribute is absent (FR-ANI-026).
    /// </summary>
    public bool? Display
    {
        get => _rare?.Display;
        set => SetRare(static rare => ref rare.Display, value);
    }

    /// <summary>
    /// Gets or sets the click that the node is related to (<c>masterRel</c>); <see langword="null"/> when the attribute is absent
    /// (FR-ANI-026).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="Animation.MasterRelation"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="Animation.MasterRelation.Unknown"/> and the node does not have an unknown value.</exception>
    public MasterRelation? MasterRelation
    {
        get => TimingTokens.MasterRelations.ValueOf(_rare?.MasterRelation);
        set => SetRareEnum(static rare => ref rare.MasterRelation, TimingTokens.MasterRelations, value);
    }

    /// <summary>Gets the <c>masterRel</c> token that is written: the schema token or the raw token of an unknown value; <see langword="null"/> when absent.</summary>
    public string? MasterRelationToken => _rare?.MasterRelation;

    /// <summary>
    /// Gets or sets the build level of the node (<c>bldLvl</c>), the level of the text that a paragraph build animates;
    /// <see langword="null"/> when the attribute is absent (FR-ANI-028).
    /// </summary>
    public int? BuildLevel
    {
        get => _rare?.BuildLevel;
        set => SetRare(static rare => ref rare.BuildLevel, value);
    }

    /// <summary>
    /// Gets or sets the ID of the build group that the node belongs to (<c>grpId</c>), which links an effect to its build entry
    /// (FR-ANI-125); <see langword="null"/> when the attribute is absent (FR-ANI-028).
    /// </summary>
    public uint? GroupId
    {
        get => _groupId;
        set => ModelProperty.Set(this, ref _groupId, value);
    }

    /// <summary>
    /// Gets or sets whether the node is an effect that runs after an animation (<c>afterEffect</c>); <see langword="null"/> when
    /// the attribute is absent (FR-ANI-028).
    /// </summary>
    public bool? IsAfterEffect
    {
        get => _rare?.IsAfterEffect;
        set => SetRare(static rare => ref rare.IsAfterEffect, value);
    }

    /// <summary>
    /// Gets or sets the role of the node in the structure that PowerPoint writes (<c>nodeType</c>); <see langword="null"/> when the
    /// attribute is absent. A token that the schema does not define is <see cref="TimeNodeType.Unknown"/> and
    /// <see cref="NodeTypeToken"/> keeps it (FR-ANI-029).
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a member of <see cref="TimeNodeType"/>.</exception>
    /// <exception cref="ArgumentException">The value is <see cref="TimeNodeType.Unknown"/> and the node does not have an unknown type.</exception>
    public TimeNodeType? NodeType
    {
        get => TimingTokens.NodeTypes.ValueOf(_nodeType);
        set => SetEnum(ref _nodeType, TimingTokens.NodeTypes, value);
    }

    /// <summary>Gets the <c>nodeType</c> token that is written: the schema token or the raw token of an unknown type; <see langword="null"/> when absent.</summary>
    public string? NodeTypeToken => _nodeType;

    /// <summary>
    /// Gets or sets whether the node is a placeholder for the content of a shape placeholder (<c>nodePh</c>);
    /// <see langword="null"/> when the attribute is absent (FR-ANI-026).
    /// </summary>
    public bool? IsPlaceholderNode
    {
        get => _rare?.IsPlaceholderNode;
        set => SetRare(static rare => ref rare.IsPlaceholderNode, value);
    }

    /// <summary>Gets a value indicating whether the node has an ID: it was read from a file, or it is part of a timing.</summary>
    internal bool HasId => _hasId;

    /// <summary>Gets the allocator that holds the ID as reserved, or <see langword="null"/> for an ID that no timing reserved yet.</summary>
    internal TimeNodeIdAllocator? IdScope => _idScope;

    /// <inheritdoc/>
    internal override string DiagnosticName => "the common time node of " + Node.DiagnosticName;

    /// <summary>Notes that a value of the node or of one of its lists of values was set, for the writer (<see cref="Formats.Pptx.Animation.TimingDocument.IsChanged"/>).</summary>
    internal void MarkChanged()
    {
        Node.ReadSource.MarkChanged();
    }

    /// <inheritdoc />
    internal override void BeforeChangeRecorded()
    {
        MarkChanged();
    }

    /// <summary>
    /// Sets the ID read from the <c>id</c> attribute of a file. The ID is kept as read when the node joins a timing, unless it is
    /// used there already (FR-ANI-006).
    /// </summary>
    /// <param name="id">The ID.</param>
    /// <exception cref="InvalidOperationException">The node is part of a timing, whose allocator owns the IDs of its nodes.</exception>
    internal void SetFileId(uint id)
    {
        if (Node.FindTiming() is not null)
        {
            throw new InvalidOperationException(
                "Cannot set the ID of " + DiagnosticName + ": it is part of a timing, which allocates the IDs of its nodes. Set the ID before the node is added.");
        }

        _id = id;
        _hasId = true;
        _idScope = null;
    }

    /// <summary>Records that <paramref name="id"/> was reserved or allocated in <paramref name="scope"/> for this node.</summary>
    /// <param name="id">The ID.</param>
    /// <param name="scope">The allocator that now holds the ID.</param>
    /// <param name="journal">The journal that the allocation was reported to, or <see langword="null"/>.</param>
    internal void SetIssuedId(uint id, TimeNodeIdAllocator scope, IAllocatorJournal? journal)
    {
        IdChanging(journal);
        _id = id;
        _hasId = true;
        _idScope = scope;
    }

    /// <summary>Forgets the ID, so that the timing allocates a new one.</summary>
    /// <param name="journal">The journal of the open transaction, or <see langword="null"/>.</param>
    internal void ClearId(IAllocatorJournal? journal)
    {
        IdChanging(journal);
        _id = 0;
        _hasId = false;
        _idScope = null;
    }

    // The ID is not versioned on its own: it changes when the node joins a timing. The change journal restores it when that is undone, so
    // that a node that came from another timing goes back with the ID it had there; the allocator journal also covers a new node, whose
    // ID is free again after a rollback.
    private void IdChanging(IAllocatorJournal? journal)
    {
        ModelJournal.UnversionedFieldChanging(this, ref _id);
        ModelJournal.UnversionedFieldChanging(this, ref _hasId);
        ModelJournal.UnversionedFieldChanging(this, ref _idScope);
        journal?.IdAssigning(this, ref _id);
        journal?.IdAssigning(this, ref _hasId);
        journal?.IdAssigning(this, ref _idScope);
    }

    /// <summary>Sets the preset class from the <c>presetClass</c> attribute of a file; any token that is not in the schema is kept as <see cref="EffectClass.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetPresetClassFromToken(string token)
    {
        SetEnumFromToken(ref _presetClass, TimingTokens.EffectClasses, token);
    }

    /// <summary>Sets the restart from the <c>restart</c> attribute of a file; any token that is not in the schema is kept as <see cref="TimeNodeRestart.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetRestartFromToken(string token)
    {
        _ = SetRare(static rare => ref rare.Restart, TimingTokens.Restarts.Share(token));
    }

    /// <summary>Sets the fill from the <c>fill</c> attribute of a file; any token that is not in the schema is kept as <see cref="TimeNodeFill.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetFillFromToken(string token)
    {
        SetEnumFromToken(ref _fill, TimingTokens.Fills, token);
    }

    /// <summary>Sets the synchronization from the <c>syncBehavior</c> attribute of a file; any token that is not in the schema is kept as <see cref="TimeNodeSync.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetSyncBehaviorFromToken(string token)
    {
        _ = SetRare(static rare => ref rare.SyncBehavior, TimingTokens.Syncs.Share(token));
    }

    /// <summary>Sets the master relation from the <c>masterRel</c> attribute of a file; any token that is not in the schema is kept as <see cref="Animation.MasterRelation.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetMasterRelationFromToken(string token)
    {
        _ = SetRare(static rare => ref rare.MasterRelation, TimingTokens.MasterRelations.Share(token));
    }

    /// <summary>Sets the node type from the <c>nodeType</c> attribute of a file; any token that is not in the schema is kept as <see cref="TimeNodeType.Unknown"/>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal void SetNodeTypeFromToken(string token)
    {
        SetEnumFromToken(ref _nodeType, TimingTokens.NodeTypes, token);
    }

    // Accelerate and Decelerate are each a fraction of the simple duration from 0 to 1, and together they cannot exceed it (FR-ANI-024).
    private static void CheckEase(Ratio? value, Ratio? other, string name, string otherName, string paramName)
    {
        if (value is not { } ratio)
        {
            return;
        }

        if (ratio.Units < 0 || ratio.Units > Ratio.UnitsPerWhole)
        {
            throw new ArgumentOutOfRangeException(paramName, ratio, name + " must be between 0% and 100%.");
        }

        if (other is { } otherRatio && (long)ratio.Units + otherRatio.Units > Ratio.UnitsPerWhole)
        {
            throw new ArgumentException(
                name + " plus " + otherName + " cannot exceed 100%: " + name + " would be " + FormatPercent(ratio) + " and " + otherName
                + " is " + FormatPercent(otherRatio) + ". Lower " + otherName + " first or choose a smaller " + name + ".",
                paramName);
        }
    }

    private static string FormatPercent(Ratio ratio)
    {
        return ratio.Percent.ToString("0.###", CultureInfo.InvariantCulture) + "%";
    }

    private void SetEnum<TEnum>(ref string? field, TimingTokenTable<TEnum> table, TEnum? value)
        where TEnum : unmanaged, Enum
    {
        if (table.TryGetToken(field, value, out string? token))
        {
            ModelProperty.Set(this, ref field, token);
        }
    }

    private void SetEnumFromToken<TEnum>(ref string? field, TimingTokenTable<TEnum> table, string token)
        where TEnum : unmanaged, Enum
    {
        ModelProperty.Set(this, ref field, table.Share(token));
    }

    // Refers to a value in the rare ones, so that the setters need not repeat the rules of ModelProperty.
    private delegate ref T RareField<T>(Rare rare);

    // The node that owns this one from the start.
    private TimeNode Node => (TimeNode)Parent!;

    private bool SetRare<T>(RareField<T> field, T value)
    {
        if (_rare is null)
        {
            if (value is null)
            {
                return false;
            }

            _rare = new Rare();
        }

        return ModelProperty.Set(this, _rare, ref field(_rare), value);
    }

    private void SetRareEnum<TEnum>(RareField<string?> field, TimingTokenTable<TEnum> table, TEnum? value)
        where TEnum : unmanaged, Enum
    {
        if (table.TryGetToken(_rare is null ? null : field(_rare), value, out string? token))
        {
            _ = SetRare(field, token);
        }
    }

    private sealed class Rare
    {
        public Ratio? Accelerate;
        public bool? AutoReverse;
        public int? BuildLevel;
        public bool? Display;
        public string? EventFilter;
        public bool? IsAfterEffect;
        public bool? IsPlaceholderNode;
        public string? MasterRelation;
        public RepeatCount? RepeatCount;
        public TimeValue? RepeatDuration;
        public string? Restart;
        public Ratio? Speed;
        public string? SyncBehavior;
        public BehaviorList? Behaviors;
        public ConditionList? EndConditions;
        public TimeCondition? EndSync;
        public TextIteration? Iterate;
    }
}
