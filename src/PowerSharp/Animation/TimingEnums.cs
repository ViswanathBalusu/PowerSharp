// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Animation;

// The enumerations of the common time node (p:cTn, spec 20 section 3.4, FR-ANI-020, FR-ANI-025, FR-ANI-026, FR-ANI-029). Each one
// mirrors an ST_* simple type and ends with Unknown, which stands for a token the schema does not define; the token itself is kept
// by the property that holds the value (CommonTimeNode.PresetClassToken and its siblings, IR-ANI-005, spec 01 section 6.2).
// The properties that hold them are nullable, where null means that the attribute is absent.

/// <summary>
/// The kind of effect that a time node was created from (<c>p:cTn@presetClass</c>, <c>ST_TLTimeNodePresetClassType</c>, spec 20
/// section 3.4, FR-ANI-020, SR-ANI-012). The value of a node that has none is <see langword="null"/> in the model.
/// </summary>
public enum EffectClass
{
    /// <summary>An entrance effect (<c>entr</c>).</summary>
    Entrance,

    /// <summary>An exit effect (<c>exit</c>).</summary>
    Exit,

    /// <summary>An emphasis effect (<c>emph</c>).</summary>
    Emphasis,

    /// <summary>A motion path effect (<c>path</c>).</summary>
    MotionPath,

    /// <summary>An OLE action verb (<c>verb</c>).</summary>
    OleVerb,

    /// <summary>A media call, such as play, pause or stop (<c>mediacall</c>).</summary>
    MediaCall,

    /// <summary>A token that the schema does not define; <see cref="CommonTimeNode.PresetClassToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// What a time node does when it is started again while it is active (<c>p:cTn@restart</c>, <c>ST_TLTimeNodeRestartType</c>, spec
/// 20 section 3.4, FR-ANI-025, SR-ANI-015).
/// </summary>
public enum TimeNodeRestart
{
    /// <summary>The node restarts every time it is started (<c>always</c>).</summary>
    Always,

    /// <summary>The node restarts only when it is not active (<c>whenNotActive</c>).</summary>
    WhenNotActive,

    /// <summary>The node never restarts (<c>never</c>).</summary>
    Never,

    /// <summary>A token that the schema does not define; <see cref="CommonTimeNode.RestartToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// What a time node does after its active duration ends (<c>p:cTn@fill</c>, <c>ST_TLTimeNodeFillType</c>, spec 20 section 3.4,
/// FR-ANI-025, SR-ANI-015).
/// </summary>
public enum TimeNodeFill
{
    /// <summary>The effect is removed (<c>remove</c>).</summary>
    Remove,

    /// <summary>The final state is frozen (<c>freeze</c>).</summary>
    Freeze,

    /// <summary>The final state is held until the parent ends (<c>hold</c>).</summary>
    Hold,

    /// <summary>The final state is held until the slide transition (<c>transition</c>).</summary>
    Transition,

    /// <summary>A token that the schema does not define; <see cref="CommonTimeNode.FillToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// How a time node is synchronized with its parent (<c>p:cTn@syncBehavior</c>, <c>ST_TLTimeNodeSyncType</c>, spec 20 section 3.4,
/// FR-ANI-026, SR-ANI-015).
/// </summary>
public enum TimeNodeSync
{
    /// <summary>The node may drift from the timeline of its parent (<c>canSlip</c>).</summary>
    CanSlip,

    /// <summary>The node is locked to the timeline of its parent (<c>locked</c>).</summary>
    Locked,

    /// <summary>A token that the schema does not define; <see cref="CommonTimeNode.SyncBehaviorToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// The click that a time node is related to (<c>p:cTn@masterRel</c>, <c>ST_TLTimeNodeMasterRelation</c>, spec 20 section 3.4,
/// FR-ANI-026, SR-ANI-015).
/// </summary>
public enum MasterRelation
{
    /// <summary>The same click as the master node (<c>sameClick</c>).</summary>
    SameClick,

    /// <summary>The last click of the master node (<c>lastClick</c>).</summary>
    LastClick,

    /// <summary>The next click of the master node (<c>nextClick</c>).</summary>
    NextClick,

    /// <summary>A token that the schema does not define; <see cref="CommonTimeNode.MasterRelationToken"/> keeps it.</summary>
    Unknown,
}

/// <summary>
/// The role of a time node in the structure that PowerPoint writes (<c>p:cTn@nodeType</c>, <c>ST_TLTimeNodeType</c>, spec 20
/// section 3.4, FR-ANI-029, SR-ANI-017).
/// </summary>
public enum TimeNodeType
{
    /// <summary>An effect that starts on a click (<c>clickEffect</c>).</summary>
    ClickEffect,

    /// <summary>An effect that starts with the previous one (<c>withEffect</c>).</summary>
    WithEffect,

    /// <summary>An effect that starts after the previous one (<c>afterEffect</c>).</summary>
    AfterEffect,

    /// <summary>The main sequence of the slide (<c>mainSeq</c>).</summary>
    MainSequence,

    /// <summary>An interactive sequence, started by a trigger (<c>interactiveSeq</c>).</summary>
    InteractiveSequence,

    /// <summary>The group of a paragraph build that starts on a click (<c>clickPar</c>).</summary>
    ClickParagraph,

    /// <summary>A group of effects that start together (<c>withGroup</c>).</summary>
    WithGroup,

    /// <summary>A group of effects that start after the previous group (<c>afterGroup</c>).</summary>
    AfterGroup,

    /// <summary>The root of the timing tree (<c>tmRoot</c>).</summary>
    TimingRoot,

    /// <summary>A token that the schema does not define; <see cref="CommonTimeNode.NodeTypeToken"/> keeps it.</summary>
    Unknown,
}
