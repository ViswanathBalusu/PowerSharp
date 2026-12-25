# 20. Animation, timing and transitions

Status: Draft 0.1 · Area code: ANI · Epic: [E20](../backlog/E20-animation-transitions.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [04](04-core-primitives.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [15](15-media-ole-ink-zoom.md), [16](16-charts-model-data.md), [18](18-smartart.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- The timing tree of slides, slide layouts and slide masters (`p:timing`): time containers (`p:par`, `p:seq`, `p:excl`), common time node properties (`p:cTn` and every attribute), start and end conditions, triggers, end synchronization, iteration over text (`p:iterate`), sub-time-node lists, behaviors (`p:anim`, `p:animClr`, `p:animEffect`, `p:animMotion`, `p:animRot`, `p:animScale`, `p:set`, `p:cmd`), media nodes (`p:audio`, `p:video`), targets (`p:tgtEl`) and the build list (`p:bldLst`: `p:bldP`, `p:bldDgm`, `p:bldOleChart`, `p:bldGraphic`).
- The effect-level API over that tree: main and interactive sequences, effects identified by preset class, preset ID and preset subtype, triggers (on click, with previous, after previous, on shape click, on media bookmark), timing (delay, duration, repeat, rewind, auto-reverse, restart, speed, acceleration, deceleration), text builds (as one object, all paragraphs at once, by paragraph level 1–5, by word, by letter, background, reverse), after-animation actions (dim, hide, hide on next click), effect sounds, chart builds (by series, by category, by element) and SmartArt builds (one by one, by level), motion paths and formulas.
- The effect preset library: 157 effect type names (155 distinct presets plus two aliases) and 52 subtype names mapped to `presetClass`, `presetID` and `presetSubtype`, with behavior templates authored by the PowerSharp team from files it creates in PowerPoint (clean-room rule 5 of the [research README](../research/aspose-slides-inspection/README.md#clean-room-rules)).
- Slide transitions (`p:transition`) for all 57 transition kinds: 21 ECMA-376 kinds, the PowerPoint 2010 `p14` kinds, the PowerPoint 2013 `p15:prstTrans` presets and the `p159:morph` transition; options, speed, duration, advance on click, advance after time, start and stop sounds, and the `mc:AlternateContent` choice and fallback structure PowerPoint writes.
- The timeline evaluation engine in `PowerSharp.Rendering`: SMIL-style evaluation of the timing tree that produces the animated state of every target for a click step and time offset, click stepping, interactive trigger simulation, and frame enumeration used by [30](30-web-exports.md) (animated GIF, HTML5, frame player).
- Transition frame algorithms: for each transition kind, a function of progress that composes the outgoing and incoming page display lists ([03](03-display-list.md)).
- The rendering contribution: how scene construction ([24](24-scene-construction.md)) applies an animated state to a page.
- The AI surface: `DeckView` animation and transition fields, ref steps, the `setAnimation` and `setTransition` operation families and animation lint rules ([38](38-ai-agent-interface.md)).
- Current Microsoft 365 animation content: the 3D-model effects (Arrive, Turntable, Swing, Jump & Turn, Leave) on 3D-model graphic frames, ink replay and rewind effects, and current Morph markup, modelled and preserved losslessly and rendered with a defined fallback.
- Enhancements beyond the inventoried parity floor (rows marked "Enhancement:"): animation intents for agents, a reduced-motion evaluation mode, explainable timeline evaluation, per-step settled states, direction mirroring for right-to-left decks (used by chapter 40's RTL mirroring), click-step filmstrips for vision models and a reading-order lint rule.

Out of scope:

- Media objects, media parts, trimming, fades, bookmarks and playback settings of audio and video frames ([15](15-media-ole-ink-zoom.md)). This chapter only references media frames and bookmarks from timing nodes.
- The PPT binary animation records (`AnimationInfoAtom`, `BuildListContainer`, `ExtTimeNodeContainer` and related records of [MS-PPT]) and ODF SMIL animations (`anim:*`). Their mappings to this chapter's model live in [22](22-ppt-binary-io.md) and [23](23-odp-io.md).
- Presentation-level slide show settings (`p:showPr`: show type, loop, narration, pen color, custom shows) ([07](07-document-model.md)).
- Encoding of animated output (GIF, HTML5, frame sequences, players) ([30](30-web-exports.md)). PowerSharp never encodes video (non-goal in [00](00-overview.md)).
- Playing sounds, executing OLE verbs or macros. Commands and sounds are data; the engine only reports them as timeline events (section 8).
- Static rendering of shapes, text, charts and SmartArt themselves ([24](24-scene-construction.md), [17](17-charts-rendering.md), [18](18-smartart.md)).

## 2. Normative references

ADR-0008 (latest-standards policy) applies: the newest published edition of each reference is normative and older editions are supported for reading. For this chapter that is ECMA-376-1:2016 together with the latest revisions of [MS-PPTX], [MS-ODRAWXML] and [MS-OI29500]; the revisions the mappings were verified against are recorded in `docs/standards/README.md` (FR-GEN-005).

- ECMA-376-1:2016 §19.5 (PresentationML animation): elements `p:timing`, `p:tnLst`, `p:par`, `p:seq`, `p:excl`, `p:cTn`, `p:stCondLst`, `p:endCondLst`, `p:endSync`, `p:cond`, `p:tn`, `p:rtn`, `p:tgtEl`, `p:sldTgt`, `p:sndTgt`, `p:spTgt`, `p:inkTgt`, `p:bg`, `p:subSp`, `p:oleChartEl`, `p:txEl`, `p:charRg`, `p:pRg`, `p:graphicEl`, `p:iterate`, `p:tmAbs`, `p:tmPct`, `p:childTnLst`, `p:subTnLst`, `p:prevCondLst`, `p:nextCondLst`, `p:cBhvr`, `p:attrNameLst`, `p:attrName`, `p:anim`, `p:tavLst`, `p:tav`, `p:val`, `p:boolVal`, `p:intVal`, `p:fltVal`, `p:strVal`, `p:clrVal`, `p:animClr`, `p:by`, `p:from`, `p:to`, `p:rgb`, `p:hsl`, `p:animEffect`, `p:progress`, `p:animMotion`, `p:rCtr`, `p:animRot`, `p:animScale`, `p:set`, `p:cmd`, `p:audio`, `p:video`, `p:cMediaNode`, `p:bldLst`, `p:bldP`, `p:tmplLst`, `p:tmpl`, `p:bldDgm`, `p:bldOleChart`, `p:bldGraphic`, `p:bldAsOne`, `p:bldSub`; the formula syntax of the `fmla` attributes of `p:anim` and `p:tav`; and the attribute-name vocabulary of `p:attrName`.
- ECMA-376-1:2016 §19.7 (PresentationML simple types), in particular `ST_TLTime`, `ST_TLTimeNodeID`, `ST_TLTimeNodeType`, `ST_TLTimeNodePresetClassType`, `ST_TLTimeNodeRestartType`, `ST_TLTimeNodeFillType`, `ST_TLTimeNodeSyncType`, `ST_TLTimeNodeMasterRelation`, `ST_TLTriggerEvent`, `ST_TLTriggerRuntimeNode`, `ST_TLPreviousActionType`, `ST_TLNextActionType`, `ST_IterateType`, `ST_TLBehaviorAdditiveType`, `ST_TLBehaviorAccumulateType`, `ST_TLBehaviorTransformType`, `ST_TLBehaviorOverrideType`, `ST_TLAnimateBehaviorCalcMode`, `ST_TLAnimateBehaviorValueType`, `ST_TLTimeAnimateValueTime`, `ST_TLAnimateColorSpace`, `ST_TLAnimateColorDirection`, `ST_TLAnimateEffectTransition`, `ST_TLAnimateMotionBehaviorOrigin`, `ST_TLAnimateMotionPathEditMode`, `ST_TLCommandType`, `ST_TLParaBuildType`, `ST_TLDiagramBuildType`, `ST_TLOleChartBuildType`, `ST_TLChartSubelementType`, `ST_TransitionSpeed`, `ST_TransitionSideDirectionType`, `ST_TransitionCornerDirectionType`, `ST_TransitionEightDirectionType`, `ST_TransitionInOutDirectionType`, `ST_Direction`.
- ECMA-376-1:2016 PresentationML slide transitions: element `p:transition` (attributes `spd`, `advClick`, `advTm`) and its children `p:blinds`, `p:checker`, `p:circle`, `p:comb`, `p:cover`, `p:cut`, `p:diamond`, `p:dissolve`, `p:fade`, `p:newsflash`, `p:plus`, `p:pull`, `p:push`, `p:random`, `p:randomBar`, `p:split`, `p:strips`, `p:wedge`, `p:wheel`, `p:wipe`, `p:zoom`, `p:sndAc`, `p:stSnd`, `p:snd`, `p:endSnd`, `p:extLst`.
- ECMA-376-1:2016 DrawingML animation elements used inside PresentationML targets and builds: `a:bldChart` (`ST_AnimationChartBuildType`), `a:bldDgm` (`ST_AnimationDgmBuildType`), `a:chart` (`CT_AnimationChartElement`, `ST_ChartBuildStep`), `a:dgm` (`CT_AnimationDgmElement`, `ST_DgmBuildStep`).
- ECMA-376-3:2015 (Markup Compatibility and Extensibility): `mc:AlternateContent`, `mc:Choice@Requires`, `mc:Fallback`, `mc:Ignorable`.
- [MS-PPTX] (latest revision): PowerPoint 2010 extensions in namespace `http://schemas.microsoft.com/office/powerpoint/2010/main` (`p14`): transition elements `p14:vortex`, `p14:switch`, `p14:flip`, `p14:ripple`, `p14:honeycomb`, `p14:prism`, `p14:doors`, `p14:window`, `p14:ferris`, `p14:gallery`, `p14:conveyor`, `p14:pan`, `p14:glitter`, `p14:warp`, `p14:flythrough`, `p14:flash`, `p14:shred`, `p14:reveal`, `p14:wheelReverse`, the transition attribute `p14:dur`, and the media bookmark trigger extensions; PowerPoint 2013 extensions in `http://schemas.microsoft.com/office/powerpoint/2012/main` (`p15`): `p15:prstTrans` (`prst`, `invX`, `invY`); PowerPoint 2016 extensions in `http://schemas.microsoft.com/office/powerpoint/2015/09/main` (`p159`): `p159:morph` (`option`).
- [MS-PPTX] and [MS-ODRAWXML] (latest revisions): the timing, extension and alternate-content markup current PowerPoint writes for 3D-model effects on 3D-model graphic frames (`am3d`, `http://schemas.microsoft.com/office/drawing/2017/model3d`, frames owned by [15](15-media-ole-ink-zoom.md)) and for ink replay effects; the exact forms are compiled from files the team creates in current PowerPoint (FR-ANI-182).
- [MS-OI29500] (latest revision): PowerPoint implementation notes for ECMA-376 Part 1 §19.5 and the transition elements; cited per requirement where PowerPoint deviates.
- W3C SMIL 3.0 (Recommendation, 2008-12-01), Timing and Synchronization: begin and end resolution, simple and active durations, `repeatCount`, `repeatDur`, `fill`, `restart`, `endsync`, `par`/`seq`/`excl` semantics, and the time manipulations `accelerate`, `decelerate`, `autoReverse` and `speed`.
- W3C SMIL Animation (Recommendation, 2001-09-04): `from`/`to`/`by` semantics, `calcMode`, `additive`, `accumulate` and the animation sandwich model.
- WCAG 2.2: §2.3.1 Three Flashes or Below Threshold, §2.2.2 Pause, Stop, Hide, §2.3.3 Animation from Interactions (lint rules in section 12).
- UAX #29 (Unicode Text Segmentation) at the revision of [12](12-fonts-text-layout.md): word and grapheme-cluster boundaries for iteration by word and by letter.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Timing tree | The tree under `p:timing/p:tnLst`: one root parallel container (`nodeType="tmRoot"`) holding sequences, containers, behaviors and media nodes |
| Time node | Any node of the timing tree; each carries a common time node (`p:cTn`) with an ID unique within the tree |
| Time container | `p:par` (children run in parallel), `p:seq` (children run one after another), `p:excl` (at most one child active) |
| Behavior | A leaf time node that changes target attributes over its active duration (`p:anim`, `p:animClr`, `p:animEffect`, `p:animMotion`, `p:animRot`, `p:animScale`, `p:set`, `p:cmd`) |
| Effect | The `p:par` whose `p:cTn` carries `presetClass` (and usually `presetID`, `presetSubtype`, `grpId`, `nodeType` `clickEffect`, `withEffect` or `afterEffect`); what PowerPoint's animation pane lists as one line |
| Main sequence | The `p:seq` with `nodeType="mainSeq"`, advanced by clicks or the next-slide command |
| Interactive sequence | A `p:seq` with `nodeType="interactiveSeq"` started by clicking a trigger shape or by reaching a media bookmark |
| Click group | Child `p:par` of a sequence that waits for a click (`delay="indefinite"`); one click step |
| With group, after group | Second-level `p:par` inside a click group; effects in one group start together; each later group starts after the previous group ends |
| Trigger | How an effect starts: on click (new click group), with previous (same group), after previous (new group in the same click group); or how an interactive sequence starts |
| Build | A `p:bldLst` entry that tells PowerPoint how a shape's text, chart or diagram is built up (by paragraph, series, category, node) and links effects to it through `grpId` |
| Preset | A named effect identified by (`presetClass`, `presetID`) with a subtype (`presetSubtype`) |
| Template | The timing subtree PowerSharp writes for a preset and subtype, authored by the team |
| Simple duration, active duration | SMIL terms: one iteration of a node (`dur`) and the whole time it is active including repeats (`repeatCount`, `repeatDur`, `autoRev`) |
| Fill | What a node's effect does after its active duration: removed, frozen, held until the parent ends, or held until the slide transition |
| Animated state | The values the engine computes for every target at a position in the timeline: visibility, offset, scale, rotation, opacity, colors, filter progress, per-text-range visibility |
| Click step | Position in the main sequence: step 0 is before the first click; step *k* is after the *k*-th click |
| Transition progress | Value *p* in [0, 1] from the first frame of a slide transition (outgoing page) to its last (incoming page) |

### 3.2 Units and value types

| Format type | Model type | Notes |
|---|---|---|
| `ST_TLTime` (unsigned milliseconds or `indefinite`) | `TimeValue` (`readonly record struct`: `TimeSpan? Time`, `bool IsIndefinite`) | Millisecond resolution; values above 4,294,967,295 ms are rejected (section 8) |
| `repeatCount` (`ST_TLTime` in thousandths of a repetition, or `indefinite`) | `RepeatCount` (`readonly record struct`: `double? Count`, `bool IsIndefinite`) | `repeatCount="2500"` is 2.5 repetitions; verified against team-created files (section 13) |
| `ST_Percentage`, `ST_PositivePercentage`, `ST_PositiveFixedPercentage`, `ST_FixedPercentage` | `Ratio` ([04](04-core-primitives.md)) | 1/100,000 fractions: `accel="50000"` is 0.5 |
| `ST_TLTimeAnimateValueTime` (0–100,000 or `indefinite`) | `KeyTime` (`Ratio? Fraction`, `bool IsIndefinite`) | Keyframe position as a fraction of the simple duration |
| `ST_Angle` | `Angle` ([04](04-core-primitives.md)) | 60,000ths of a degree (`p:animRot`, `rAng`) |
| Motion path coordinates | `SlidePoint` (`readonly record struct`: `double X`, `double Y`) | Fractions of the slide width (X) and height (Y); full `double` precision so path strings round-trip |
| `ppt_x`, `ppt_y`, `ppt_w`, `ppt_h` values | `double` in formulas | Shape center and size as fractions of slide width and height (section 6.6) |
| Colors in `p:animClr`, `p:clrVal`, after-animation dim | `ColorSpec` ([08](08-themes-styles.md)) | Stored unresolved; resolved through the slide's theme and color map at evaluation time |
| Transition duration `p14:dur`, `advTm` | `TimeSpan` | Milliseconds |

### 3.3 Model overview

```
Slide / SlideLayout / SlideMaster
├── Transition : SlideTransition?            p:transition (possibly inside mc:AlternateContent)
└── Timing : SlideTiming?                    p:timing
    ├── Root : ParallelTimeNode              p:tnLst/p:par (nodeType=tmRoot)
    │   └── Children
    │       ├── SequenceTimeNode (mainSeq)   ← MainSequence facade
    │       │   └── click group par → with/after group par → effect par → behaviors, media, sub nodes
    │       └── SequenceTimeNode (interactiveSeq, trigger condition) ← InteractiveSequence facade
    └── Builds : BuildList                   p:bldLst (bldP, bldDgm, bldOleChart, bldGraphic)
```

The raw tree is the source of truth. The facade classes (`AnimationSequence`, `AnimationEffect`, `EffectTiming`, `ShapeTextBuild`) are views that read and write the raw tree, so anything PowerPoint can express survives even when the facade cannot describe it (section 6.2).

### 3.4 Timing tree types (sketch)

Namespace `PowerSharp.Animation` in the `PowerSharp` assembly. Time nodes form a real domain hierarchy, so they use inheritance (01 §6.1); everything else is sealed.

```csharp
public sealed class SlideTiming : ModelNode                    // p:timing
{
    public ParallelTimeNode Root { get; }                      // tmRoot par; created with the timing
    public BuildList Builds { get; }                           // p:bldLst
    public MainSequence MainSequence { get; }                  // facade; creates the mainSeq node on first edit
    public IReadOnlyList<InteractiveSequence> InteractiveSequences { get; }
    public InteractiveSequence AddInteractiveSequence(Shape trigger);
    public InteractiveSequence AddBookmarkSequence(MediaFrame media, string bookmarkName);
    public void RemoveInteractiveSequence(InteractiveSequence sequence);
    public IReadOnlyList<ShapeTextBuild> TextBuilds { get; }   // facade over bldP entries
    public bool IsCanonical { get; }                           // structure matches section 6.2; facade editable
    public CanonicalReport GetCanonicalReport();               // IsCanonical, the first Node that breaks it and the Reason
    public void Normalize();                                   // rewrites into canonical structure (section 6.2)
    public TimeNode? FindNode(uint id);
}

public abstract class TimeNode : ModelNode                     // every child of p:childTnLst / p:subTnLst
{
    public CommonTimeNode Timing { get; }                      // p:cTn (for behaviors: p:cBhvr/p:cTn)
}
public sealed class ParallelTimeNode : TimeNode { }            // p:par
public sealed class ExclusiveTimeNode : TimeNode { }           // p:excl
public sealed class SequenceTimeNode : TimeNode                // p:seq
{
    public bool? Concurrent { get; set; }
    public PreviousAction? PreviousAction { get; set; }        // None, SkipTimed
    public NextAction? NextAction { get; set; }                // None, Seek
    public ConditionList PreviousConditions { get; }           // p:prevCondLst
    public ConditionList NextConditions { get; }               // p:nextCondLst
}

public sealed class CommonTimeNode                             // p:cTn; owned by exactly one TimeNode
{
    public uint Id { get; }                                    // unique in the timing tree
    public int? PresetId { get; set; }
    public EffectClass? PresetClass { get; set; }              // Entrance, Exit, Emphasis, MotionPath, OleVerb, MediaCall, Unknown
    public int? PresetSubtype { get; set; }
    public TimeValue? Duration { get; set; }
    public RepeatCount? RepeatCount { get; set; }
    public TimeValue? RepeatDuration { get; set; }
    public Ratio? Speed { get; set; }                          // spd; null = 100%
    public Ratio? Accelerate { get; set; }                     // [0,1]
    public Ratio? Decelerate { get; set; }                     // [0,1]; Accelerate + Decelerate <= 1
    public bool? AutoReverse { get; set; }
    public TimeNodeRestart? Restart { get; set; }              // Always, WhenNotActive, Never
    public TimeNodeFill? Fill { get; set; }                    // Remove, Freeze, Hold, Transition
    public TimeNodeSync? SyncBehavior { get; set; }            // CanSlip, Locked
    public string? TimeFilter { get; set; }
    public string? EventFilter { get; set; }
    public bool? Display { get; set; }
    public MasterRelation? MasterRelation { get; set; }        // SameClick, LastClick, NextClick
    public int? BuildLevel { get; set; }
    public uint? GroupId { get; set; }
    public bool? IsAfterEffect { get; set; }
    public TimeNodeType? NodeType { get; set; }                // ClickEffect … TimingRoot, Unknown
    public bool? IsPlaceholderNode { get; set; }               // nodePh
    public ConditionList StartConditions { get; }
    public ConditionList EndConditions { get; }
    public TimeCondition? EndSync { get; set; }
    public TextIteration? Iterate { get; set; }
    public TimeNodeList Children { get; }                      // p:childTnLst
    public TimeNodeList SubNodes { get; }                      // p:subTnLst
    public EffectiveTimeNode GetEffective();                   // defaults of section 6.1 applied
}

public readonly record struct TimeValue(TimeSpan? Time, bool IsIndefinite)
{
    public static TimeValue Indefinite { get; }
    public static TimeValue FromMilliseconds(uint ms);
}
public readonly record struct RepeatCount(double? Count, bool IsIndefinite);

public sealed record TimeCondition(
    TriggerEvent? Event,                                       // OnBegin, OnEnd, Begin, End, OnClick, OnDoubleClick,
                                                               // OnMouseOver, OnMouseOut, OnNext, OnPrevious, OnStopAudio,
                                                               // OnMediaBookmark, Unknown
    TimeValue? Delay,
    ConditionTarget? Target);                                  // one of the records below
public abstract record ConditionTarget;
public sealed record TimeNodeReference(uint TimeNodeId) : ConditionTarget;          // p:tn
public sealed record RuntimeNodeReference(RuntimeNode Node) : ConditionTarget;      // p:rtn: First, Last, All
public sealed record ElementReference(AnimationTarget Element, string? BookmarkName = null) : ConditionTarget;

public sealed record TextIteration(
    IterationUnit Unit,                                        // Element, Word, Letter
    bool Backwards,
    Ratio? IntervalFraction,                                   // p:tmPct, fraction of the effect duration
    TimeValue? IntervalTime);                                  // p:tmAbs; exactly one of the two is set
```

### 3.5 Behaviors, targets, builds (sketch)

```csharp
public abstract class BehaviorNode : TimeNode                  // the p:cBhvr part is on every behavior
{
    public BehaviorAdditive? Additive { get; set; }            // Base, Sum, Replace, Multiply, None
    public BehaviorAccumulate? Accumulate { get; set; }        // None, Always
    public BehaviorTransformType? TransformType { get; set; }  // Point (pt), Image (img)
    public string? From { get; set; }                          // raw p:cBhvr@from/to/by (rare; preserved)
    public string? To { get; set; }
    public string? By { get; set; }
    public string? RuntimeContext { get; set; }                // rctx, for example "PPT"
    public BehaviorOverride? Override { get; set; }            // Normal, ChildStyle
    public AnimationTarget? Target { get; set; }               // p:tgtEl
    public AttributeNameList AttributeNames { get; }           // p:attrNameLst; IReadOnlyList<AnimatedAttribute> + Add/Insert/Remove
}
public sealed class AnimateBehavior : BehaviorNode             // p:anim
{
    public string? ByValue { get; set; } public string? FromValue { get; set; } public string? ToValue { get; set; }
    public AnimateCalcMode? CalcMode { get; set; }             // Discrete, Linear, Formula
    public AnimateValueType? ValueType { get; set; }           // String, Number, Color
    public KeyframeList Keyframes { get; }                     // p:tavLst
}
public sealed record AnimationKeyframe(KeyTime Time, AnimVariant? Value, string? Formula);
public abstract record AnimVariant;                            // exactly one of:
public sealed record BoolVariant(bool Value) : AnimVariant;
public sealed record IntVariant(int Value) : AnimVariant;
public sealed record FloatVariant(float Value) : AnimVariant;
public sealed record StringVariant(string Value) : AnimVariant; // numeric strings are formulas (section 6.6)
public sealed record ColorVariant(ColorSpec Value) : AnimVariant;

public sealed class AnimateColorBehavior : BehaviorNode        // p:animClr
{
    public ColorAnimationSpace? ColorSpace { get; set; }       // Rgb, Hsl
    public ColorAnimationDirection? Direction { get; set; }    // Clockwise, CounterClockwise (HSL hue)
    public ColorSpec? FromColor { get; set; } public ColorSpec? ToColor { get; set; }
    public ColorOffset? ByOffset { get; set; }
}
public abstract record ColorOffset;
public sealed record RgbOffset(Ratio Red, Ratio Green, Ratio Blue) : ColorOffset;           // ST_FixedPercentage
public sealed record HslOffset(Angle Hue, Ratio Saturation, Ratio Luminance) : ColorOffset;

public sealed class AnimateEffectBehavior : BehaviorNode       // p:animEffect
{
    public FilterTransition? Transition { get; set; }          // In, Out, None
    public FilterSpec? Filter { get; set; }                    // parsed "wipe(down)"; raw text kept
    public string? PropertyList { get; set; }                  // prLst
    public AnimVariant? Progress { get; set; }                 // p:progress
}
public sealed record FilterSpec(FilterKind Kind, FilterParameter? Parameter, int? Spokes, string RawText);

public sealed class AnimateMotionBehavior : BehaviorNode       // p:animMotion
{
    public MotionOrigin? Origin { get; set; }                  // Parent, Layout
    public MotionPath? Path { get; set; }
    public MotionPathEditMode? PathEditMode { get; set; }      // Relative, Fixed
    public Angle? PathRotation { get; set; }                   // rAng
    public string? PointTypes { get; set; }                    // ptsTypes, one letter per path point
    public SlidePoint? ByPoint { get; set; } public SlidePoint? FromPoint { get; set; }
    public SlidePoint? ToPoint { get; set; } public SlidePoint? RotationCenter { get; set; }
}
public sealed class AnimateRotationBehavior : BehaviorNode     // p:animRot
{ public Angle? By { get; set; } public Angle? From { get; set; } public Angle? To { get; set; } }
public sealed class AnimateScaleBehavior : BehaviorNode        // p:animScale; points are Ratio pairs (100% = 100000)
{ public bool? ZoomContents { get; set; } public ScalePoint? By { get; set; } public ScalePoint? From { get; set; } public ScalePoint? To { get; set; } }
public sealed class SetBehavior : BehaviorNode { public AnimVariant? ToValue { get; set; } }      // p:set
public sealed class CommandBehavior : BehaviorNode             // p:cmd
{ public CommandKind? Kind { get; set; } public string? Command { get; set; } }                     // Event, Call, Verb

public sealed class MediaTimeNode : TimeNode                   // p:audio or p:video with p:cMediaNode
{
    public MediaNodeKind Kind { get; }                         // Audio, Video
    public bool? IsNarration { get; set; }                     // audio only
    public bool? FullScreen { get; set; }                      // video only
    public Ratio? Volume { get; set; } public bool? Mute { get; set; }
    public uint? NumberOfSlides { get; set; } public bool? ShowWhenStopped { get; set; }
    public AnimationTarget? Target { get; set; }
    public MediaFrame? FindFrame();                            // the frame that the target names, on the same page
}

public abstract record AnimationTarget                         // p:tgtEl
{
    public TargetResolution Resolve(SlideBase owner);          // Status, Problem, Shape, Paragraphs, Text, Series, CategoryIndex, Node
}
public sealed record SlideTarget : AnimationTarget;                                          // p:sldTgt
public sealed record SoundTarget(BlobId Sound, string? Name, bool? BuiltIn) : AnimationTarget; // p:sndTgt
public sealed record InkTarget(uint ShapeId) : AnimationTarget;                              // p:inkTgt
public sealed record ShapeTarget(uint ShapeId, ShapeSubTarget? Sub = null) : AnimationTarget; // p:spTgt
public abstract record ShapeSubTarget;
public sealed record BackgroundSubTarget : ShapeSubTarget;                                   // p:bg
public sealed record SubShapeSubTarget(uint SubShapeId) : ShapeSubTarget;                    // p:subSp
public sealed record OleChartSubTarget(OleChartElementKind Kind, uint? Level) : ShapeSubTarget; // p:oleChartEl
public sealed record ParagraphRangeSubTarget(uint Start, uint End) : ShapeSubTarget;         // p:txEl/p:pRg, inclusive
public sealed record CharacterRangeSubTarget(uint Start, uint End) : ShapeSubTarget;         // p:txEl/p:charRg
public sealed record DiagramElementSubTarget(Guid ModelId, DiagramBuildStep? Step) : ShapeSubTarget;         // p:graphicEl/a:dgm
public sealed record ChartElementSubTarget(int? SeriesIndex, int? CategoryIndex, ChartBuildStep? Step) : ShapeSubTarget; // p:graphicEl/a:chart

public sealed class BuildList                                  // p:bldLst; IReadOnlyList<BuildEntry> + mutation methods
{
    public IReadOnlyList<BuildEntry> Entries { get; }
    public BuildEntry? Find(uint shapeId, uint groupId);
}
public abstract class BuildEntry { public uint ShapeId { get; } public uint GroupId { get; } public bool? UiExpand { get; set; } }
public sealed class ParagraphBuild : BuildEntry                // p:bldP
{
    public ParagraphBuildKind? Build { get; set; }             // Whole, AllAtOnce, Paragraph, Custom
    public uint? Level { get; set; }                           // bldLvl
    public bool? AnimateBackground { get; set; } public bool? AutoUpdateBackground { get; set; }
    public bool? Reverse { get; set; } public TimeValue? AutoAdvance { get; set; }   // advAuto
    public IReadOnlyList<ParagraphBuildTemplate> Templates { get; }                  // p:tmplLst/p:tmpl
}
public sealed class GraphicBuild : BuildEntry                  // p:bldGraphic: AsOne, or Sub with chart or diagram properties
{ public GraphicBuildMode Mode { get; set; } public ChartBuildProperties? Chart { get; set; } public DiagramBuildProperties? Diagram { get; set; } }
public sealed record ChartBuildProperties(ChartBuildKind? Build, bool? AnimateBackground);    // a:bldChart
public sealed record DiagramBuildProperties(DiagramBuildKind? Build, bool? Reverse);          // a:bldDgm
public sealed class OleChartBuild : BuildEntry { public OleChartBuildKind? Build { get; set; } public bool? AnimateBackground { get; set; } }
public sealed class LegacyDiagramBuild : BuildEntry { public LegacyDiagramBuildKind? Build { get; set; } } // p:bldDgm
```

### 3.6 Effect facade and preset catalog (sketch)

```csharp
public abstract class AnimationSequence                        // view over a mainSeq or interactiveSeq node
{
    public SequenceTimeNode? Node { get; }                     // null while a slide has no main sequence
    public IReadOnlyList<AnimationEffect> Effects { get; }     // document order
    public AnimationEffect AddEffect(Shape target, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null);
    public AnimationEffect AddEffect(Paragraph paragraph, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null);
    public AnimationEffect AddEffect(ChartFrame chart, ChartBuildGrouping grouping, int index, EffectPresetKey preset,
                                     EffectTrigger trigger, EffectOptions? options = null);           // by series or by category
    public AnimationEffect AddEffect(ChartFrame chart, ChartElementGrouping grouping, int seriesIndex, int categoryIndex,
                                     EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null);
    public AnimationEffect AddEffect(SmartArtNode node, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null);
    public AnimationEffect InsertEffect(int index, Shape target, EffectPresetKey preset, EffectTrigger trigger, EffectOptions? options = null);
    public void RemoveEffect(AnimationEffect effect);
    public void RemoveEffects(Shape target);                   // every effect whose target is the shape or a part of it
    public void MoveEffect(AnimationEffect effect, int newIndex);
    public void Clear();
    public IReadOnlyList<AnimationEffect> GetEffects(Shape target);
    public IReadOnlyList<AnimationEffect> GetEffects(Paragraph paragraph);
}
public sealed class MainSequence : AnimationSequence { public int ClickCount { get; } }
public sealed class InteractiveSequence : AnimationSequence
{
    public Shape? TriggerShape { get; set; }                   // onClick trigger
    public string? TriggerBookmark { get; }                    // media bookmark trigger
}

public sealed class AnimationEffect                            // view over one effect par
{
    public ParallelTimeNode Node { get; }
    public AnimationSequence Sequence { get; }
    public EffectPresetKey Preset { get; }                     // (Class, PresetId, Subtype); Custom when unknown
    public EffectPreset? PresetInfo { get; }                   // catalog entry, null for unknown presets
    public AnimationTarget? Target { get; }                    // null when no behavior has one
    public EffectTrigger Trigger { get; set; }                 // OnClick, WithPrevious, AfterPrevious (re-groups the tree)
    public EffectTiming Timing { get; }                        // delay, duration, repeat, rewind, speed, accel, decel …
    public TextIteration? TextIteration { get; set; }          // by word or letter
    public AfterAnimation AfterAnimation { get; set; }         // None, Dim(color), HideAfter, HideOnNextClick
    public EffectSound? Sound { get; set; }                    // StartEffectSound(audio, name, builtIn) or StopPreviousEffectSound
    public ShapeTextBuild? TextBuild { get; }                  // the build of its text, null for other shapes
    public BehaviorList Behaviors { get; }                     // the behavior and media nodes of the effect
    public bool MatchesTemplate { get; }                       // tree equals the catalog template for Preset
}
public sealed class EffectTiming
{
    public TimeSpan Delay { get; set; }
    public TimeSpan? Duration { get; set; }                    // null: indefinite or derived from children
    public EffectRepeat Repeat { get; set; }                   // None, Count(double), UntilNextClick, UntilEndOfSlide, For(TimeSpan) for repeatDur
    public bool IsMixed { get; }                               // the behaviors differ in what the effect does not say
    public bool Rewind { get; set; }                           // fill remove versus hold
    public bool AutoReverse { get; set; }
    public TimeNodeRestart Restart { get; set; }
    public Ratio Speed { get; set; } public Ratio Accelerate { get; set; } public Ratio Decelerate { get; set; }
}
public sealed record EffectOptions(
    TimeSpan? Duration = null, TimeSpan? Delay = null, ColorSpec? Color = null, Angle? Angle = null,
    Ratio? Amount = null, MotionPath? Path = null, TextIteration? TextIteration = null,
    AfterAnimation? AfterAnimation = null, EffectSound? Sound = null);

public readonly record struct EffectPresetKey(EffectClass Class, int PresetId, int Subtype);
public sealed class EffectPreset                               // one catalog entry (section 6.4)
{
    public EffectPresetKey Key { get; } public string Name { get; } public IReadOnlyList<string> Aliases { get; }
    public IReadOnlyList<EffectSubtypeInfo> Subtypes { get; } public TimeValue? DefaultDuration { get; }  // null: not known
    public PresetTemplate? Template { get; } public PresetProvenance Provenance { get; }
}
public static class EffectPresets                              // static, generated, AOT-safe
{
    public static IReadOnlyList<EffectPreset> All { get; }
    public static EffectPreset? Find(EffectClass cls, int presetId);
    public static EffectPreset? FindByName(string nameOrAlias, EffectClass? cls = null);   // "fade", "flyIn", "floatUp" …
    public static EffectPresetKey Resolve(EffectType type, EffectSubtype subtype = EffectSubtype.None, EffectClass? effectClass = null); // inventory-style names; None is the default option, and without a class an entrance comes before an exit
}
```

`EffectType` (157 names, including the aliases `FloatUp` = `Ascend` and `FloatDown` = `Descend`) and `EffectSubtype` (52 names) exist as PowerSharp enums for discoverability and for the coverage of the inventoried names; the stable identity in the model is always `EffectPresetKey`, because the same subtype name maps to different `presetSubtype` integers in different presets.

### 3.7 Transitions (sketch)

Namespace `PowerSharp.Transitions` in the `PowerSharp` assembly.

```csharp
public sealed class SlideTransition : ModelNode                // p:transition
{
    public TransitionKind Kind { get; }                        // None, Blinds … Morph, Unknown (57 known kinds)
    public TransitionOptions Options { get; }                  // record matching Kind's family (table 3.8)
    public void Set(TransitionKind kind, TransitionOptions? options = null);   // validates the family
    public TransitionSpeed? Speed { get; set; }                // Slow, Medium, Fast; null = fast
    public TimeSpan? Duration { get; set; }                    // p14:dur
    public bool? AdvanceOnClick { get; set; }                  // advClick; null = true
    public TimeSpan? AdvanceAfter { get; set; }                // advTm
    public TransitionSound? Sound { get; set; }                // null = no p:sndAc
    public EffectiveTransition GetEffective();                 // defaults, duration from speed, source level
}
public abstract record TransitionSound;
public sealed record StartTransitionSound(BlobId Audio, string Name, bool BuiltIn, bool Loop) : TransitionSound; // p:stSnd
public sealed record StopPreviousSound : TransitionSound;                                                           // p:endSnd

public abstract record TransitionOptions;
public sealed record NoTransitionOptions : TransitionOptions;
public sealed record OrientationOptions(TransitionOrientation Orientation) : TransitionOptions;       // Horizontal, Vertical
public sealed record EightDirectionOptions(EightDirection Direction) : TransitionOptions;             // Left, Up, Right, Down, LeftUp, RightUp, LeftDown, RightDown
public sealed record SideDirectionOptions(SideDirection Direction) : TransitionOptions;               // Left, Up, Right, Down
public sealed record CornerDirectionOptions(CornerDirection Direction) : TransitionOptions;           // LeftUp, RightUp, LeftDown, RightDown
public sealed record LeftRightOptions(LeftRightDirection Direction) : TransitionOptions;              // Left, Right
public sealed record InOutOptions(InOutDirection Direction) : TransitionOptions;                      // In, Out
public sealed record SplitOptions(TransitionOrientation Orientation, InOutDirection Direction) : TransitionOptions;
public sealed record ThroughBlackOptions(bool ThroughBlack) : TransitionOptions;                      // cut, fade
public sealed record WheelOptions(int Spokes) : TransitionOptions;                                    // 1..32
public sealed record RevealOptions(LeftRightDirection Direction, bool ThroughBlack) : TransitionOptions;
public sealed record RippleOptions(RippleOrigin Origin) : TransitionOptions;                          // Center, LeftUp, RightUp, LeftDown, RightDown
public sealed record GlitterOptions(SideDirection Direction, GlitterPattern Pattern) : TransitionOptions; // Diamond, Hexagon
public sealed record ShredOptions(InOutDirection Direction, ShredPattern Pattern) : TransitionOptions;    // Strip, Rectangle
public sealed record FlyThroughOptions(InOutDirection Direction, bool Bounce) : TransitionOptions;
public sealed record PresetTransitionOptions(bool InvertX, bool InvertY) : TransitionOptions;         // p15:prstTrans
public sealed record MorphOptions(MorphGranularity Granularity) : TransitionOptions;                  // ByObject, ByWord, ByCharacter
public sealed record UnknownTransitionOptions(string ElementName, string NamespaceUri) : TransitionOptions;
```

### 3.8 Transition kinds

Defaults are the schema defaults of the attribute (ECMA-376 or [MS-PPTX]), confirmed with files made in PowerPoint (`corpus/animation/transitions/README.md`); "family" names the options record. PowerPoint does not open a file in which `p14:switch`, `p14:flip`, `p14:ferris`, `p14:gallery` or `p14:conveyor` has no `dir`, `p15:prstTrans` no `prst` or `p159:morph` no `option`, so the writer always writes these.

| Kind | Element | Family and default |
|---|---|---|
| None | no `p:transition`, or `p:transition` without a transition child | `NoTransitionOptions` |
| Blinds, Checker, Comb, RandomBar | `p:blinds`, `p:checker`, `p:comb`, `p:randomBar` (`dir` `ST_Direction`) | `OrientationOptions(Horizontal)` |
| Circle, Diamond, Dissolve, Newsflash, Plus, Random, Wedge | `p:circle`, `p:diamond`, `p:dissolve`, `p:newsflash`, `p:plus`, `p:random`, `p:wedge` | `NoTransitionOptions` |
| Cover, Pull | `p:cover`, `p:pull` (`dir` `ST_TransitionEightDirectionType`) | `EightDirectionOptions(Left)` |
| Cut, Fade | `p:cut`, `p:fade` (`thruBlk`) | `ThroughBlackOptions(false)` |
| Push, Wipe | `p:push`, `p:wipe` (`dir` `ST_TransitionSideDirectionType`) | `SideDirectionOptions(Left)` |
| Split | `p:split` (`orient`, `dir`) | `SplitOptions(Horizontal, Out)` |
| Strips | `p:strips` (`dir` `ST_TransitionCornerDirectionType`) | `CornerDirectionOptions(LeftUp)` |
| Wheel | `p:wheel` (`spokes`) | `WheelOptions(4)` |
| Zoom | `p:zoom` (`dir`) | `InOutOptions(Out)` |
| Vortex | `p14:vortex` (`dir`) | `SideDirectionOptions(Left)` |
| Switch, Flip | `p14:switch`, `p14:flip` (`dir`) | `LeftRightOptions(Right)` |
| Ripple | `p14:ripple` (`dir`) | `RippleOptions(Center)` |
| Honeycomb, Flash | `p14:honeycomb`, `p14:flash` | `NoTransitionOptions` |
| Cube, Box, Rotate, Orbit | `p14:prism` with (`isContent`, `isInverted`) = Cube (false, false), Box (false, true), Rotate (true, false), Orbit (true, true) | `SideDirectionOptions(Left)` |
| Doors, Window | `p14:doors`, `p14:window` (`dir` `ST_Direction`) | `OrientationOptions(Horizontal)` |
| Ferris, Gallery, Conveyor | `p14:ferris`, `p14:gallery`, `p14:conveyor` (`dir`) | `LeftRightOptions(Left)` |
| Pan | `p14:pan` (`dir`) | `SideDirectionOptions(Left)` |
| Glitter | `p14:glitter` (`dir`, `pattern`) | `GlitterOptions(Left, Diamond)` |
| Warp | `p14:warp` (`dir`) | `InOutOptions(Out)` |
| Flythrough | `p14:flythrough` (`dir`, `hasBounce`) | `FlyThroughOptions(In, false)` |
| Shred | `p14:shred` (`pattern`, `dir`) | `ShredOptions(In, Strip)` |
| Reveal | `p14:reveal` (`thruBlk`, `dir`) | `RevealOptions(Left, false)` |
| WheelReverse | `p14:wheelReverse` (`spokes`) | `WheelOptions(4)` |
| FallOver, Drape, Curtains, Wind, Prestige, Fracture, Crush, PeelOff, PageCurlDouble, PageCurlSingle, Airplane, Origami | `p15:prstTrans` with `prst` = `fallOver`, `drape`, `curtains`, `wind`, `prestige`, `fracture`, `crush`, `peelOff`, `pageCurlDouble`, `pageCurlSingle`, `airplane`, `origami` (`invX`, `invY`) | `PresetTransitionOptions(false, false)` |
| Morph | `p159:morph` (`option`) | `MorphOptions(ByObject)` |

### 3.9 Timeline engine types (sketch)

Namespace `PowerSharp.Animation` in the `PowerSharp` assembly, except `TransitionComposer`, which is in `PowerSharp.Rendering.Animation`. The sketch shows the main members; the shipped types are in `src/PowerSharp/PublicAPI.Unshipped.txt`, and [the review](../api/reviews/E20-timeline-engine.md) lists where they differ (offsets are a `SlidePoint` in slide fractions and not points, a rotation is an `Angle`, options have init-only properties, `AnimationFrame.End` tells why the frames end).

```csharp
public sealed class SlideTimeline                              // immutable; bound to one presentation version
{
    public static SlideTimeline Compile(Slide slide, TimelineOptions? options = null);
    public int ClickCount { get; }                             // main-sequence click steps
    public TimeValue GetStepDuration(int step);                // time until step's timed content settles; indefinite if it never does
    public SlideAnimationState Evaluate(TimelinePosition position, TimelineInput? input = null);
    public IReadOnlyList<TimelineEvent> GetEvents(int step);   // sounds, media commands, OLE verbs with times
    public IEnumerable<AnimationFrame> EnumerateFrames(FrameEnumerationOptions options);
    public IReadOnlyList<SlideAnimationState> GetStepStates();  // Enhancement: settled state after each click step
    public AnimationExplanation Explain(uint shapeId, TimelinePosition position);   // Enhancement: why visible or hidden
}
public sealed record TimelineOptions(bool ReducedMotion = false);   // Enhancement: fades instead of motion, no flashing
public readonly record struct TimelinePosition(int Step, TimeSpan Offset);
public sealed record TimelineInput(IReadOnlyList<SimulatedTrigger> Triggers);   // simulated shape clicks, bookmarks
public sealed record SimulatedTrigger(int Step, TimeSpan Offset, uint TriggerShapeId, string? BookmarkName = null);

public sealed class SlideAnimationState
{
    public TimelinePosition Position { get; }
    public IReadOnlyDictionary<uint, TargetAnimationState> Shapes { get; }   // by shape ID; absent = not animated
    public bool IsStatic { get; }                              // no target differs from its declared state
}
public sealed record TargetAnimationState(
    bool Visible,
    double OffsetX, double OffsetY,                            // points, slide space
    double ScaleX, double ScaleY,                              // about the shape center; 1 = declared size
    double RotationDegrees,                                    // added to the shape rotation
    double Opacity,                                            // [0,1], multiplies the shape layer
    AnimatedColors? Colors,                                    // fill, line and text color overrides, resolved RGBA
    FilterState? Filter,                                       // kind, parameter, progress, reveal direction, seed
    IReadOnlyList<TextRangeState> TextRanges,                  // per paragraph or character range: visible, color, opacity, offsets
    IReadOnlyDictionary<AnimatedAttribute, object>? OtherAttributes);   // evaluated attributes without a dedicated field

public sealed record FrameEnumerationOptions(
    double FramesPerSecond = 30,                               // (0, 120]
    AdvancePolicy Advance = AdvancePolicy.UseSlideTimings,     // UseSlideTimings, ClickAfterDelay, StopAtClicks
    TimeSpan? ClickDelay = null,                               // for ClickAfterDelay; default 1 s
    bool IncludeTransition = true,
    TimeSpan? MaxDuration = null,                              // default 10 min per slide
    TimeSpan? IndefiniteRepeatCap = null);                     // default 10 s
public sealed record AnimationFrame(long Index, TimeSpan Time, TimelinePosition Position,
    SlideAnimationState State, double? TransitionProgress, bool SameAsPrevious);

public static class TransitionComposer
{
    public static DisplayList Compose(EffectiveTransition transition, double progress,
        DisplayList outgoing, DisplayList incoming, TransitionComposeOptions? options = null);
    public static TransitionFidelity GetFidelity(TransitionKind kind);     // Exact, Approximate, Fallback
}
```

### 3.10 Animated attribute vocabulary

`AnimatedAttribute` is a string-backed `readonly record struct` with a static member for every name below (ECMA-376-1:2016 §19.5, element `p:attrName`) and `IsWellKnown`; other strings are kept as custom attributes. Names are case-sensitive as written by PowerPoint.

| Group | Names | Evaluated by the engine |
|---|---|---|
| Position and size | `ppt_x`, `ppt_y`, `ppt_w`, `ppt_h`, `ppt_c`, `ppt_r`, `xshear`, `yshear`, `image`, `ScaleX`, `ScaleY`, `r` | All except `ppt_c`, `image` (P2) |
| Style | `style.opacity`, `style.rotation`, `style.visibility`, `style.color`, `style.fontSize`, `style.fontWeight`, `style.fontStyle`, `style.fontFamily`, `style.textEffectEmboss`, `style.textShadow`, `style.textTransform`, `style.textDecorationUnderline`, `style.textEffectOutline`, `style.textDecorationLineThrough`, `style.sRotation` | All; emboss, shadow and outline as on/off overrides (P2) |
| Image data | `imageData.cropTop`, `imageData.cropBottom`, `imageData.cropLeft`, `imageData.cropRight`, `imageData.gain`, `imageData.blacklevel`, `imageData.gamma`, `imageData.grayscale`, `imageData.chromakey` | Crop and grayscale (P2); others preserved only |
| Fill | `fillcolor`, `fill.on`, `fill.type`, `fill.color`, `fill.opacity`, `fill.color2`, `fill.method`, `fill.opacity2`, `fill.angle`, `fill.focus`, `fill.focusposition.x`, `fill.focusposition.y`, `fill.focussize.x`, `fill.focussize.y` | `fillcolor`, `fill.on`, `fill.type` (solid only), `fill.color`, `fill.opacity` |
| Stroke | `stroke.on`, `stroke.color`, `stroke.weight`, `stroke.opacity`, `stroke.linestyle`, `stroke.dashstyle`, `stroke.filltype`, `stroke.src`, `stroke.color2`, `stroke.imagesize.x`, `stroke.imagesize.y`, `stroke.startArrow`, `stroke.endArrow`, `stroke.startArrowWidth`, `stroke.startArrowLength`, `stroke.endArrowWidth`, `stroke.endArrowLength` | `stroke.on`, `stroke.color`, `stroke.weight`, `stroke.opacity` |
| Shadow | `shadow.on`, `shadow.type`, `shadow.color`, `shadow.color2`, `shadow.opacity`, `shadow.offset.x`, `shadow.offset.y`, `shadow.offset2.x`, `shadow.offset2.y`, `shadow.origin.x`, `shadow.origin.y`, `shadow.matrix.xtox`, `shadow.matrix.xtoy`, `shadow.matrix.ytox`, `shadow.matrix.ytoy`, `shadow.matrix.perspectiveX`, `shadow.matrix.perspectiveY` | `shadow.on`, `shadow.color`, `shadow.opacity` (P2) |
| Skew | `skew.on`, `skew.offset.x`, `skew.offset.y`, `skew.origin.x`, `skew.origin.y`, `skew.matrix.xtox`, `skew.matrix.xtoy`, `skew.matrix.ytox`, `skew.matrix.ytoy`, `skew.matrix.perspectiveX`, `skew.matrix.perspectiveY` | Preserved only (P3) |
| Extrusion | `extrusion.on`, `extrusion.type`, `extrusion.render`, `extrusion.viewpointorigin.x`, `extrusion.viewpointorigin.y`, `extrusion.viewpoint.x`, `extrusion.viewpoint.y`, `extrusion.viewpoint.z`, `extrusion.plane`, `extrusion.skewangle`, `extrusion.skewamt`, `extrusion.backdepth`, `extrusion.foredepth`, `extrusion.orientation.x`, `extrusion.orientation.y`, `extrusion.orientation.z`, `extrusion.orientationangle`, `extrusion.color`, `extrusion.rotationangle.x`, `extrusion.rotationangle.y`, `extrusion.lockrotationcenter`, `extrusion.autorotationcenter`, `extrusion.rotationcenter.x`, `extrusion.rotationcenter.y`, `extrusion.rotationcenter.z`, `extrusion.colormode` | Preserved only (P3) |

### 3.11 Invariants

1. Every `CommonTimeNode.Id` is unique within its `SlideTiming`; readers repair duplicates (section 8).
2. A behavior node has no children; containers have no `p:cBhvr`; media nodes have exactly one `p:cMediaNode`.
3. `Accelerate + Decelerate <= 1` on every node.
4. Every effect par (a node with `PresetClass`) has a `GroupId`; every `BuildEntry` keyed by (`ShapeId`, `GroupId`) is referenced by at least one effect, unless it was read from the file without one (kept, PS2009).
5. Targets name shapes by `cNvPr@id`; a target whose shape does not exist on the owning slide, layout or master is dangling (kept on read, PS2001; removed by edits that delete the shape).
6. The facade never creates a structure the raw tree cannot express; the raw tree can express structures the facade cannot (then `IsCanonical` is false).
7. The model stores only declared values (01 §6.2); effective defaults come from `GetEffective()` (section 6.1).
8. Times are milliseconds in the file and `TimeSpan` with millisecond resolution in the model; no float time is stored.

## 4. Functional requirements

### 4.1 Timing tree and time containers

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-001 | `Slide`, `SlideLayout` and `SlideMaster` MUST expose `Timing` (null when the part has no `p:timing`) and `GetOrCreateTiming()`, which creates an empty timing with a `tmRoot` root container. | P0 | M4 | U |
| FR-ANI-002 | `SlideTiming.Root` MUST be a `ParallelTimeNode`; a timing read without a root container MUST get one created on first edit, and a root without `nodeType` MUST be kept as read and treated as the root. | P0 | M4 | U |
| FR-ANI-003 | The model MUST provide the time node hierarchy of section 3.4: `ParallelTimeNode`, `SequenceTimeNode`, `ExclusiveTimeNode`, the eight behavior node classes and `MediaTimeNode`, each owning exactly one `CommonTimeNode`. | P0 | M4 | U |
| FR-ANI-004 | `CommonTimeNode.Children` (`p:childTnLst`) and `SubNodes` (`p:subTnLst`) MUST be ordered `IReadOnlyList<TimeNode>` views with `Add`, `Insert`, `Remove` and `Move` methods that keep the one-parent rule (01 §6.1). | P0 | M4 | U |
| FR-ANI-005 | Adding a child to a behavior or media node MUST throw `InvalidOperationException`; only container nodes MAY have children (invariant 2). | P0 | M4 | U |
| FR-ANI-006 | Time node IDs read from the file MUST be preserved; new nodes MUST get IDs from a per-timing allocator that starts above the largest ID in use and never reuses an ID within the presentation's lifetime (IR-ARC-011). | P0 | M4 | U |
| FR-ANI-007 | `SequenceTimeNode` MUST expose `Concurrent`, `PreviousAction` (`None`, `SkipTimed`), `NextAction` (`None`, `Seek`), `PreviousConditions` and `NextConditions`. | P0 | M4 | U |
| FR-ANI-008 | `SlideTiming.FindNode(id)` MUST find any node of the tree by ID in O(1) after the first call, invalidated by tree mutations. | P1 | M4 | U |
| FR-ANI-009 | Elements of the timing tree that the model does not know (unknown children, extension lists, foreign attributes) MUST be preserved at their anchors and re-emitted (FR-ARC-020). | P0 | M4 | R |

### 4.2 Common time node properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-020 | `CommonTimeNode` MUST expose `Id`, `PresetId`, `PresetClass` and `PresetSubtype`; `PresetClass` MUST be an enum with `Entrance`, `Exit`, `Emphasis`, `MotionPath`, `OleVerb`, `MediaCall` and `Unknown` that keeps the raw token. | P0 | M4 | U |
| FR-ANI-021 | `Duration` and `RepeatDuration` MUST be `TimeValue?` with millisecond resolution and an explicit indefinite value; null MUST mean the attribute is absent. | P0 | M4 | U |
| FR-ANI-022 | `RepeatCount` MUST be a `RepeatCount?` holding a fractional count or indefinite, converted from and to the file's thousandths without loss for whole thousandths. | P0 | M4 | U |
| FR-ANI-023 | `Speed` MUST be a `Ratio?` (100,000 = 100%); setting zero MUST throw `ArgumentOutOfRangeException`; negative values MUST be allowed and mean reverse play (section 6.5). | P1 | M4 | U |
| FR-ANI-024 | `Accelerate` and `Decelerate` MUST be `Ratio?` in [0, 1]; setting a value that makes their sum exceed 1 MUST throw `ArgumentException` naming both properties. | P0 | M4 | U |
| FR-ANI-025 | `AutoReverse` MUST be a `bool?`; `Restart` MUST be an enum (`Always`, `WhenNotActive`, `Never`) and `Fill` an enum (`Remove`, `Freeze`, `Hold`, `Transition`), both nullable. | P0 | M4 | U |
| FR-ANI-026 | `SyncBehavior` (`CanSlip`, `Locked`), `MasterRelation` (`SameClick`, `LastClick`, `NextClick`), `Display` and `IsPlaceholderNode` MUST be exposed as nullable typed members. | P1 | M4 | U |
| FR-ANI-027 | `TimeFilter` and `EventFilter` MUST be kept as strings verbatim; the engine MUST honour `evtFilter="cancelBubble"` and evaluate a `tmFilter` of `time,progress` pairs (straight between the points, applied after acceleration), and ignore any other event filter and a time filter that it cannot read with diagnostic PS2014. | P1 | M4 | U |
| FR-ANI-028 | `BuildLevel`, `GroupId` and `IsAfterEffect` MUST be exposed; `GroupId` MUST link effects to build entries (FR-ANI-125). | P0 | M4 | U |
| FR-ANI-029 | `NodeType` MUST be an enum with `ClickEffect`, `WithEffect`, `AfterEffect`, `MainSequence`, `InteractiveSequence`, `ClickParagraph`, `WithGroup`, `AfterGroup`, `TimingRoot` and `Unknown` that keeps the raw token. | P0 | M4 | U |
| FR-ANI-030 | `CommonTimeNode.GetEffective()` MUST return every property with the defaults of section 6.1 applied and report for each whether it was declared. | P1 | M4 | U |
| FR-ANI-031 | Setting a property to its schema default MUST keep it declared (written) and setting it to null MUST remove it, so that PowerSharp never rewrites declared defaults away (01 §6.2). | P0 | M4 | R |

### 4.3 Conditions, triggers and iteration

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-040 | `TimeCondition` MUST carry an optional `TriggerEvent` (the 11 events of `ST_TLTriggerEvent`, `OnMediaBookmark` and `Unknown` with the raw token), an optional `Delay` and at most one target: a time node reference, a runtime node (`First`, `Last`, `All`) or an element. | P0 | M4 | U |
| FR-ANI-041 | `StartConditions` and `EndConditions` MUST be ordered condition lists with mutation methods; `EndSync` MUST be a single optional condition. | P0 | M4 | U |
| FR-ANI-042 | Sequence `PreviousConditions` and `NextConditions` MUST be condition lists mapped to `p:prevCondLst` and `p:nextCondLst`. | P0 | M4 | U |
| FR-ANI-043 | A condition that references a time node ID MUST be resolvable through `SlideTiming.FindNode`; a reference to a missing node MUST be kept and reported (PS2011). | P0 | M4 | U |
| FR-ANI-044 | Interactive triggers MUST be modelled as an `OnClick` start condition whose element target is the trigger shape; the facade MUST expose it as `InteractiveSequence.TriggerShape`. | P0 | M4 | U |
| FR-ANI-045 | Media bookmark triggers MUST be modelled as an `OnMediaBookmark` start condition naming the media shape and the bookmark; the markup is `p:cond` with `evt="onMediaBookmark"` and `p14:bmkTgt` (`spid`, `bmkName`) in `p:tgtEl`, and the whole `p:timing` is in `mc:AlternateContent` with a choice that requires `p14` (`corpus/animation/timing/README.md`). | P1 | M4 | R |
| FR-ANI-046 | `TextIteration` MUST expose `Unit` (`Element`, `Word`, `Letter`), `Backwards` and exactly one interval, either a fraction of the duration (`p:tmPct`) or an absolute time (`p:tmAbs`); constructing one with both or neither MUST throw. | P0 | M4 | U |
| FR-ANI-047 | The default iteration interval of an iterate without interval MUST be 10% of the duration (`ST_PositivePercentage` default of `p:tmPct`), and MUST be written: PowerPoint does not open a file with a `p:iterate` that has no interval. | P1 | M4 | U |

### 4.4 Behaviors

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-060 | Every behavior MUST expose the common behavior data of `p:cBhvr`: `Additive` (`Base`, `Sum`, `Replace`, `Multiply`, `None`), `Accumulate` (`None`, `Always`), `TransformType` (`Point`, `Image`), raw `From`, `To`, `By`, `RuntimeContext`, `Override` (`Normal`, `ChildStyle`), `Target` and `AttributeNames`. | P0 | M4 | U |
| FR-ANI-061 | `AnimatedAttribute` MUST provide a static member for each name of section 3.10, compare ordinally, and accept any other non-empty string as a custom attribute with `IsWellKnown = false`. | P0 | M4 | U |
| FR-ANI-062 | `AnimateBehavior` MUST expose `FromValue`, `ToValue`, `ByValue`, `CalcMode` (`Discrete`, `Linear`, `Formula`), `ValueType` (`String`, `Number`, `Color`) and an ordered `Keyframes` list. | P0 | M4 | U |
| FR-ANI-063 | `AnimationKeyframe` MUST carry a `KeyTime` (fraction 0 to 1 or indefinite), an optional `AnimVariant` value and an optional formula; keyframe times MUST be non-decreasing, and inserting an out-of-order keyframe MUST throw. | P0 | M4 | U |
| FR-ANI-064 | `AnimVariant` MUST be exactly one of bool, int, float, string or color (`ColorSpec`), mirroring `CT_TLAnimVariant`. | P0 | M4 | U |
| FR-ANI-065 | `AnimateColorBehavior` MUST expose `ColorSpace` (`Rgb`, `Hsl`), `Direction` (`Clockwise`, `CounterClockwise`), `FromColor`, `ToColor` (unresolved `ColorSpec`) and `ByOffset` as an RGB or HSL offset record. | P0 | M4 | U |
| FR-ANI-066 | `AnimateEffectBehavior` MUST expose `Transition` (`In`, `Out`, `None`), `Filter`, `PropertyList` and `Progress`. | P0 | M4 | U |
| FR-ANI-067 | `FilterSpec.Parse` MUST parse the filter string grammar of section 6.7 into a kind (`Barn`, `Blinds`, `Box`, `Checkerboard`, `Circle`, `Diamond`, `Dissolve`, `Fade`, `Image`, `Pixelate`, `Plus`, `RandomBar`, `Slide`, `Stretch`, `Strips`, `Wedge`, `Wheel`, `Wipe` or `None`) and a parameter, keep the raw text, and format it back to the raw text when unchanged. | P0 | M4 | U |
| FR-ANI-068 | `AnimateMotionBehavior` MUST expose `Origin` (`Parent`, `Layout`), `Path`, `PathEditMode` (`Relative`, `Fixed`), `PathRotation` (`Angle`), `PointTypes`, and `FromPoint`, `ToPoint`, `ByPoint`, `RotationCenter` as `SlidePoint` values. | P0 | M4 | U |
| FR-ANI-069 | `AnimateRotationBehavior` MUST expose `From`, `To` and `By` as `Angle?` in 60,000ths of a degree without range limits (multiple turns allowed). | P0 | M4 | U |
| FR-ANI-070 | `AnimateScaleBehavior` MUST expose `ZoomContents` and `From`, `To`, `By` as `ScalePoint` pairs of `Ratio` (100,000 = 100%); negative scales MUST be allowed (mirroring). | P0 | M4 | U |
| FR-ANI-071 | `SetBehavior` MUST expose `ToValue` as an `AnimVariant`. | P0 | M4 | U |
| FR-ANI-072 | `CommandBehavior` MUST expose `Kind` (`Event`, `Call`, `Verb`) and `Command`; the media call commands `play`, `pause`, `stop`, `togglePause`, `resume` and `playFrom(seconds)` MUST be recognized by `MediaCommand.TryParse`, and verb commands MUST carry an OLE verb index. | P1 | M4 | U |
| FR-ANI-073 | `BehaviorList` (the behaviors of an effect or container) MUST provide typed creation methods `AddAnimate`, `AddColor`, `AddEffect`, `AddMotion`, `AddRotation`, `AddScale`, `AddSet` and `AddCommand`, each returning the new node with a fresh ID and the effect's target preset. | P0 | M4 | U |
| FR-ANI-074 | A behavior without `Target` MUST inherit the target of the nearest ancestor effect for evaluation, and the facade MUST write explicit targets on every behavior it creates (PowerPoint requires them; [MS-OI29500] §19.5 notes). | P1 | M4 | U |

### 4.5 Targets

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-090 | `AnimationTarget` MUST model the four `p:tgtEl` choices: slide, sound, shape and ink. | P0 | M4 | U |
| FR-ANI-091 | `ShapeTarget` MUST model the whole shape and the sub-targets background, sub-shape, OLE chart element, paragraph range, character range, diagram element and chart element (section 3.5). | P0 | M4 | U |
| FR-ANI-092 | `AnimationTarget.Resolve(owner)` MUST return the targeted shape (and paragraph, run range, chart series and category, or SmartArt node where applicable) or a `TargetResolution` explaining why it failed. | P0 | M4 | U |
| FR-ANI-093 | Paragraph and character ranges MUST be inclusive zero-based indices into the shape's text body ([11](11-text-model.md)); paragraph insertion, deletion and moves through the typed API MUST shift or shrink the ranges of affected targets. An effect whose range is gone MUST be removed with its empty groups and its unused build entry, as PowerPoint does. In a build by paragraph an inserted paragraph, and an empty one that gets text, MUST get an effect as in PowerPoint: that of the paragraph directly behind it, or of the last one at the end, and none when that paragraph has none; a new level MUST change whether it starts by itself or with the one before it. A paragraph that loses its text keeps its effect (PowerPoint removes it). | P0 | M4 | U |
| FR-ANI-094 | Chart element targets MUST carry series and category indices (absent meaning "not applicable") and a build step (`Category`, `PointInCategory`, `Series`, `PointInSeries`, `AllPoints`, `GridLegend`); the indices MUST resolve against the chart model ([16](16-charts-model-data.md)). | P1 | M4 | U |
| FR-ANI-095 | Diagram element targets MUST carry the ID of a data point or of the presentation point that shows it (GUID) and a build step (`Shape`, `Background`), resolving to a SmartArt node ([18](18-smartart.md)). | P1 | M4 | U |
| FR-ANI-096 | Sound targets MUST reference the embedded audio through a blob reference (01 §6.5) with its relationship, keep `name` and `builtIn`, and never load the audio bytes unless asked (NFR-ARC-002). | P0 | M4 | U |
| FR-ANI-097 | OLE chart element targets MUST keep the element kind (`GridLegend`, `Series`, `Category`, `PointInSeries`, `PointInCategory`) and level. | P2 | M4 | R |

### 4.6 Media nodes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-110 | `MediaTimeNode` MUST distinguish audio and video and expose `IsNarration` (audio) and `FullScreen` (video). | P0 | M4 | U |
| FR-ANI-111 | `MediaTimeNode` MUST expose the common media data `Volume` (`Ratio` in [0, 1]), `Mute`, `NumberOfSlides` (≥ 1) and `ShowWhenStopped`, and its target. | P0 | M4 | U |
| FR-ANI-112 | A media node's target MUST resolve to a media frame on the same slide ([15](15-media-ole-ink-zoom.md)) or to a sound target; unresolved targets MUST be kept (PS2001). | P0 | M4 | U |
| FR-ANI-113 | Playback settings exposed by media frames (start automatically or on click, play across slides, loop, rewind, hide while not playing) that PowerPoint stores in the timing tree MUST be read and written through this chapter's nodes on behalf of [15](15-media-ole-ink-zoom.md), using the templates of section 6.4. | P1 | M4 | R |

### 4.7 Build list

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-120 | `BuildList` MUST hold `ParagraphBuild`, `LegacyDiagramBuild`, `OleChartBuild` and `GraphicBuild` entries in document order with mutation methods and lookup by (`ShapeId`, `GroupId`). | P0 | M4 | U |
| FR-ANI-121 | `ParagraphBuild` MUST expose `Build` (`Whole`, `AllAtOnce`, `Paragraph`, `Custom`), `Level`, `AnimateBackground`, `AutoUpdateBackground`, `Reverse`, `AutoAdvance`, `UiExpand` and its paragraph templates (`p:tmplLst`). | P0 | M4 | U |
| FR-ANI-122 | `GraphicBuild` MUST be either "as one" or "sub" with `ChartBuildProperties` (`AllAtOnce`, `Series`, `Category`, `SeriesElement`, `CategoryElement`; `AnimateBackground`) or `DiagramBuildProperties` (`AllAtOnce`, `One`, `LevelOne`, `LevelAtOnce`; `Reverse`). | P1 | M4 | U |
| FR-ANI-123 | `OleChartBuild` MUST expose `Build` (`AllAtOnce`, `Series`, `Category`, `SeriesElement`, `CategoryElement`) and `AnimateBackground`. | P2 | M4 | R |
| FR-ANI-124 | `LegacyDiagramBuild` MUST keep the 17 `ST_TLDiagramBuildType` values (`whole`, `depthByNode`, `depthByBranch`, `breadthByNode`, `breadthByLvl`, `cw`, `cwIn`, `cwOut`, `ccw`, `ccwIn`, `ccwOut`, `inByRing`, `outByRing`, `up`, `down`, `allAtOnce`, `cust`) for round-trip. | P2 | M4 | R |
| FR-ANI-125 | The facade MUST keep the build list consistent: adding an effect with a text, chart or diagram build creates or reuses the entry for (`ShapeId`, `GroupId`), and removing the last effect of a group removes its entry. | P0 | M4 | U |
| FR-ANI-126 | Group IDs allocated by the facade MUST be the highest `grpId` that an effect or a build entry of that shape has plus one, matching what PowerPoint writes (0 for the first group of a shape; a lower number that became free is not used again, observed in corpus/animation/presets/README.md). | P1 | M4 | R |

### 4.8 Effect facade: sequences and effects

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-140 | `SlideTiming.MainSequence` MUST always return a facade; the first edit through it MUST create the main sequence with the canonical structure of section 6.2 when the tree has none. | P0 | M4 | U |
| FR-ANI-141 | `AnimationSequence.Effects` MUST list the effect pars of the sequence in document order, and each effect's `Trigger` MUST be derived from its position: first effect of a click group is `OnClick`, an effect in the same group as its predecessor is `WithPrevious`, the first effect of a later group in the same click group is `AfterPrevious`. | P0 | M4 | U |
| FR-ANI-142 | `AddEffect(Shape, preset, trigger, options)` MUST append the effect by expanding the preset's template (section 6.4) for the shape, create the click, with or after group the trigger requires, and return the new `AnimationEffect`. | P0 | M4 | U |
| FR-ANI-143 | `InsertEffect(index, …)` MUST insert at a position of `Effects`, splitting or merging groups so that every other effect keeps its trigger and relative timing. | P1 | M4 | U |
| FR-ANI-144 | `AddEffect(Paragraph, …)` MUST target the paragraph's index range in its text body and create a `ParagraphBuild` entry of its own (build `Paragraph`). PowerPoint's object model leaves the kind out, and PowerPoint then opens its own file with an effect of the whole text. | P0 | M4 | U |
| FR-ANI-145 | `AddEffect(ChartFrame, ChartBuildGrouping, index, …)` MUST target one series or one category (`a:chart` with build step `Series` or `Category`), and the element-level overload MUST target one point by series and category index (`PointInSeries` or `PointInCategory`); both MUST create or update the `GraphicBuild` entry. | P1 | M4 | U |
| FR-ANI-146 | `AddEffect(SmartArtNode, …)` MUST target the presentation point that shows the node's text (the shape of the drawing; the data point where there is none) with build step `Shape` and create or update the `GraphicBuild` entry with diagram build properties. | P1 | M4 | U |
| FR-ANI-147 | `RemoveEffect` MUST delete the effect par, remove groups that become empty, keep the remaining effects' triggers and absolute start times where possible, and update the build list (FR-ANI-125). | P0 | M4 | U |
| FR-ANI-148 | `RemoveEffects(Shape)`, `Clear()`, `GetEffects(Shape)`, `GetEffects(Paragraph)` and a per-shape count MUST exist; target matching for a shape MUST include every sub-target of that shape. | P0 | M4 | U |
| FR-ANI-149 | `MoveEffect(effect, newIndex)` MUST reorder within a sequence keeping the effect's trigger kind; moving an effect between the main and an interactive sequence MUST be possible through `AnimationEffect.MoveTo(sequence, index)`. | P1 | M4 | U |
| FR-ANI-150 | Setting `AnimationEffect.Trigger` MUST restructure the groups as PowerPoint does: `OnClick` starts a new click group, `WithPrevious` joins the previous group, `AfterPrevious` starts a new group whose delay is the end of the previous group. | P0 | M4 | U |
| FR-ANI-151 | `EffectTiming` MUST read and write the effect node: `Delay` (start condition delay of the effect par), `Duration` (the duration of the effect's behaviors, scaled proportionally when they differ), `Repeat`, `Rewind`, `AutoReverse`, `Restart`, `Speed`, `Accelerate` and `Decelerate`, following the mapping of section 6.3. | P0 | M4 | U |
| FR-ANI-152 | `SlideTiming.AddInteractiveSequence(trigger)` and `AddBookmarkSequence(media, bookmark)` MUST create interactive sequences with the canonical structure, and `RemoveInteractiveSequence` MUST delete one with its effects and build entries. | P0 | M4 | U |
| FR-ANI-153 | When `SlideTiming.IsCanonical` is false, the facade MUST stay readable, and edits through it MUST throw `FeatureNotSupportedException` naming the first non-canonical node, unless `Normalize()` was called first. | P0 | M4 | U |
| FR-ANI-154 | `Normalize()` MUST rewrite a non-canonical tree into the canonical structure only through rewrite rules that preserve the evaluated timeline (verified in tests by comparing engine states at every click step), and MUST otherwise leave the tree unchanged and return false. | P2 | M4 | U |
| FR-ANI-155 | `AnimationEffect.Behaviors` MUST expose the effect's behavior and media nodes for custom effects; edits to them MUST mark the effect's `MatchesTemplate` false and keep its preset key. | P0 | M4 | U |
| FR-ANI-156 | Facade objects MUST be views: two reads of the same effect between mutations MUST return equal objects, and every facade mutation MUST go through the raw tree so that the version stamp increments once per call. | P0 | M4 | U |

### 4.9 Preset library

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-170 | `EffectPresets` MUST hold one entry per preset with key (class, preset ID), name, aliases, supported subtypes (each with `presetSubtype` integer, `EffectSubtype` name and optional direction or parameter), default duration and template. | P0 | M4 | U |
| FR-ANI-171 | Every `EffectType` name MUST resolve to a catalog entry through `EffectPresets.Resolve`; `FloatUp` and `Ascend` MUST resolve to the same entry, as MUST `FloatDown` and `Descend`; `Custom` and `PathUser` MUST resolve to the custom key of their class. | P0 | M4 | U |
| FR-ANI-172 | Every `EffectSubtype` name MUST map to the `presetSubtype` integer of each preset that supports it; resolving an unsupported (type, subtype) pair MUST fail with the list of valid subtypes. The names Center, ObjectCenter, SlideCenter, Clockwise, CounterClockwise, Down, FontAllCaps, FontShadow, FontStrikethrough, OrdinalMask, Slightly and Up are name only: no deck made in PowerPoint (16.0 build 20625) and no public specification gives them a number, and PowerPoint refuses the Instant and cycling color changes, the italic and underline options of Change Font Style and Instant of Change Font Size. | P0 | M4 | U |
| FR-ANI-173 | Entrance preset IDs MUST follow the numbering PowerPoint writes; the team MUST confirm at least Appear 1, Fly In 2, Blinds 3, Box 4, Checkerboard 5, Circle 6, Crawl In 7, Diamond 8, Dissolve In 9, Fade 10, Flash Once 11, Peek In 12, Plus 13, Random Bars 14, Spiral In 15, Split 16, Stretch 17, Strips 18, Swivel 19, Wedge 20, Wheel 21, Wipe 22, Zoom 23 and Random Effects 24 from files it creates, and record the numbering of every other class the same way. | P0 | M4 | R |
| FR-ANI-174 | Direction subtypes MUST be recorded per preset as observed; where PowerPoint uses the direction bit flags top 1, right 2, bottom 4, left 8 and their sums for corners, the catalog MUST say so, and the hypothesis MUST be verified per preset rather than assumed. | P0 | M4 | R |
| FR-ANI-175 | Every template MUST be authored by the PowerSharp team from files the team creates in PowerPoint and MUST record its provenance (source deck `team-authored/<name>` in the corpus with its record in `corpus/animation/presets/provenance.json`, PowerPoint version, date, author); no template MAY be copied from another product (clean-room rule 5). | P0 | M4 | M |
| FR-ANI-176 | Templates MUST be parameterized by target, duration, direction or subtype, color, angle, amount, path and text unit, and template expansion MUST be deterministic (same inputs, same XML). The nodes get their IDs when the effect joins a timing, in document order. | P0 | M4 | U |
| FR-ANI-177 | The P0 template subset MUST cover: Appear, Fade, Fly In (8 directions), Wipe (4 directions), Zoom, Split, Float In, Wheel and Random Bars entrances; Disappear, Fade, Fly Out, Wipe and Zoom exits; Spin, Grow/Shrink, Transparency, Pulse, Teeter, Color Pulse and Change Fill Color emphasis; and the Lines, Arcs, Circle, Turns and custom motion paths. | P0 | M4 | U |
| FR-ANI-178 | The remaining entrance and exit presets MUST be authored as P1 in batches; remaining emphasis presets, path presets, media calls (`MediaPlay`, `MediaPause`, `MediaStop`) and OLE verbs (`OLEObjectShow`, `OLEObjectEdit`, `OLEObjectOpen`) as P1, and legacy-only presets as P2. Measured in PowerPoint 16.0 build 20625: `OLEObjectShow` has no markup of its own and resolves to the preset of verb 0 (`presetID` 0, `p:cmd type="verb" cmd="0"`), which PowerPoint writes for Edit; `OLEObjectOpen` is `presetID` 1 with verb 1. `blink` (emphasis, `presetID` 35) is name only: no `MsoAnimEffect` value creates it. | P1 | M4 | U |
| FR-ANI-179 | An effect read from a file whose (class, preset ID) is not in the catalog MUST be kept with its tree, exposed with a custom preset key carrying the raw values, and reported once per class and preset ID in a presentation (PS2004). | P0 | M4 | U |
| FR-ANI-180 | `AnimationEffect.MatchesTemplate` MUST compare the effect's subtree with the template expansion for its key, ignoring node IDs, group IDs and target IDs. | P2 | M4 | U |
| FR-ANI-181 | The catalog MUST be compiled at build time from team-authored source files (`src/PowerSharp/Animation/Presets/*.xml`) into static data, with no runtime parsing or reflection (NFR-ARC-001), and MUST carry a catalog version. | P0 | M4 | C |
| FR-ANI-182 | The catalog MUST include the 3D-model effects of current PowerPoint (Arrive as entrance; Turntable, Swing and Jump & Turn as emphasis; Leave as exit) with their observed options, compiled from files the team creates in current PowerPoint; adding one to a target that is not a 3D-model frame ([15](15-media-ole-ink-zoom.md)) MUST be rejected (PSA2003). | P1 | M4 | R |
| FR-ANI-184 | Ink replay and rewind effects of current PowerPoint, targeting ink content, MUST be modelled and preserved the same way, their markup confirmed on team-created files. | P2 | M4 | R |

### 4.10 Text builds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-190 | `ShapeTextBuild` MUST expose a shape's text build as `AsOneObject`, `AllParagraphsAtOnce` or `ByLevel(1..5)`, mapping to `ParagraphBuild.Build` `Whole`, `AllAtOnce` or `Paragraph` with `Level` (section 5.9). | P0 | M4 | U |
| FR-ANI-191 | Changing a build from `AsOneObject` to `ByLevel(n)` MUST replace the shape effect by one effect per paragraph of level ≤ n (deeper paragraphs build with their parent), keeping preset, timing and trigger of the first effect and `WithPrevious`/`OnClick` triggers as PowerPoint does. | P0 | M4 | U |
| FR-ANI-192 | Animate-text-by-word and by-letter MUST map to `TextIteration` with `Word` or `Letter` and a delay between parts as a fraction of the effect duration (default 10%) or an absolute time. | P0 | M4 | U |
| FR-ANI-193 | `AnimateBackground` MUST create a separate effect on the shape's background sub-target before the paragraph effects, and turning it off MUST remove that effect. | P1 | M4 | U |
| FR-ANI-194 | `Reverse` MUST order paragraph effects from last to first and set `rev` on the build entry. | P1 | M4 | U |
| FR-ANI-195 | `AutoAdvance` (advance paragraphs automatically after a time) MUST map to `advAuto` and to after-previous triggers with the delay. | P2 | M4 | U |
| FR-ANI-196 | Deleting paragraphs that an effect targets MUST shrink its range or, when nothing remains, remove the effect and report it in the operation result. | P0 | M4 | U |

### 4.11 After-animation and sounds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-210 | `AfterAnimation` MUST offer `None`, `Dim(ColorSpec)`, `HideAfterAnimation` and `HideOnNextClick`, read from and written to the after-effect nodes of section 6.4 (`afterEffect="1"`). | P1 | M4 | U |
| FR-ANI-211 | `HideOnNextClick` MUST be a node of the effect with `masterRel="nextClick"`, as PowerPoint writes it; it makes no click group of its own. The effect that `masterRel="nextClick"` waits for is the next click or, before that, the start of the next effect of the sequence with the node type `afterEffect`, its delay included; an effect that starts with the previous one does not set it off (measured in an exported video). | P1 | M4 | U |
| FR-ANI-212 | `EffectSound` MUST be `StartEffectSound` (embedded audio blob, name, and whether it is a built-in sound) or `StopPreviousEffectSound`; PowerPoint offers a loop for the sounds of transitions only, written as the sub-time-node structure of section 6.4. | P1 | M4 | R |
| FR-ANI-213 | Built-in sound names MUST be kept as data; PowerSharp MUST NOT ship sound files, and setting a built-in sound without audio bytes MUST require the caller to supply the audio. | P1 | M4 | U |

### 4.12 Motion paths and formulas

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-230 | `MotionPath` MUST be an immutable list of segments (`MoveTo`, `LineTo`, `CurveTo`, `Close`, `End`), each with its points as `SlidePoint` and a relative flag, mirroring the path string grammar of section 6.8. | P0 | M4 | U |
| FR-ANI-231 | `MotionPath.Parse` and `ToString` MUST round-trip: a parsed path formats back to the same string when unchanged, and to a canonical form (invariant culture, shortest round-trip doubles, single spaces) when built in code. | P0 | M4 | U |
| FR-ANI-232 | `PointTypes` MUST be validated against the path's point count, map each letter to `MotionPointType` (`Auto`, `Corner`, `Straight`, `Smooth` and the curve variants) and be kept verbatim when it does not match (PS2005). | P1 | M4 | U |
| FR-ANI-233 | Preset motion paths MUST be generated from team-authored path templates. PowerPoint writes the same path for a shape of any size (observed for a line, an arc, the circle and a turn at 240 × 120 and 480 × 240 points), so the path is not scaled to the target. Each direction is a preset of its own. | P0 | M4 | U |
| FR-ANI-234 | `MotionPath` MUST offer builders for lines, arcs, circles, polygons and Bézier curves in slide-fraction coordinates, and `Reverse()`, `Transform(Matrix3x2)` and `Bounds` helpers. | P1 | M4 | U |
| FR-ANI-235 | `AnimationFormula.Parse` MUST parse `fmla` and expression-valued strings with the grammar of section 6.6 into an immutable syntax tree, keep the raw text, and report parse errors with PS2006 without failing the load. | P0 | M4 | U |
| FR-ANI-236 | Formulas MUST format back to their raw text when unchanged. | P0 | M4 | R |
| FR-ANI-237 | Enhancement: `SlideTiming.Mirror(axis)` MUST mirror motion paths, directional effect subtypes (through a mirror table in the catalog) and directional transition options for right-to-left decks, deterministically and reversibly; chapter 40's RTL mirroring uses it. | P2 | M4 | U |

### 4.13 Editing invariants across the model

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-250 | Deleting a shape through the typed API MUST remove the effects that target it or its descendants, behavior and media nodes that target it, and its build entries, and MUST report the number of removed effects (PS2019). The effects of other shapes in interactive sequences that it triggers MUST move to the end of the main sequence as click effects, as in PowerPoint. | P0 | M4 | U |
| FR-ANI-251 | Cloning a slide MUST clone its timing and transition with shape IDs and time node IDs remapped to the clone's IDs and sound blobs shared by content hash; importing into another presentation MUST also remap media relationships (01 §6.1). | P0 | M4 | U |
| FR-ANI-252 | Copying a shape to another slide MUST NOT copy its effects unless `ShapeCopyOptions.IncludeAnimations` is set, passed to `ShapeCollection.InsertClone`, in which case its effects in the main sequence MUST be appended to the destination's main sequence with their triggers. Effects in interactive sequences are not copied, as in PowerPoint. | P1 | M4 | U |
| FR-ANI-253 | Renumbering shape IDs (duplicate repair, PS0902) MUST leave every target and condition that names the ID on the first shape that has it, which keeps the ID (FR-SHP-272). | P0 | M4 | U |
| FR-ANI-254 | Grouping or ungrouping shapes MUST remove the effects that target the grouped shapes or the group and report them (PS2019), and treat interactive sequences as FR-ANI-250 does; observed in PowerPoint (`corpus/animation/edits/README.md`). | P1 | M4 | U |
| FR-ANI-255 | Changing a chart's series or categories or a SmartArt tree MUST keep effects whose targets still resolve and report the ones that became dangling (lint PSL2005). | P1 | M4 | U |
| FR-ANI-256 | Applying a different layout to a slide MUST keep the slide's timing; effects targeting placeholders that the layout change removes MUST be removed with those shapes (FR-ANI-250). | P1 | M4 | U |

### 4.14 Transitions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-300 | `Slide`, `SlideLayout` and `SlideMaster` MUST expose `Transition` (null when no `p:transition` is declared) and `GetOrCreateTransition()`. | P0 | M4 | U |
| FR-ANI-301 | `TransitionKind` MUST have the 57 kinds of section 3.8 (including `None`) plus `Unknown`, and `SlideTransition.Set(kind, options)` MUST validate that the options record belongs to the kind's family, throwing `ArgumentException` otherwise. | P0 | M4 | U |
| FR-ANI-302 | `Set(kind)` without options MUST apply the family's default options of section 3.8. | P0 | M4 | U |
| FR-ANI-303 | `WheelOptions.Spokes` MUST accept 1 to 32 and reject other values; PowerPoint's UI offers 1, 2, 3, 4 and 8, which the AI surface lists as suggestions. | P1 | M4 | U |
| FR-ANI-304 | `Speed` MUST be `Slow`, `Medium` or `Fast` (null meaning fast); `Duration` MUST accept 0 to 59.99 s in milliseconds and take precedence over speed when set. | P0 | M4 | U |
| FR-ANI-305 | The default duration when only speed is known MUST be slow 1.0 s, medium 0.75 s and fast 0.5 s, as measured in PowerPoint for every kind (`corpus/animation/transitions/README.md`). | P1 | M4 | U |
| FR-ANI-306 | `AdvanceOnClick` (null meaning true) and `AdvanceAfter` (0 to 86,399.99 s) MUST be exposed; both MAY be set, in which case the slide advances on whichever comes first. | P0 | M4 | U |
| FR-ANI-307 | `Sound` MUST be null, `StartTransitionSound` (audio blob, name, built-in flag, loop) or `StopPreviousSound`. | P1 | M4 | U |
| FR-ANI-308 | `GetEffective()` MUST resolve the slide's transition, otherwise the layout's, otherwise the master's, as PowerPoint does, and report the source level, the effective duration and the effective options. | P1 | M4 | U |
| FR-ANI-309 | `Presentation.ApplyTransitionToAll(source)` MUST copy kind, options, speed, duration, advance settings and sound to every slide, replacing existing transitions. | P1 | M4 | U |
| FR-ANI-310 | An unknown transition child element (unknown namespace or name inside a supported `mc:Choice` or in plain markup) MUST be preserved verbatim, exposed as `TransitionKind.Unknown` with `UnknownTransitionOptions`, and written back unchanged. | P0 | M4 | R |
| FR-ANI-311 | Setting `Kind` to `Morph` MUST NOT modify shapes; `MorphOptions.Granularity` MUST default to `ByObject`. | P1 | M4 | U |
| FR-ANI-312 | `SlideTransition` mutations MUST increment the presentation version and invalidate cached frames and evaluated timelines of the slide. | P0 | M4 | U |

### 4.15 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-ANI-001 | Model types MUST live in `PowerSharp.Animation` and `PowerSharp.Transitions` (assembly `PowerSharp`) and the timeline engine in `PowerSharp.Animation` too (assembly `PowerSharp`, folder `Animation/Timeline`), because it needs no rendering and the agent interface, HTML and video use it; `TransitionComposer` and what else draws MUST live in `PowerSharp.Rendering.Animation` (assembly `PowerSharp.Rendering`), subject to the E01 namespace table. | P0 | M4 | A |
| IR-ANI-002 | Time node classes MAY use inheritance (`TimeNode`, `BehaviorNode`) because the domain is hierarchical; every concrete class MUST be sealed and every other model type MUST be a sealed class or record (API3). | P0 | M4 | A |
| IR-ANI-003 | Times MUST be `TimeSpan` or `TimeValue`, percentages `Ratio`, angles `Angle` and motion coordinates `SlidePoint`; no public member MAY use bare `float` seconds, degrees or points (API5). | P0 | M4 | A |
| IR-ANI-004 | Collections MUST be `IReadOnlyList<T>` views with explicit `Add…`, `Insert…`, `Remove…` and `Move…` methods (API4); no public setter MAY replace a collection. | P0 | M4 | A |
| IR-ANI-005 | Enums mirroring `ST_*` types whose value decides what a node, behavior, effect or transition is MUST have an `Unknown` member that keeps the raw token (01 §6.2). The enums of build entries, of sub-targets, `IterationUnit`, `RuntimeNode`, `PreviousAction` and `NextAction` have none: an unknown token of these gives PS2003, no value in the model, and stays in the file. Reason: no caller can act on such a token, the file keeps it either way, and a member without a meaning would have to be handled in every use. | P0 | M4 | A |
| IR-ANI-006 | Options and value types (`EffectOptions`, `TransitionOptions` family, `FrameEnumerationOptions`, `TimelineOptions`, `TimeCondition`, targets) MUST be immutable records validated on construction (01 §7). | P0 | M4 | A |
| IR-ANI-007 | No public API in this chapter MAY expose `System.Drawing` types (API12); colors MUST be `ColorSpec` in the model and resolved RGBA values only in engine output. | P0 | M4 | A |
| IR-ANI-008 | The raw timing tree, the preset template expansion and `TransitionComposer` MUST carry `[EditorBrowsable(EditorBrowsableState.Advanced)]` where they are not needed for common tasks (API11). | P1 | M4 | A |

## 5. Serialization mapping

PPTX only. PPT and ODP mappings of this model are in [22](22-ppt-binary-io.md) and [23](23-odp-io.md). Every element below keeps unknown attributes and children as preserved content at its anchor (FR-ANI-009). Element order on write follows the schema sequence.

### 5.1 Timing part structure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-001 | `p:timing` (child of `p:sld`, `p:sldLayout` and `p:sldMaster`, after `p:transition`) MUST map to `SlideTiming`, its `p:tnLst` to `Root`, its `p:bldLst` to `Builds` and its `p:extLst` to preserved content. | P0 | M4 | R |
| SR-ANI-002 | `p:tnLst` MUST contain exactly one time node on write (the root `p:par`); extra root nodes read from a file MUST be preserved in order and reported (PS2010). | P0 | M4 | R |
| SR-ANI-003 | An empty `p:timing` (no `p:tnLst` and no `p:bldLst`) MUST round-trip as written, and a timing created by PowerSharp and left empty MUST NOT be written. | P1 | M4 | R |
| SR-ANI-004 | `p:timing` inside `mc:AlternateContent` MUST be read from the first supported choice ([06](06-packaging.md) MCE rules) and written back with the same choice and fallback when the timing is unchanged since load; when changed, the writer MUST drop the stale alternate content with diagnostic PS2015 and emit the plain `p:timing`, or, when the timing uses `p14` markup, a new `mc:AlternateContent` with a choice that requires `p14` and a fallback without that markup. | P1 | M4 | R |
| SR-ANI-005 | Readers MUST NOT require `p:timing` to be present for slides that have `p:bldLst` entries in legacy files; such entries without a timing tree MUST be kept. | P2 | M4 | R |

### 5.2 Time containers and the common time node

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-010 | `p:par` and `p:excl` MUST map to `ParallelTimeNode` and `ExclusiveTimeNode` with one required `p:cTn` child. | P0 | M4 | R |
| SR-ANI-011 | `p:seq` MUST map attributes `concurrent` (boolean), `prevAc` (`none`, `skipTimed`) and `nextAc` (`none`, `seek`) and children `p:cTn`, `p:prevCondLst`, `p:nextCondLst` to `SequenceTimeNode`. | P0 | M4 | R |
| SR-ANI-012 | `p:cTn` attributes `id`, `presetID`, `presetClass` (`entr`, `exit`, `emph`, `path`, `verb`, `mediacall`), `presetSubtype` MUST map to `Id`, `PresetId`, `PresetClass`, `PresetSubtype`. | P0 | M4 | R |
| SR-ANI-013 | `p:cTn@dur`, `@repeatDur` (`ST_TLTime`: milliseconds or `indefinite`) MUST map to `Duration` and `RepeatDuration`; `@repeatCount` (thousandths or `indefinite`) MUST map to `RepeatCount`. | P0 | M4 | R |
| SR-ANI-014 | `p:cTn@spd` (`ST_Percentage`, default 100%), `@accel` and `@decel` (`ST_PositiveFixedPercentage`, default 0) MUST map to `Speed`, `Accelerate` and `Decelerate` as `Ratio`; both the Transitional integer form (`50000`) and the Strict percentage form (`50%`) MUST be read, and the form of the source document MUST be written ([21](21-pptx-io.md) conformance class). | P0 | M4 | R |
| SR-ANI-015 | `p:cTn@autoRev` (default false), `@restart` (`always`, `whenNotActive`, `never`), `@fill` (`remove`, `freeze`, `hold`, `transition`), `@syncBehavior` (`canSlip`, `locked`) and `@masterRel` (`sameClick`, `lastClick`, `nextClick`) MUST map to the matching properties. | P0 | M4 | R |
| SR-ANI-016 | `p:cTn@tmFilter`, `@evtFilter`, `@display`, `@bldLvl`, `@grpId`, `@afterEffect`, `@nodePh` MUST map to `TimeFilter`, `EventFilter`, `Display`, `BuildLevel`, `GroupId`, `IsAfterEffect` and `IsPlaceholderNode`. | P0 | M4 | R |
| SR-ANI-017 | `p:cTn@nodeType` MUST map `clickEffect`, `withEffect`, `afterEffect`, `mainSeq`, `interactiveSeq`, `clickPar`, `withGroup`, `afterGroup` and `tmRoot` to `NodeType`; other tokens MUST be kept as `Unknown` with the raw token. | P0 | M4 | R |
| SR-ANI-018 | `p:cTn` children MUST map in schema order: `p:stCondLst`, `p:endCondLst`, `p:endSync`, `p:iterate`, `p:childTnLst`, `p:subTnLst`. | P0 | M4 | R |
| SR-ANI-019 | Absent `p:cTn` attributes MUST stay null in the model and MUST NOT be written; declared attributes MUST be written even when equal to the default (FR-ANI-031). | P0 | M4 | R |

### 5.3 Conditions and iteration

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-040 | `p:cond` and `p:endSync` (`CT_TLTimeCondition`) MUST map `@evt` and `@delay` and the target choice `p:tgtEl`, `p:tn@val` or `p:rtn@val` (`first`, `last`, `all`) to `TimeCondition`. | P0 | M4 | R |
| SR-ANI-041 | `@evt` MUST map `onBegin`, `onEnd`, `begin`, `end`, `onClick`, `onDblClick`, `onMouseOver`, `onMouseOut`, `onNext`, `onPrev` and `onStopAudio`; the media bookmark event and its bookmark markup MUST follow [MS-PPTX] as verified (FR-ANI-045); other tokens MUST be kept raw. | P0 | M4 | R |
| SR-ANI-042 | `p:stCondLst`, `p:endCondLst`, `p:prevCondLst` and `p:nextCondLst` MUST map to ordered condition lists; empty lists read from a file MUST round-trip. | P0 | M4 | R |
| SR-ANI-043 | `p:cond@delay="indefinite"` MUST map to `TimeValue.Indefinite`; it marks a click group (section 6.2). | P0 | M4 | R |
| SR-ANI-050 | `p:iterate@type` (`el`, `wd`, `lt`; default `el`) and `@backwards` (default false) MUST map to `TextIteration.Unit` and `Backwards`; child `p:tmPct@val` (`ST_PositivePercentage`) or `p:tmAbs@val` (`ST_TLTime`) to the interval. | P0 | M4 | R |

### 5.4 Behaviors

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-060 | `p:cBhvr` MUST map `@additive` (`base`, `sum`, `repl`, `mult`, `none`), `@accumulate` (`none`, `always`), `@xfrmType` (`pt`, `img`), `@from`, `@to`, `@by`, `@rctx`, `@override` (`normal`, `childStyle`) and children `p:cTn`, `p:tgtEl`, `p:attrNameLst` to the common behavior data of the owning behavior. | P0 | M4 | R |
| SR-ANI-061 | `p:attrNameLst/p:attrName` text MUST map to `AttributeNames` in order, keeping the exact string. | P0 | M4 | R |
| SR-ANI-062 | `p:anim` MUST map `@by`, `@from`, `@to`, `@calcmode` (`discrete`, `lin`, `fmla`), `@valueType` (`str`, `num`, `clr`) and children `p:cBhvr`, `p:tavLst` to `AnimateBehavior`. | P0 | M4 | R |
| SR-ANI-063 | `p:tav@tm` (0 to 100,000 or `indefinite`), `@fmla` and child `p:val` MUST map to `AnimationKeyframe`. | P0 | M4 | R |
| SR-ANI-064 | `p:val`, `p:progress` and `p:to` of `p:set` (`CT_TLAnimVariant`) MUST map `p:boolVal@val`, `p:intVal@val`, `p:fltVal@val`, `p:strVal@val` and `p:clrVal` (DrawingML color choice) to the matching `AnimVariant`. | P0 | M4 | R |
| SR-ANI-065 | `p:animClr` MUST map `@clrSpc` (`rgb`, `hsl`), `@dir` (`cw`, `ccw`) and children `p:cBhvr`, `p:by` (`p:rgb@r,@g,@b` or `p:hsl@h,@s,@l`), `p:from` and `p:to` (DrawingML color choices) to `AnimateColorBehavior`. | P0 | M4 | R |
| SR-ANI-066 | `p:animEffect` MUST map `@transition` (`in`, `out`, `none`), `@filter`, `@prLst` and children `p:cBhvr`, `p:progress` to `AnimateEffectBehavior`, parsing `@filter` with FR-ANI-067. | P0 | M4 | R |
| SR-ANI-067 | `p:animMotion` MUST map `@origin` (`parent`, `layout`), `@path`, `@pathEditMode` (`relative`, `fixed`), `@rAng`, `@ptsTypes` and children `p:cBhvr`, `p:by`, `p:from`, `p:to`, `p:rCtr` (`CT_TLPoint` `@x`, `@y` as `ST_Percentage`) to `AnimateMotionBehavior`. | P0 | M4 | R |
| SR-ANI-068 | `p:animRot` MUST map `@by`, `@from`, `@to` (`ST_Angle`) and `p:cBhvr`; `p:animScale` MUST map `@zoomContents` and children `p:cBhvr`, `p:by`, `p:from`, `p:to` (`CT_TLPoint`). | P0 | M4 | R |
| SR-ANI-069 | `p:set` MUST map `p:cBhvr` and `p:to`; `p:cmd` MUST map `@type` (`evt`, `call`, `verb`), `@cmd` and `p:cBhvr`. | P0 | M4 | R |
| SR-ANI-070 | Numeric attribute values MUST be written in invariant culture, and floating values (`p:fltVal`, path coordinates) with the shortest round-trip representation; values unchanged since load MUST be written with their original text. | P0 | M4 | R |

### 5.5 Targets and media nodes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-090 | `p:tgtEl` MUST map exactly one of `p:sldTgt`, `p:sndTgt` (`@r:embed`, `@name`, `@builtIn`), `p:spTgt@spid` and `p:inkTgt@spid` to `AnimationTarget`. | P0 | M4 | R |
| SR-ANI-091 | `p:spTgt` children MUST map `p:bg`, `p:subSp@spid`, `p:oleChartEl` (`@type` `gridLegend`, `series`, `category`, `ptInSeries`, `ptInCategory`; `@lvl`), `p:txEl` with `p:charRg@st,@end` or `p:pRg@st,@end`, and `p:graphicEl` to `ShapeSubTarget` records. | P0 | M4 | R |
| SR-ANI-092 | `p:graphicEl/a:dgm` MUST map `@id` (GUID) and `@bldStep` (`sp`, `bg`); `p:graphicEl/a:chart` MUST map `@seriesIdx` and `@categoryIdx` (default −1, meaning not applicable) and `@bldStep` (`category`, `ptInCategory`, `series`, `ptInSeries`, `allPts`, `gridLegend`). | P1 | M4 | R |
| SR-ANI-093 | `p:sndTgt@r:embed` MUST resolve through the slide part's relationships to an audio part stored in the blob store; on write the relationship MUST be recreated with a deterministic ID ([21](21-pptx-io.md)) and the audio part shared when the blob is shared. | P0 | M4 | R |
| SR-ANI-094 | `p:spTgt@spid` and `p:inkTgt@spid` MUST be written from the current shape ID of the target, never from a stale cached ID (FR-ANI-253). | P0 | M4 | R |
| SR-ANI-110 | `p:audio@isNarration` and `p:video@fullScrn` MUST map to `MediaTimeNode`; `p:cMediaNode@vol` (default 50%), `@mute`, `@numSld` (default 1), `@showWhenStopped` (default true) and children `p:cTn`, `p:tgtEl` to its common media data. | P0 | M4 | R |
| SR-ANI-111 | Media node extensions in `p:extLst` and [MS-PPTX] media elements referenced from timing MUST be preserved; their meaning is owned by [15](15-media-ole-ink-zoom.md). | P1 | M4 | R |

### 5.6 Build list

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-120 | `p:bldLst` children `p:bldP`, `p:bldDgm`, `p:bldOleChart` and `p:bldGraphic` MUST map in document order to build entries; each MUST map `@spid`, `@grpId` and `@uiExpand`. | P0 | M4 | R |
| SR-ANI-121 | `p:bldP` MUST map `@build` (`whole`, `allAtOnce`, `p`, `cust`; default `whole`), `@bldLvl` (default 1), `@animBg` (default false), `@autoUpdateAnimBg` (default true), `@rev` (default false), `@advAuto` (default `indefinite`) and child `p:tmplLst/p:tmpl@lvl` with its `p:tnLst`. | P0 | M4 | R |
| SR-ANI-122 | `p:bldGraphic` MUST map child `p:bldAsOne` or `p:bldSub`; `p:bldSub` MUST map `a:bldChart@bld` (`allAtOnce`, `series`, `category`, `seriesEl`, `categoryEl`) and `@animBg` (default true), or `a:bldDgm@bld` (`allAtOnce`, `one`, `lvlOne`, `lvlAtOnce`) and `@rev` (default false). | P1 | M4 | R |
| SR-ANI-123 | `p:bldOleChart` MUST map `@bld` (`allAtOnce`, `series`, `category`, `seriesEl`, `categoryEl`) and `@animBg` (default true). | P2 | M4 | R |
| SR-ANI-124 | `p:bldDgm` MUST map `@bld` with the 17 `ST_TLDiagramBuildType` values (FR-ANI-124). | P2 | M4 | R |
| SR-ANI-125 | On write, build entries MUST keep the order of the model's list. PowerPoint writes them in ascending order of the shape ID (`corpus/animation/timing/README.md`), and reads any order; the effect API (S20.03) inserts new entries in that order. | P1 | M4 | R |

### 5.7 Slide transitions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-140 | `p:transition` (child of `p:sld` and `p:sldLayout` after `p:clrMapOvr`, and of `p:sldMaster` after `p:sldLayoutIdLst`; always before `p:timing`) MUST map `@spd` (`slow`, `med`, `fast`; default `fast`), `@advClick` (default true) and `@advTm` (milliseconds) to `Speed`, `AdvanceOnClick` and `AdvanceAfter`. | P0 | M4 | R |
| SR-ANI-141 | The ECMA transition children MUST map to kinds: `p:blinds`, `p:checker`, `p:comb`, `p:randomBar` with `@dir` (`horz`, `vert`; default `horz`) to `OrientationOptions`. | P0 | M4 | R |
| SR-ANI-142 | `p:cover` and `p:pull` with `@dir` (`l`, `u`, `r`, `d`, `lu`, `ru`, `ld`, `rd`; default `l`) MUST map to `EightDirectionOptions`. | P0 | M4 | R |
| SR-ANI-143 | `p:push` and `p:wipe` with `@dir` (`l`, `u`, `r`, `d`; default `l`) MUST map to `SideDirectionOptions`. | P0 | M4 | R |
| SR-ANI-144 | `p:cut` and `p:fade` with `@thruBlk` (default false) MUST map to `ThroughBlackOptions`. | P0 | M4 | R |
| SR-ANI-145 | `p:split` with `@orient` (`horz`, `vert`; default `horz`) and `@dir` (`in`, `out`; default `out`) MUST map to `SplitOptions`. | P0 | M4 | R |
| SR-ANI-146 | `p:strips` with `@dir` (`lu`, `ru`, `ld`, `rd`; default `lu`) MUST map to `CornerDirectionOptions`; `p:wheel@spokes` (default 4) to `WheelOptions`; `p:zoom@dir` (`in`, `out`; default `out`) to `InOutOptions`. | P0 | M4 | R |
| SR-ANI-147 | `p:circle`, `p:diamond`, `p:dissolve`, `p:newsflash`, `p:plus`, `p:random` and `p:wedge` MUST map to their kinds with `NoTransitionOptions`. | P0 | M4 | R |
| SR-ANI-148 | A `p:transition` with no transition child MUST map to kind `None` while keeping its speed, advance and sound attributes; on write `None` with no other declared attribute MUST omit the element. | P0 | M4 | R |
| SR-ANI-160 | `p14:vortex` (`@dir` side, default `l`), `p14:pan` (`@dir` side, default `l`) and `p14:prism` (`@dir` side, default `l`; `@isContent`, `@isInverted`, default false) MUST map to Vortex, Pan and the prism kinds of section 3.8. | P1 | M4 | R |
| SR-ANI-161 | `p14:switch` and `p14:flip` (`@dir` `l`, `r`; default `r`) and `p14:ferris`, `p14:gallery`, `p14:conveyor` (`@dir` `l`, `r`; default `l`) MUST map to `LeftRightOptions`. | P1 | M4 | R |
| SR-ANI-162 | `p14:ripple@dir` (`center`, `lu`, `ru`, `ld`, `rd`; default `center`) MUST map to `RippleOptions`; `p14:doors@dir` and `p14:window@dir` (`horz`, `vert`; default `horz`) to `OrientationOptions`. | P1 | M4 | R |
| SR-ANI-163 | `p14:glitter` (`@dir` side, default `l`; `@pattern` `diamond`, `hexagon`, default `diamond`) MUST map to `GlitterOptions`; `p14:shred` (`@pattern` `strip`, `rectangle`, default `strip`; `@dir` in or out, default `in`) to `ShredOptions`. | P1 | M4 | R |
| SR-ANI-164 | `p14:warp@dir` (default `out`) MUST map to `InOutOptions`; `p14:flythrough` (`@dir` default `in`, `@hasBounce` default false) to `FlyThroughOptions`; `p14:reveal` (`@thruBlk` default false, `@dir` `l`, `r`, default `l`) to `RevealOptions`. | P1 | M4 | R |
| SR-ANI-165 | `p14:honeycomb` and `p14:flash` MUST map with `NoTransitionOptions`; `p14:wheelReverse@spokes` (default 4) to `WheelOptions`. | P1 | M4 | R |
| SR-ANI-166 | `p:transition@p14:dur` (milliseconds) MUST map to `Duration`. | P0 | M4 | R |
| SR-ANI-180 | `p15:prstTrans` MUST map `@prst` (the 12 names of section 3.8; required: PowerPoint does not open a file without it, and an absent one is read as `fallOver`) and `@invX`, `@invY` (default false) to the p15 kinds and `PresetTransitionOptions`; an unknown `prst` value MUST be kept as `Unknown`. | P1 | M4 | R |
| SR-ANI-181 | `p159:morph@option` (`byObject`, `byWord`, `byChar`; required by PowerPoint, an absent one is read as `byObject`) MUST map to `Morph` with `MorphOptions`; newer Morph markup written by current PowerPoint (other option values, attributes or extension elements) MUST be kept and re-emitted verbatim. | P1 | M4 | R |

### 5.8 Alternate content, fallbacks and sounds

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-190 | A `p:transition` inside `mc:AlternateContent` MUST be read from the first `mc:Choice` whose `Requires` prefixes are all supported (`p14`, `p15`, `p159`), otherwise from `mc:Fallback`. | P0 | M4 | R |
| SR-ANI-191 | When the transition is unchanged since load, the writer MUST re-emit the original alternate content (all choices and the fallback) verbatim. | P0 | M4 | R |
| SR-ANI-192 | When a changed transition has a non-ECMA kind or a declared `Duration`, the writer MUST emit `mc:AlternateContent` with one `mc:Choice` whose `Requires` lists exactly the prefixes used (`p14` for `p14:dur` and p14 kinds, `p15` and `p14` for p15 kinds, `p159` and `p14` for Morph) and an `mc:Fallback` holding an ECMA transition. | P0 | M4 | R |
| SR-ANI-193 | The fallback transition MUST be the ECMA kind of the fallback table in section 6.12 with the same speed, advance and sound attributes and no `p14:dur`; for an ECMA kind with only a duration, the fallback MUST be the same kind. | P0 | M4 | R |
| SR-ANI-194 | Namespace declarations for `mc`, `p14`, `p15` and `p159` MUST be emitted on the `mc:AlternateContent` or `mc:Choice` element (as PowerPoint does), and the part root MUST NOT gain new `mc:Ignorable` prefixes for transitions. | P0 | M4 | C |
| SR-ANI-195 | An alternate content whose choices are all unsupported and which has no fallback MUST be preserved verbatim, map to kind `Unknown`, and report PS2013. | P1 | M4 | R |
| SR-ANI-200 | `p:sndAc/p:stSnd` MUST map `@loop` (default false) and child `p:snd` (`@r:embed`, `@name`, `@builtIn` default false) to `StartTransitionSound`; `p:sndAc/p:endSnd` to `StopPreviousSound`. | P1 | M4 | R |
| SR-ANI-201 | Transition and effect sound audio parts MUST be written with content type and extension from the audio's detected format ([15](15-media-ole-ink-zoom.md)), relationship type `…/relationships/audio`, and deduplicated by content hash. | P1 | M4 | R |

### 5.9 Facade mappings and PowerPoint conventions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-ANI-210 | Text builds MUST map: `AsOneObject` to an effect on the whole shape with `p:bldP@build` absent or `whole`; `AllParagraphsAtOnce` to `build="allAtOnce"` with one effect per paragraph sharing a group; `ByLevel(n)` to `build="p"` with `bldLvl="n"` for n above 1 and paragraph-range targets, one for each paragraph. The text without the fill and line is the character range from 4294967295 to 4294967295 when the shape is animated as one object. | P0 | M4 | R |
| SR-ANI-211 | Chart builds MUST map: by series to `a:bldChart bld="series"` with one effect per series targeting `a:chart seriesIdx` and `bldStep="series"`; by category likewise with `categoryIdx`; by element to `seriesEl` or `categoryEl` with both indices; the background step to `bldStep="gridLegend"` when `animBg` is true. An index that does not apply is left out. PowerPoint reads this markup and writes it back; its object model cannot make chart builds, so the markup of its dialog is not confirmed. `seriesIdx` is taken as `c:idx` of the series. | P1 | M4 | R |
| SR-ANI-212 | SmartArt builds MUST map: as one object to `p:bldGraphic/p:bldAsOne`; one by one to `a:bldDgm bld="one"` with one effect per node targeting `a:dgm id`; level at once and level one by one to `lvlAtOnce` and `lvlOne`. PowerPoint cannot animate the background of a SmartArt graphic, so no effect with the step `bg` is made. PowerPoint reads this markup and writes it back; its object model cannot make SmartArt builds, so the markup of its dialog is not confirmed. | P1 | M4 | R |
| SR-ANI-213 | `EffectTiming.Repeat` MUST map: `Count(n)` to `repeatCount` n × 1000 on the effect node's `p:cTn` (confirmed, `corpus/animation/timing/README.md`); `UntilNextClick` to `repeatCount="indefinite"` with an end condition `onNext` on the slide; `UntilEndOfSlide` to `repeatCount="indefinite"` without end condition. PowerPoint reads the last two and writes them back unchanged; its object model cannot set them, so the markup of its dialog is not confirmed. | P0 | M4 | R |
| SR-ANI-214 | `EffectTiming.Rewind` MUST map to `fill="remove"` on the effect par (true) or `fill="hold"` (false). | P0 | M4 | R |
| SR-ANI-215 | `AnimationEffect.Delay` MUST map to the effect par's start condition delay; the after-group delay MUST be the end time of the previous group (section 6.2). | P0 | M4 | R |
| SR-ANI-216 | The writer MUST NOT reorder, merge or renumber nodes of a tree that was not edited; edited trees MUST keep node IDs of unchanged nodes. | P0 | M4 | R |
| SR-ANI-217 | Compatibility values PowerPoint writes in timing (for example `rctx="PPT"` on behaviors and `presetClass` on non-effect nodes) MUST be preserved as read, and templates MUST write them as observed in team-created files. | P1 | M4 | R |
| SR-ANI-218 | The markup of 3D-model and ink effects (effect nodes, behaviors, extension elements in newer namespaces and the `mc:AlternateContent` around them) MUST round-trip unchanged; forms recorded under FR-ANI-182 MUST map to their catalog presets, everything else MUST stay preserved content on the effect, and new effects MUST be written only from team-captured templates. | P1 | M4 | R |

## 6. Behaviour and algorithms

### 6.1 Effective time node values

`CommonTimeNode.GetEffective()` applies these defaults to absent attributes. They are the schema defaults except where noted.

| Property | Default when absent |
|---|---|
| `Duration` | `p:set` and `p:cmd` without `dur`: 0; other behaviors without `dur`: indefinite (SMIL); media nodes: the media's intrinsic duration when [15](15-media-ole-ink-zoom.md) knows it, otherwise indefinite; containers: implicit from their children (section 6.5) |
| `RepeatCount`, `RepeatDuration` | 1 repetition; none |
| `Speed`, `Accelerate`, `Decelerate`, `AutoReverse` | 100%; 0; 0; false |
| `Restart` | `Always` for effects, `Never` for the root (PowerPoint writes `restart="never"` on `tmRoot`) |
| `Fill` | `Remove` (SMIL); the facade always declares `hold` on effect nodes, as PowerPoint does |
| `SyncBehavior`, `MasterRelation`, `Display` | `CanSlip`; none; true |
| Condition `Delay` | 0 |
| Iterate | `Element`, not backwards, interval 10% |
| `p:cMediaNode` | volume 50%, not muted, 1 slide, show when stopped |

### 6.2 Canonical sequence structure

PowerSharp writes, and the facade can edit, timing trees with this structure (verified against the files of PowerPoint 16.0 in `corpus/animation/structure/README.md`):

```
p:par            cTn id=1 dur=indefinite restart=never nodeType=tmRoot
  p:seq          concurrent=1 nextAc=seek; cTn dur=indefinite nodeType=mainSeq
                 prevCondLst: cond evt=onPrev delay=0 tgtEl/sldTgt
                 nextCondLst: cond evt=onNext delay=0 tgtEl/sldTgt
    p:par        click group: cTn fill=hold; stCondLst cond delay=indefinite
                 (the first group has, in addition, cond evt=onBegin delay=0 tn=<mainSeq id> when its first effect is AfterPrevious or WithPrevious)
      p:par      with/after group: cTn fill=hold; stCondLst cond delay=<start of group within the click group>
        p:par    effect: cTn presetID presetClass presetSubtype fill=hold grpId nodeType=clickEffect|withEffect|afterEffect
                 stCondLst cond delay=<effect delay>
                 childTnLst: behaviors and media nodes from the preset template
  p:seq          concurrent=1 nextAc=seek; cTn restart=whenNotActive fill=hold evtFilter=cancelBubble nodeType=interactiveSeq
                 stCondLst: cond evt=onClick delay=0 tgtEl/spTgt spid=<trigger>   (or the bookmark condition)
                 endSync: evt=end delay=0 rtn val=all
                 nextCondLst: cond evt=onClick delay=0 tgtEl/spTgt spid=<trigger>
    p:par        click group with stCondLst cond delay=0 (the first; delay=indefinite for the later ones), then groups and effects as above
  p:audio|p:video  media nodes after the sequences that play them; a video that starts in the main sequence has its own interactive sequence (togglePause) after its media node
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-260 | `SlideTiming.IsCanonical` MUST be true exactly when every sequence with `nodeType` `mainSeq` or `interactiveSeq` has the three-level structure above (click group, group, effect) with no other node kinds between the levels; unknown attributes and extension lists do not affect it. | P0 | M4 | U |
| FR-ANI-261 | The effect node type MUST be derived on write: `clickEffect` for the first effect of a click group, `withEffect` for an effect starting with its predecessor, `afterEffect` for the first effect of a later group. | P0 | M4 | R |
| FR-ANI-262 | The start delay of a group after the first in a click group MUST equal the start delay of the previous group plus the latest end time of its effects, recomputed whenever an effect's timing or the group membership changes. The end time is the delay plus the duration of the effect times its repeat count, twice with `autoRev`. As PowerPoint does, `spd` and `repeatDur` are not counted, and an effect of 1 ms, one without an end and one that repeats without an end count with their delay only (corpus/animation/presets/README.md). A gap that a file has between two groups is kept when an edit leaves the two next to each other. | P0 | M4 | U |
| FR-ANI-263 | When the first effect of the main sequence is `WithPrevious` or `AfterPrevious`, the first click group MUST start with the slide (condition `onBegin` of the main sequence, as observed in PowerPoint files) instead of waiting for a click. | P0 | M4 | R |
| FR-ANI-264 | Each interactive sequence MUST have a single trigger; adding an effect triggered by a shape that already has an interactive sequence MUST append to that sequence. | P0 | M4 | U |

### 6.3 Effect timing mapping

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-270 | `EffectTiming.Duration` MUST read the active duration of the effect's longest behavior chain (the time from the effect start to its last behavior end, excluding repeats) and, when set, MUST scale every behavior's `dur` and inner delays by new/old so that the template's internal proportions are kept. | P0 | M4 | U |
| FR-ANI-271 | `EffectTiming.Delay` MUST be the delay of the effect par's first start condition; setting it on an `AfterPrevious` or `WithPrevious` effect MUST shift only that effect and re-run FR-ANI-262 for later groups. | P0 | M4 | U |
| FR-ANI-272 | `Speed`, `Accelerate`, `Decelerate`, `AutoReverse` and `Restart` set through `EffectTiming` MUST be written on the effect node's `p:cTn` (not on each behavior), matching PowerPoint's effect options dialog. | P0 | M4 | R |
| FR-ANI-273 | Reading an effect whose timing attributes are on behaviors rather than the effect node MUST report them through `EffectTiming` when all behaviors agree and MUST report `EffectTiming.IsMixed = true` otherwise. | P1 | M4 | U |

### 6.4 Preset catalog and templates

Preset source files live in `src/PowerSharp/Animation/Presets/` as XML authored by the team, one file per preset class, compiled at build time into static tables (FR-ANI-181). Each preset element records:

```xml
<presets xmlns="https://powersharp.dev/schemas/effect-presets" class="entr" catalogVersion="1" application="PowerPoint 16.0 build 20625" date="2026-12-22" author="PowerSharp team">
  <preset id="10" type="Fade" name="fade" displayName="Fade" defaultDuration="500">
    <subtype id="0" name="None" source="entr-fade"/>
    <template>
      <!-- placeholders: {dur}, {dur*0.5}, {dur-1}, {color}, {angle}, {amount}, {opacity}, {path} and the variables of the subtype -->
      <set attr="style.visibility" to="visible" dur="1" delay="0" fill="hold"/>
      <animEffect transition="in" filter="fade" dur="{dur}"/>
    </template>
  </preset>
</presets>
```

The template language is a compact XML dialect owned by the team (not PresentationML), expanded into model nodes by `PresetTemplate.Expand(preset, subtype, target, options)`. [preset-format.md](../animation/preset-format.md) describes it. A preset without a template gives a name to the effects of files; creating one MUST be refused with the presets that have a template.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-280 | The preset source schema MUST be documented in `docs/animation/preset-format.md` and validated by the build; every preset MUST declare class, ID, name, subtypes, default duration, template and provenance. | P0 | M4 | C |
| FR-ANI-281 | Template placeholders MUST cover target, duration and arithmetic on it, direction or subtype tables, color, angle, amount, path and text unit, and expansion MUST fail at build time for an unknown placeholder. | P0 | M4 | U |
| FR-ANI-282 | Template expansion MUST produce exactly the node structure, attribute set and attribute order the team observed in PowerPoint for that preset and subtype, verified by an XML comparison test against the team-created source file. | P0 | M4 | R |
| FR-ANI-283 | Emphasis templates that set colors (Change Fill Color, Change Font Color, Color Pulse, Complementary Color and similar) MUST take the color as a `ColorSpec` and write it as DrawingML color markup, defaulting to the theme accent observed in PowerPoint when not given. | P1 | M4 | U |
| FR-ANI-284 | Motion-path templates MUST store paths in slide-fraction coordinates and write them unchanged for a target of any size, as PowerPoint does (FR-ANI-233). | P0 | M4 | U |
| FR-ANI-285 | The after-animation templates (dim, hide after, hide on next click), effect sound templates and media-call templates (`MediaPlay`, `MediaPause`, `MediaStop`) MUST be authored the same way and recorded with provenance. | P1 | M4 | R |
| FR-ANI-286 | `RandomEffects` (entrance and exit, preset 24) MUST be written as PowerPoint writes it (preset ID with a randomly chosen visual effect resolved at show time); the engine MUST evaluate it as a deterministic choice from a seeded list (section 6.5). | P2 | M4 | U |

### 6.5 Timeline evaluation engine

The engine lives in `PowerSharp` (namespace `PowerSharp.Animation`, IR-ANI-001); only `TransitionComposer` is in `PowerSharp.Rendering`. `SlideTimeline.Compile` builds an immutable time graph from the slide's timing tree and the slide's shapes; `Evaluate` is a pure function of the compiled graph, a `TimelinePosition` and an optional `TimelineInput`.

Time manipulations for a node with simple duration *d*, accelerate *a* and decelerate *b* (fractions, *a* + *b* ≤ 1), as in SMIL 3.0, except that PowerPoint changes the speed along half a wave of the cosine and not evenly (measured in exported videos, [timeline engine](../animation/timeline-engine.md)): the peak rate is *r* = 1 / (1 − *a*/2 − *b*/2), and for unfiltered simple time *t* in [0, *d*]:

```
t < a·d                : t' = r · (t/2 − a·d·sin(π·t / (a·d)) / (2π))
a·d ≤ t ≤ (1 − b)·d    : t' = r · (t − a·d/2)
t > (1 − b)·d          : u = d − t;  t' = d − r · (u/2 − b·d·sin(π·u / (b·d)) / (2π))
```

With `autoRev`, one iteration lasts 2·*d*; for local iteration time *s* in [0, 2·*d*) the unfiltered simple time is *s* when *s* < *d* and 2·*d* − *s* otherwise, and the acceleration filter above is applied after the reversal. Speed *k* scales the node's local time relative to its parent: local = *k* · (parent time − begin) for *k* > 0, and for *k* < 0 the active duration is played from its end.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-400 | `SlideTimeline.Compile` MUST build a time graph of every node of the slide's timing tree with resolved targets, and MUST be bound to the presentation version it was compiled from; evaluating it after a mutation MUST throw `InvalidOperationException`. | P0 | M4 | U |
| FR-ANI-401 | Begin times MUST be resolved from start conditions: a pure delay is relative to the parent's begin (`par`, `excl`) or the previous sibling's end (`seq`); `begin` and `end` events with a `p:tn` target are relative to that node's begin or end; `onBegin` and `onEnd` likewise; the earliest resolved condition wins (SMIL begin list). | P0 | M4 | U |
| FR-ANI-402 | A condition with `delay="indefinite"` inside a sequence MUST make that child wait for the sequence's next action: in the main sequence a click (`onNext`), in an interactive sequence the next trigger activation. | P0 | M4 | U |
| FR-ANI-403 | `p:par` children MUST begin relative to the parent's begin; `p:seq` children MUST begin, in order, when the previous child ends (plus delay) or when the next action fires for indefinite children; `p:excl` MUST stop the active child when another child begins. | P0 | M4 | U |
| FR-ANI-404 | `nextAc="seek"` MUST make a click during a running click group seek that group's timed content to its end (all its effects reach their fill state) before the next group begins, as PowerPoint does when clicking during an animation. | P0 | M4 | U |
| FR-ANI-405 | The simple duration MUST be `dur` (or the default of section 6.1); the active duration MUST be the minimum of simple duration × repeat count (× 2 with `autoRev`) and `repeatDur` when either is given, indefinite when the repeat count is indefinite without `repeatDur`, and the simple duration otherwise. | P0 | M4 | U |
| FR-ANI-406 | A container without `dur` MUST end when its children end: at `endSync` when given (`first`, `last`, `all` runtime nodes or a node reference), otherwise when its last child ends (SMIL implicit duration); a child with indefinite end makes the container's implicit end indefinite. | P0 | M4 | U |
| FR-ANI-407 | End conditions MUST end a node early when they resolve before its active end (for example `onNext` ending an until-next-click repetition), and a node with both an end condition and an indefinite active duration MUST end exactly at the condition. | P0 | M4 | U |
| FR-ANI-408 | Speed MUST scale the node's and its descendants' local time (FR-ANI-023), and accelerate and decelerate MUST filter simple time with the formulas above, applied after auto-reverse and before `tmFilter`. | P0 | M4 | U |
| FR-ANI-409 | After its active end, a node MUST apply its fill: `remove` drops its effect; `freeze` keeps the value at the active end until the parent's simple end; `hold` keeps it until the parent ends; `transition` keeps it until the slide ends. | P0 | M4 | U |
| FR-ANI-410 | `restart` MUST be honoured when a begin condition fires again: `always` restarts, `whenNotActive` restarts only after the active end, `never` ignores it. | P1 | M4 | U |
| FR-ANI-411 | `p:iterate` MUST expand the node into one instance per text element (paragraph-level element, word or letter of its target, section 6.9) with begin offsets of index × interval (fraction × simple duration, or absolute), reversed with `backwards`, and the container's implicit duration extended accordingly. | P0 | M4 | U |
| FR-ANI-412 | For each behavior instance and attribute, the engine MUST compute the animation value from `from`, `to`, `by` and keyframes per SMIL Animation: `from`–`to`, `from`–`by` (to = from + by), `by` only (additive from the underlying value), `to` only (from the underlying value). | P0 | M4 | U |
| FR-ANI-413 | Keyframed `p:anim` MUST interpolate between keyframes at their key times: `lin` linearly, `discrete` as a step holding each value until the next key time, the formula of a keyframe (`fmla`) MUST be evaluated from that keyframe to the next one with `$` bound to the interpolated value of the keyframes, or to the progress of the whole behavior when the keyframes have no value (as the presets of PowerPoint use it); an indefinite key time MUST hold the previous value. | P0 | M4 | U |
| FR-ANI-414 | Numeric attributes MUST interpolate as doubles; string attributes (`style.visibility`, `fill.type`, font names) MUST use discrete steps; color attributes MUST interpolate in the behavior's color space (RGB per channel, HSL with hue direction `cw` or `ccw`), starting from white on a shape without a fill and from black on one without a line when the behavior names no first color (measured in an exported video, whatever `a14:hiddenFill` and `a14:hiddenLine` say). | P0 | M4 | U |
| FR-ANI-415 | Values of numeric animations given as strings MUST be evaluated as formulas (section 6.6) with `#ppt_x`, `#ppt_y`, `#ppt_w`, `#ppt_h` bound to the target's declared center and size as slide fractions and `ppt_x` … `ppt_h` to the current animated values. | P0 | M4 | U |
| FR-ANI-416 | Behaviors on the same attribute and target MUST compose in priority order (later begin, then later in document order, wins) using the sandwich model: `repl` and `none` replace the underlying value, `sum` adds to it, `base` replaces it by the value counted from the declared (unanimated) one, `mult` multiplies; a behavior with only `by` adds, and `by` of a scale multiplies; `accumulate="always"` MUST add the end value of earlier repetitions. | P0 | M4 | U |
| FR-ANI-417 | `p:animMotion` MUST move the target by the path's position at the filtered progress, parameterized by arc length (paced), with coordinates relative to the shape's declared center for either `pathEditMode` (which only tells an editor what happens to the path when the shape moves), and `origin="layout"` applying the slide-layout offset rules of section 6.8. | P0 | M4 | U |
| FR-ANI-418 | `p:animRot` MUST add an angle about the shape center; `p:animScale` MUST scale about the shape center, scaling text with the shape whatever `zoomContents` says and recording `zoomContents` in the state (re-flowing text at the animated size is a documented simplification not attempted); `p:set` MUST apply its value for its active duration and fill. | P0 | M4 | U |
| FR-ANI-419 | `p:animEffect` MUST produce a `FilterState` with the filter kind, parameter, progress (filtered progress for `in`, 1 − progress for `out`) and seed; `p:progress` values MUST override the time-derived progress when present. | P0 | M4 | U |
| FR-ANI-420 | `p:cmd` and media nodes MUST produce `TimelineEvent` records (kind, target, command, time) at their begin; PowerSharp MUST NOT execute them. | P0 | M4 | U |
| FR-ANI-421 | `rand(x)` in formulas and random presets MUST use a deterministic generator seeded from (slide ID, time node ID, iteration index), so that repeated evaluation and every platform give identical values. | P0 | M4 | U |
| FR-ANI-422 | The initial state of a target (step 0, time 0) MUST be hidden when the first visibility-changing behavior that applies to it in sequence order sets it visible (an entrance), and visible otherwise; text ranges MUST follow the same rule per range. | P0 | M4 | U |
| FR-ANI-423 | Evaluating step *k* at offset *t* MUST give the state where every click group before *k* has run to its end with fills applied and click group *k* has run for time *t*; step `ClickCount` with a large offset MUST give the final state of the slide. | P0 | M4 | U |
| FR-ANI-424 | `TimelineInput` triggers MUST start interactive sequences at their times, honouring their `restart` and `nextAc` settings, and bookmark triggers MUST start bookmark-triggered sequences. | P1 | M4 | U |
| FR-ANI-425 | Behaviors on attributes the engine does not evaluate (section 3.10), unsupported formulas and unresolved targets MUST be skipped with one diagnostic per node (PS2016), leaving other behaviors evaluated. | P0 | M4 | U |
| FR-ANI-426 | `SlideAnimationState.IsStatic` MUST be true only when every target is visible at its declared geometry, opacity and colors with no filter, so that callers can reuse the static scene. | P1 | M4 | U |
| FR-ANI-427 | Timing trees of slide layouts and masters MUST be compiled and merged into the slide's timeline when the slide shows master shapes, with layout and master effects starting with the slide, matching PowerPoint (to be verified, section 13). | P3 | M4 | U |
| FR-ANI-428 | Enhancement: `SlideTimeline.Explain(shapeId, position)` MUST say why a target is visible or hidden, and where its offset, scale, rotation and opacity come from, at that click step and offset: the initial-state rule applied, then each contributing behavior with its effect ref, node ID, begin and end times, fill and composition step; the result MUST be a JSON-serializable record with a published schema, reachable by agents through a read-only tool proposed for [39](39-ai-services-mcp.md). | P1 | M4 | U |

### 6.6 Formula grammar

ECMA-376-1:2016 §19.5 defines the formula language used in `fmla` attributes and in expression-valued strings. PowerSharp parses it with this grammar (whitespace allowed between tokens):

```
formula    = additive
additive   = multiplicative *( ("+" / "-") multiplicative )
multiplicative = power *( ("*" / "/" / "%") power )
power      = unary [ "^" power ]
unary      = [ "-" / "+" ] primary
primary    = number / variable / function "(" formula *( "," formula ) ")" / "(" formula ")"
number     = 1*DIGIT [ "." *DIGIT ] [ ("e" / "E") [ "+" / "-" ] 1*DIGIT ] / "." 1*DIGIT
variable   = "$" / "pi" / "e" / [ "#" ] ( "ppt_x" / "ppt_y" / "ppt_w" / "ppt_h" )
function   = "abs" / "acos" / "asin" / "atan" / "ceil" / "cos" / "cosh" / "deg" / "exp" / "floor"
           / "ln" / "max" / "min" / "rad" / "rand" / "sin" / "sinh" / "sqrt" / "tan" / "tanh"
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-430 | The formula parser MUST implement the grammar above with the usual precedence (unary, power right-associative, multiplicative, additive), case-sensitive names, and `%` as the modulo operator. | P0 | M4 | U |
| FR-ANI-431 | Trigonometric functions MUST take radians; `deg` and `rad` MUST convert; `rand(x)` MUST return a value in [0, x) from the seeded generator (FR-ANI-421). | P0 | M4 | U |
| FR-ANI-432 | Evaluation MUST use `double`, return NaN-free results (division by zero and domain errors evaluate to 0 with PS2006 once per formula), and never recurse deeper than the limit in section 8. | P0 | M4 | U |
| FR-ANI-433 | Unknown functions or variables MUST make the formula unsupported (FR-ANI-425) without failing the load. | P0 | M4 | U |

### 6.7 Filter grammar

```
filter     = item *( ";" item )                 ; PowerPoint writes one item; extra items are kept
item       = name [ "(" parameter ")" ]
name       = "barn" / "blinds" / "box" / "checkerboard" / "circle" / "diamond" / "dissolve" / "fade"
           / "image" / "pixelate" / "plus" / "randombar" / "slide" / "stretch" / "strips" / "wedge" / "wheel" / "wipe"
parameter  = "across" / "down" / "downLeft" / "downRight" / "fromBottom" / "fromLeft" / "fromRight" / "fromTop"
           / "horizontal" / "in" / "inHorizontal" / "inVertical" / "left" / "out" / "outHorizontal" / "outVertical"
           / "right" / "up" / "upLeft" / "upRight" / "vertical" / 1*DIGIT     ; digits: wheel spokes 1, 2, 3, 4 or 8
```

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-440 | `FilterSpec.Parse` MUST accept the grammar above case-insensitively, keep the raw text, and treat unknown names or parameters as unsupported filters that render as `fade` with PS2016. | P0 | M4 | U |
| FR-ANI-441 | Every filter kind and parameter MUST define a mask function of progress (wipe, blinds, box, checkerboard, circle, diamond, dissolve, plus, randombar, strips, wedge, wheel, barn, slide, stretch, fade, pixelate, image), in the coordinates of RR-ANI-006. Kinds that sweep MUST have a soft front: alpha = clamp(((1 + e)·*q* − d)/e) with e = 1/7 and d the normalized distance from the start: along the axis for wipe; \|2x − 1\| for barn; the larger of the two for box; √((\|2x − 1\|² + \|2y − 1\|²)/2) for circle; their mean for diamond; the union of two bands for plus `out` and the product for `in`; the angle in the box stretched to a square for wedge and wheel; within each of 6 bands for blinds; within each of 6 by 6 cells, odd rows moved by half a cell, for checkerboard; the mean diagonal step of 16 by 16 squares for strips. An exit MUST take away in the direction in which the entrance brings, except blinds, checkerboard and strips, which MUST play the entrance backwards. Random bars (1.5 pt thick) MUST show the share S(*q*) and dissolve the share S(S(*q*)), where S is the smoothstep. (Measured in PowerPoint 16.0, build 20625, from exported videos; error of alpha about 0.02. Not measured and assumed by analogy: checkerboard `down`, wheels with several spokes, slide, stretch and pixelate. PowerPoint dissolves pixel by pixel; PowerSharp uses 64 cells on the longer side.) | P0 | M4 | V |

### 6.8 Motion paths

```
path       = segment *( segment )
segment    = command *( number number )        ; coordinate pairs; whitespace or commas separate numbers
command    = "M" / "m" / "L" / "l" / "C" / "c" / "Z" / "z" / "E" / "e"
```

`M` moves, `L` draws a line, `C` a cubic Bézier (three points), `Z` closes, `E` ends the path; lower-case commands are relative to the current point. Coordinates are fractions of the slide width (x) and height (y). PowerPoint writes paths starting at `M 0 0` relative to the shape's position.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-450 | The path parser MUST accept the grammar above, including implicit repeated commands (extra coordinate pairs repeat the previous command), and reject paths over the point limit of section 8 with PS2005. | P0 | M4 | U |
| FR-ANI-451 | Path coordinates MUST be offsets from the shape's declared center for either `pathEditMode`; the value matters only to an editor that moves the shape. | P0 | M4 | U |
| FR-ANI-452 | `rAng` MUST rotate the path about `rCtr` (slide fractions relative to the path origin) before evaluation. | P1 | M4 | U |
| FR-ANI-453 | Arc-length parameterization MUST flatten Bézier segments with a tolerance of 0.0001 slide fractions and interpolate linearly along the flattened length. | P0 | M4 | U |
| FR-ANI-454 | Preset paths MUST NOT depend on the size of the target: PowerPoint writes the same slide fractions for each (FR-ANI-233). | P1 | M4 | U |

### 6.9 Text iteration and text targets

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-460 | Iteration by letter MUST step over extended grapheme clusters (UAX #29) of the target text range, counted as PowerPoint counts them (`TextUnits`): white space takes no turn of its own and belongs to the unit before it, a break between paragraphs belongs to no unit; iteration by word MUST step over words, where signs around a word are a unit of their own and signs inside it (a-b, 3.5) are not. | P0 | M4 | U |
| FR-ANI-461 | Iteration by element MUST step over paragraphs of the target range (and over the shape as one element when the target is the whole shape without text range). | P0 | M4 | U |
| FR-ANI-462 | The engine MUST report per-range state (`TextRangeState`) with UTF-16 ranges into the text body, so that scene construction can draw only visible runs and apply per-range color and opacity. | P0 | M4 | U |

### 6.10 Transition frame algorithms

`TransitionComposer.Compose` returns a display list for progress *p* in [0, 1]. Notation: page width *W* and height *H* in points, center (*cx*, *cy*), outgoing page *O* and incoming page *I* (each drawn with `DrawList` of its page display list), eased progress *q* = ease(*p*). "Reveal *I* in *R*" means: draw *O*, then draw *I* clipped to region *R*. Directions name the direction of motion; PowerPoint's UI label "From Right" is motion to the left, to be confirmed per kind on team files. Counts and sizes marked "calibrated" start at the given value and are tuned by the team against reference frames (TR-ANI-021).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-500 | `Compose` MUST be a pure function of (effective transition, *p*, *O*, *I*, page size, seed): at *p* = 0 the result MUST draw exactly *O* and at *p* = 1 exactly *I*, except where this section says otherwise (cut through black). | P0 | M4 | U |
| FR-ANI-501 | `Compose` MUST express every effect with display-list commands only (transforms, clips, layers with opacity and masks, sub-lists), so that every backend renders transitions; regions MUST be built as paths in page space. | P0 | M4 | U |
| FR-ANI-502 | The seed MUST default to a hash of the incoming slide ID so that random-looking transitions (dissolve, random bars, random, vortex, shred, fracture, honeycomb, glitter) are deterministic across runs and platforms. | P0 | M4 | U |
| FR-ANI-503 | Easing MUST be the one of the kind, read from videos that PowerPoint 16.0 (build 20625) exported at 30 frames per second (error about 0.02 in *q*): linear for reveal transitions and zoom; smoothstep (*q* = 3*p*² − 2*p*³) for fade; *q* = 2*p*² up to *p* = ½ and 1 − 2(1 − *p*)² after it for push; the logistic curve L(c, s) = 1/(1 + e^((c − *p*)·s)), stretched to run from 0 to 1, with (½, 12.5) for cover, (½, 11) for pull, (0.272, 9.1) for cover and (0.249, 23.7) for pull in the diagonal directions. The curves of the kinds of PowerPoint 2010 and 2013 are recorded in their algorithms. | P1 | M4 | V |
| FR-ANI-504 | Every kind, including `Unknown`, MUST produce frames: kinds without a dedicated algorithm MUST use the fallback algorithm (fade), and `GetFidelity` MUST report `Exact`, `Approximate` or `Fallback` per kind. | P0 | M4 | U |
| FR-ANI-505 | Three-dimensional kinds MUST be approximated in 2D: a face rotating about an axis MUST be drawn as S strips (24) parallel to the axis, each with the affine transform of its perspective-projected quadrilateral, scaled by its larger end and cut off at the exact outline of the projected face so that neighbors leave no gap (camera distance 2·max(*W*, *H*) unless a kind has a fitted one), with a black overlay of opacity 0.5·(1 − abs(cos θ))² for shading. (The exponent was chosen by eye against frames of PowerPoint 16.0, build 20625, whose faces stay bright until they are turned far.) | P1 | M4 | V |
| FR-ANI-510 | Blinds MUST cut the page into 14 level or 18 upright slats over black. A slat is a bar with *O* and *I* on two neighboring faces that turns by a quarter within 0.3 of the time; the slats in the middle start at *p* = 0.13, those at the edges at 0.4. During the turn by θ the slat MUST show *O* narrowed to cos θ/(sin θ + cos θ) of its thickness and *I* on the rest. (Counts and times measured in PowerPoint; the perspective of the slats is left out, so the kind is `Approximate`.) | P1 | M4 | V |
| FR-ANI-511 | Checker MUST cut the page into 7 columns by 5 rows of tiles that turn half around over black, each within 0.3 of the time, with *O* on the front and *I* on the back; the start runs from 0.08 at the first column (first row for vertical orientation) to 0.48 at the last, plus a seeded delay of up to 0.14. (Counts and order measured in PowerPoint; the perspective of the tiles is left out, so the kind is `Approximate`.) | P1 | M4 | V |
| FR-ANI-512 | Circle MUST blend *I* over *O* with the alpha S(((1 + e)·*q* − d)/e), where S is the smoothstep, d the distance from the center divided by ½·√(*W*² + *H*²) and e = ⅓ the width of the front. (Measured in PowerPoint, error about 0.02 in alpha; the kinds below that name a front use the same law.) | P1 | M4 | V |
| FR-ANI-513 | Comb MUST cut *O* into 7 level or 10 upright teeth over *I*; even teeth MUST leave to one side and odd ones to the other with the square of the time since their start: (1.597·(*p* − 0.025 − 0.0475·k))² page widths for the level tooth k counted from the bottom, (2.12·(*p* − 0.166))² page heights for all upright teeth. (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-514 | Cover MUST draw *O* static and *I* translated by (1 − *q*) times the page extent opposite to the motion direction (both extents for diagonal directions). | P1 | M4 | V |
| FR-ANI-515 | Cut MUST draw *I* for every *p* > 0; with through black it MUST draw a black page for 0 < *p* < 0.5 and *I* from 0.5. | P1 | M4 | V |
| FR-ANI-516 | Diamond MUST blend *I* over *O* with the front of FR-ANI-512 where d = \|x − *cx*\|/*W* + \|y − *cy*\|/*H* and e = ⅓. (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-517 | Dissolve MUST reveal *I* in the union of cells of a grid of 55 columns by 42 rows whose seeded threshold *u* in [0, 1) is below *q*. (Grid measured in PowerPoint; the thresholds are PowerSharp's own.) | P1 | M4 | V |
| FR-ANI-518 | Fade MUST draw *I* over *O* with opacity *q*; through black MUST draw *O* under a black overlay of opacity 2*q* for *q* < 0.5 and *I* under a black overlay of opacity 2 − 2*q* after. | P0 | M4 | V |
| FR-ANI-519 | Newsflash MUST draw *I* over *O* scaled by *q* about the center, rotated by 400°·(1 − *q*) and with opacity min(1, 3.4·*q*). (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-520 | Plus MUST blend *I* over *O* with 1 − (1 − a)(1 − b), where a and b are the alphas of the front of FR-ANI-512 (e = ⅓) for d = \|x − *cx*\|/(*W*/2) and d = \|y − *cy*\|/(*H*/2). (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-521 | Pull MUST draw *I* static and *O* translated by *q* times the page extent in the motion direction. | P1 | M4 | V |
| FR-ANI-522 | Push MUST translate *O* by *q* and *I* by (*q* − 1) times the page extent in the motion direction. | P0 | M4 | V |
| FR-ANI-523 | Random MUST pick one ECMA kind other than None, Cut and Random, with the family's default options, from the seed, and render it. | P2 | M4 | U |
| FR-ANI-524 | Random bars MUST blend *I* over *O* with an alpha that varies along the axis across the bars: 72 seeded thresholds *u* on the shorter side of the page (as many per length on the longer one), the front of FR-ANI-512 with d = *u* and e = 1, and linear values between neighbors. (Look measured in PowerPoint; the thresholds are PowerSharp's own.) | P1 | M4 | V |
| FR-ANI-525 | Split MUST blend *I* over *O* with the front of FR-ANI-512 where e = 1 and d is the distance from the center line of the orientation divided by half the page extent for `out`, and 1 minus that for `in`. (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-526 | Strips MUST blend *I* over *O* with the front of FR-ANI-512 where e = 1 and d is the mean of the two normalized distances from the corner opposite to the motion direction. (Measured in PowerPoint, which shows no staircase.) | P1 | M4 | V |
| FR-ANI-527 | Wedge MUST blend *I* over *O* with the front of FR-ANI-512 where e = ⅓ and d is the angle from the upward vertical, on the page stretched to a square, divided by 180°. (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-528 | Wheel MUST blend *I* over *O* with the front of FR-ANI-512 where e = ⅛ and d is the angle from the spoke before the point, clockwise on the page stretched to a square, divided by 360°/N (N = spokes, the first at the upward vertical); WheelReverse MUST count counterclockwise. (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-529 | Wipe MUST blend *I* over *O* with the front of FR-ANI-512 where e = 1 and d is the distance from the edge where the motion starts divided by the page extent; the front is as wide as the page. (Measured in PowerPoint.) | P0 | M4 | V |
| FR-ANI-530 | Zoom `in` MUST show *O* in the centered box of 1 − 2*q* times the page and *I* around it, and *I* alone from *q* = ½; `out` MUST show *O* alone up to *q* = ½ and then *I* in the centered box of 2*q* − 1 times the page. Nothing is scaled. (Measured in PowerPoint.) | P1 | M4 | V |
| FR-ANI-540 | Flash MUST go through white: *O* under a white overlay whose opacity grows to 1 at 0.16 of the time, then *I* under one that stays white to 0.37 and fades evenly until the end. (Measured in PowerPoint 16.0, build 20625.) | P2 | M6 | V |
| FR-ANI-541 | Reveal MUST fade the contents of *O* out and then those of *I* in, each by a soft front that crosses the page, while the background goes evenly from one color to the other. For a reveal to the left the contents of *O* go first at the right and those of *I* come first at the left; to the right it is mirrored. Through black, whole pages fade to and from black with both fronts the other way round. (Measured in PowerPoint; the shape of the front is fitted.) | P2 | M6 | V |
| FR-ANI-542 | Ripple MUST reveal *I* behind a dark, soft ring that begins at the center, or at the corner opposite to that of its direction, which names the corner to which the wave runs (measured). Honeycomb MUST break *O* into hexagon cells that come toward the eye and vanish in a seeded order, and then gather *I* from small cells near the middle. The bending of the pages in the wave is not drawn. | P2 | M6 | V |
| FR-ANI-543 | Vortex, Shred and Glitter MUST break the pages into seeded tiles (squares, strips or rectangles, diamonds or hexagons). Vortex blows *O* away from the side where the motion starts and gathers *I* in the second half; Shred moves the pieces apart, away from or toward the eye, and changes the page at 0.57 of the time; Glitter turns each cell through black, beginning at the side that its direction names (measured: `r` begins at the right edge). Order, size and paths of the tiles are PowerSharp's own. | P2 | M6 | V |
| FR-ANI-544 | Switch, Flip, the prism kinds (Cube, Box, Rotate, Orbit), Doors, Window and Ferris MUST rotate faces with the strip perspective technique of FR-ANI-505 using each kind's axis, direction and content-only flag. | P2 | M6 | V |
| FR-ANI-545 | Gallery, Conveyor, Pan, Warp and Flythrough MUST move and scale *O* and *I* (with flythrough bounce as a 5% overshoot settling over the last 20% of *p*). Gallery and Conveyor pass on a wall that turns up to 0.35 rad (FR-ANI-505); Conveyor, Pan and Flythrough move the contents only, over a background that goes evenly from one color to the other; the way of Pan follows a measured curve. | P2 | M6 | V |
| FR-ANI-560 | FallOver, Drape, Curtains and Wind MUST be approximated with strip transforms: *O* falls backward about the bottom edge, *I* drapes down over *O*, two halves of *O* are gathered as curtains and drawn out at the sides, and *O* waves and is blown out. `invX` and `invY` MUST mirror the frame. Wind goes to the right without `invX` and to the left with it (measured). | P2 | M6 | V |
| FR-ANI-561 | Prestige, Fracture and Crush MUST be approximated over *I*: *O* as a cloth that is pulled up at a place near its middle after a pause of a quarter of the time, seeded shards around the place that is hit, of which the nearer ones fall first, and a grid of triangles that is crumpled to a ball and dropped. | P2 | M6 | V |
| FR-ANI-562 | PeelOff, PageCurlSingle, PageCurlDouble, Airplane and Origami MUST be approximated with folds: for PeelOff a line that moves from the bottom right to the top left corner, with the folded part of *O* mirrored across it and shaded; for the page curls a page, or the right half of one, that bends about its left edge or the spine; for Airplane and Origami fixed lines about which parts of *O* are folded, after which the figure MUST fly out of the frame. *I* is seen beneath. | P2 | M6 | V |

### 6.11 Morph

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-570 | Morph matching MUST pair shapes of the outgoing and incoming slides in this order: equal names starting with `!!` (ordinal, ignoring case, to be verified); equal `a16:creationId`; equal names and shape kinds; then, for remaining shapes of the same kind, equal text, equal picture blob or equal preset geometry, paired greedily by smallest center distance in z-order. | P1 | M6 | U |
| FR-ANI-571 | For each matched pair the frame MUST interpolate center position and size linearly, rotation along the shorter arc, solid fill and line colors per sRGB channel, line width and opacity, with the measured easing *s* = 4*p*² for *p* < 1/4 and 1 − 4(1 − *p*)²/3 from there (PowerPoint 16.0 build 20625, 29 frames of an exported video, RMS error 0.007). Looks that have nothing in between (other fills, line styles, effects or 3D formats) MUST cross-fade. The shapes of a group are matched and moved one by one. `MorphScene.Create(session, outgoing, incoming, granularity)` matches the slides once and `Compose(progress)` draws a frame; `TransitionComposeOptions.Morph` hands it to the composer, which draws Morph as a fade without it. Slides take part as they look at rest: their animations have no part. | P1 | M6 | V |
| FR-ANI-572 | The outlines of matched shapes MUST be interpolated point by point, whether the geometries are of one preset or not. Figures are paired in their order; every line and curve that has a length gets an equal share of the way around its figure from the start point, both figures are cut at the breaks of both, and points at equal parts of the way move to each other in straight lines (measured: seven pairs of presets, PowerPoint 16.0 build 20625, RMS difference of the frames at most 0.020). A figure without a partner, such as the hole of a donut, MUST grow from its middle or shrink to it while the two looks cross-fade. Geometries whose paths do not correspond (number, fill mode, line, open or closed) MUST cross-fade the two renderings inside the interpolated bounds. | P1 | M6 | V |
| FR-ANI-573 | Matched pictures with the same image blob MUST interpolate crop rectangles; different images MUST cross-fade. | P2 | M6 | V |
| FR-ANI-574 | With `ByObject`, text of matched shapes MUST cross-fade, each text with its own lines and moving with the center of its shape; with `ByWord` or `ByCharacter`, equal words (UAX #29) or grapheme clusters MUST be matched whatever their order, of repeated ones the last (measured: "red green blue" to "blue red gray"), and moved from their laid-out positions in *O* to those in *I*, unmatched units fading in place as in FR-ANI-575. | P2 | M6 | V |
| FR-ANI-575 | Unmatched outgoing shapes MUST fade out with the opacity 1 − 3*s* and unmatched incoming shapes MUST fade in with 3*s* − 2, both cut to 0 to 1 (*s* is the eased progress of FR-ANI-571; measured, error 0.03); the background MUST cross-fade with *s*; drawing order MUST follow the incoming slide's z-order with fading-out shapes beneath. | P1 | M6 | V |
| FR-ANI-576 | `MorphMatcher.Match(outgoing, incoming, granularity)` MUST be public so that lint (PSL2007) and callers can inspect pairs without rendering. | P1 | M4 | U |
| FR-ANI-577 | Morph between matched 3D-model frames MUST interpolate frame position, size and rotation and cross-fade the two poster images; model orientation and camera changes MUST be approximated by that cross-fade with PS2018. | P2 | M6 | V |

### 6.12 Fallback transitions on write

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-590 | The fallback ECMA kind written for a non-ECMA kind MUST come from the table `TransitionFallbacks` in code, initially `Fade` (not through black) for every p14, p15 and p159 kind, refined per kind to what PowerPoint writes in team-created files. | P0 | M4 | R |
| FR-ANI-591 | The fallback MUST keep the transition's speed, advance settings and sound so that ECMA-only consumers keep timing and sound. | P0 | M4 | R |

### 6.13 Frame enumeration for export

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-580 | `EnumerateFrames` MUST validate options (frames per second in (0, 120], durations positive) and yield frames at times *n*/fps computed from the integer frame index, so that long sequences do not drift. | P0 | M4 | U |
| FR-ANI-581 | With `IncludeTransition`, the first frames MUST cover the slide's incoming transition over its effective duration, carrying `TransitionProgress`, before step 0 begins. | P0 | M4 | U |
| FR-ANI-582 | `UseSlideTimings` MUST advance clicks only through automatic triggers and end the slide at the transition's `AdvanceAfter` or when timed content ends, whichever is later; `ClickAfterDelay` MUST simulate a click `ClickDelay` after each step's timed content settles; `StopAtClicks` MUST end the enumeration at the first click wait and report the remaining steps. | P0 | M4 | U |
| FR-ANI-583 | Indefinite repetitions and indefinite durations MUST be cut at `IndefiniteRepeatCap` after they begin, and the whole enumeration at `MaxDuration`, with the cut reported in the last frame. | P0 | M4 | U |
| FR-ANI-584 | Consecutive frames with equal states MUST be marked (`AnimationFrame.SameAsPrevious`) so that encoders can merge them ([30](30-web-exports.md)). | P1 | M4 | U |
| FR-ANI-585 | Timeline events (sounds, media commands) MUST be exposed with frame-accurate times through `GetEvents` for HTML5 export. | P1 | M4 | U |
| FR-ANI-586 | `PresentationTimeline.EnumerateFrames(slides, options)` MUST chain slides, inserting each slide's incoming transition, for whole-deck frame export. | P1 | M4 | U |
| FR-ANI-587 | Enhancement: with `TimelineOptions.ReducedMotion`, the engine and the frame contract MUST replace entrance and exit effects that move, scale, rotate or wipe by fades with the same timing, suppress emphasis motion, slow flashing effects to at most three flashes per second, and compose every transition other than fade, cut and dissolve as fade (WCAG 2.2 §2.3.1, §2.3.3); a `ReducedMotionReport` MUST list each substitution by effect ref so exporters ([30](30-web-exports.md)) can disclose it. | P1 | M4 | U |
| FR-ANI-589 | Enhancement: `SlideTimeline.GetStepStates()` MUST return the settled state after each click step (step 0 to `ClickCount`), so static exporters can emit one page per build step; whether they do is decided by [27](27-pdf-export.md) and [30](30-web-exports.md). | P2 | M4 | U |

## 7. Rendering rules

Static rendering (thumbnails, PDF, XPS, SVG, raster export) shows every shape in its declared state, as PowerPoint's export does; animation applies only when a caller renders an animated state ([24](24-scene-construction.md) `RenderOptions.AnimationState`).

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-ANI-001 | Scene construction MUST ignore timing and transitions when no animation state is supplied, drawing every non-hidden shape in its declared state. | P0 | M4 | V |
| RR-ANI-002 | With an animation state, shapes whose `TargetAnimationState.Visible` is false MUST NOT be drawn, and shapes absent from the state MUST be drawn as declared. | P0 | M4 | V |
| RR-ANI-003 | An animated shape MUST be drawn with the transform declared rotation and position, then pre-multiplied in this order: scale about the shape center along the edges of the slide, also for a shape that is turned as declared, rotation about the center, translation by the offset; group members MUST inherit their group's animated transform, and a text range MUST be scaled and turned about the center of its own box. (Measured in PowerPoint 16.0, build 20625: a turned shape is skewed by an uneven scale, and the scale widens lines and text as well.) | P0 | M4 | V |
| RR-ANI-004 | Opacity below 1 MUST wrap the shape (fill, line, effects and text) in one layer with that opacity, not per-part opacity. | P0 | M4 | V |
| RR-ANI-005 | Animated fill, line and text colors MUST replace the corresponding effective colors after theme resolution, keeping the declared alpha unless the animated color carries its own. An animated fill color MUST fill also a shape without a fill. A line that only the animation shows MUST be thin (0.75 pt), whatever width is declared. (Measured in PowerPoint; the width of that line is an estimate.) | P0 | M4 | V |
| RR-ANI-006 | A `FilterState` MUST render the shape inside a layer whose mask is the filter's mask at its progress (FR-ANI-441); `in` filters reveal the shape, `out` filters hide it; `fade` MUST be a layer opacity rather than a mask. The mask MUST run along the edges of the slide over the box around everything that the declared shape draws (its rotation, line and shadow included; all members for a group; the own box for a text range) and MUST then move, scale and turn with the animated shape. (Measured in PowerPoint.) | P0 | M4 | V |
| RR-ANI-007 | Text range states MUST draw only visible ranges, keeping the paragraph layout of the full text (hidden runs keep their space), and MUST apply per-range color and opacity. | P0 | M4 | V |
| RR-ANI-008 | A background sub-target animation (`p:bg`) MUST apply to the shape's fill, line and effects only; paragraph targets MUST apply to their text only. | P1 | M4 | V |
| RR-ANI-009 | Chart element states (series, category, point) MUST be passed to chart scene construction ([17](17-charts-rendering.md)) as per-element visibility and opacity, with the layout of the full chart; parts that look otherwise than the rest MUST be drawn after it, each in one layer. Drop lines, high-low lines, up-down bars and the area of an area series belong to the whole series or group and show with its first visible point. SmartArt node states MUST apply to the node's generated shapes ([18](18-smartart.md)). | P1 | M4 | V |
| RR-ANI-010 | Motion offsets MUST be converted from slide fractions to points with the slide size before transforming. | P0 | M4 | V |
| RR-ANI-011 | After-animation dim colors MUST replace the colors of the fill, the line and the text alike, of each only when the target has it. In a build by paragraph the shape without its text and each paragraph dim on their own. (Measured in PowerPoint.) | P1 | M4 | V |
| RR-ANI-012 | Transition frames MUST be rendered by drawing the composed display list of `TransitionComposer` with the same backend as static pages, so that raster, SVG and PDF frames match ([03](03-display-list.md)). | P0 | M4 | V |
| RR-ANI-013 | Hard masks with many cells (dissolve, the cells and bars of filters) MUST be emitted as a single path with even-odd fill per frame, not one command per cell; tiles that move or turn one by one (checker, blinds) are drawn one by one, and those that rest as a single path. | P1 | M4 | B |
| RR-ANI-014 | `RenderForVision` of an animation state MUST name the effects that run on a marked shape in `MarkMapEntry.Effects` (`effects` in the JSON) by the refs that views and operations use, for example `slide:257/timing/main/effect:2` ([38](38-ai-agent-interface.md) §8). Shapes that are hidden at that moment get no mark. | P2 | M4 | V |
| RR-ANI-015 | Rendering an animation state MUST NOT change the presentation or its version. | P0 | M4 | U |
| RR-ANI-016 | A 3D-model effect MUST render on the frame's poster or fallback picture ([15](15-media-ole-ink-zoom.md)) with the catalog's 2D approximation (Arrive: fade in with scale from 80%; Leave: fade out with scale to 80%) or, for Turntable, Swing and Jump & Turn, the static poster, reporting PS2018 once per effect. The size comes from the attributes `3d.object.scale.x` and `.y`. (The 80% of Arrive are measured in PowerPoint; those of Leave are assumed to be the same, because no file with it could be made. The jump of Jump & Turn, `3d.object.translation.y`, is left out with its turn.) | P1 | M4 | V |

## 8. Errors, limits and security

### 8.1 Diagnostics

| Code | Severity | When |
|---|---|---|
| PS2001 | warning | A target names a shape ID that does not exist on the slide, layout or master; node kept |
| PS2002 | warning | Duplicate time node IDs; later duplicates renumbered and conditions referencing them rebound in document order |
| PS2003 | warning | Invalid attribute value (time, percentage, enum token); attribute dropped from the model and kept as preserved raw text |
| PS2004 | info | Effect preset (class, ID) not in the catalog; effect kept as custom |
| PS2005 | warning | Motion path or point types cannot be parsed or exceed limits; raw text kept, behavior not evaluated |
| PS2006 | warning | Formula cannot be parsed, or evaluates with a domain error; raw text kept |
| PS2007 | info | Transition child unknown; preserved as `Unknown` |
| PS2008 | error | Timing tree exceeds a limit of section 8.2; the whole `p:timing` kept as preserved content and the model's `Timing` is read-only |
| PS2009 | info | Build entry without a referencing effect, or effect group ID without a build entry where one is expected |
| PS2010 | info | Timing tree is not canonical (section 6.2); facade read-only until `Normalize()` |
| PS2011 | warning | Condition references a missing time node |
| PS2012 | warning | Sound or media relationship missing or not audio; target kept, not evaluated |
| PS2013 | warning | Alternate content with no supported choice and no fallback |
| PS2014 | info | Unsupported `tmFilter` or `evtFilter` ignored by the engine |
| PS2015 | info | Stale `mc:AlternateContent` around an edited `p:timing` dropped on write |
| PS2016 | info | Behavior skipped by the engine (unsupported attribute, filter or target) |
| PS2017 | warning | `accel` + `decel` above 100% on read; both scaled down proportionally |
| PS2018 | info | 3D-model or ink effect, or Morph between 3D models, rendered as a 2D approximation or static state |
| PS2019 | info | {count} animation effects were removed, because what they animated is gone |

### 8.2 Limits

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-800 | Readers MUST enforce per-slide limits from [05](05-diagnostics-limits-resources.md) with these values: `ResourceLimits.MaxTimingNodes` time nodes (default 100,000), and the fixed nesting depth 64, 1,000 keyframes per behavior, 10,000 motion-path points, 4,096 characters per formula, 2,000 build entries; exceeding one MUST produce PS2008 and keep the timing as preserved content. | P0 | M4 | F |
| FR-ANI-801 | Formula evaluation MUST be iterative or depth-bounded (expression depth 256) and MUST NOT allocate per evaluation after compilation. | P0 | M4 | U |
| FR-ANI-802 | Iterate expansion MUST be bounded by 100,000 instances per slide; beyond it the engine MUST evaluate the node as a whole (no iteration) with PS2016. | P0 | M4 | U |
| FR-ANI-803 | `EnumerateFrames` MUST stop at `MaxDuration` and at the frame limit of [05](05-diagnostics-limits-resources.md) (default 100,000 frames per call), raising `ResourceLimitExceededException` only when the caller asked for exact completion. | P0 | M4 | U |
| FR-ANI-804 | Time values above 4,294,967,295 ms and repeat counts above 1,000,000 MUST be treated as invalid (PS2003); computations MUST saturate rather than overflow. | P0 | M4 | U |
| FR-ANI-805 | Readers MUST honour cancellation between slides' timing parts and the engine MUST honour cancellation between frames ([05](05-diagnostics-limits-resources.md)). | P1 | M4 | U |

### 8.3 Security

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-810 | Commands (`p:cmd`), OLE verbs, media calls and sounds MUST NOT be executed, played or resolved to external resources by PowerSharp; they appear only as data and timeline events. | P0 | M4 | U |
| FR-ANI-811 | Sound and media targets with external (`TargetMode="External"`) relationships MUST NOT be fetched; they MUST be reported to the caller's `IResourceResolver` only when the caller asks to resolve media ([05](05-diagnostics-limits-resources.md)). | P0 | M4 | U |
| FR-ANI-812 | Malformed timing markup MUST never fail the presentation load; the worst case is the read-only preserved timing of FR-ANI-800. | P0 | M4 | F |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-ANI-001 | Reading and building the model for a slide with 200 effects (about 2,000 time nodes) MUST take under 3 ms and allocate under 1.5 MB after warm-up on the reference machine of [35](35-nfr-performance.md). | P1 | M4 | B |
| NFR-ANI-002 | Writing the same timing MUST take under 2 ms and allocate under 512 KB beyond the output buffer. | P1 | M4 | B |
| NFR-ANI-003 | `SlideTimeline.Compile` for that slide MUST take under 5 ms; `Evaluate` MUST take under 200 µs per position and allocate under 16 KB beyond the returned state. | P1 | M4 | B |
| NFR-ANI-004 | Enumerating 30 seconds at 30 fps of states for a 50-effect slide MUST take under 50 ms excluding rendering. | P1 | M4 | B |
| NFR-ANI-005 | `TransitionComposer.Compose` MUST take under 1 ms per frame for every Exact kind and under 5 ms for Approximate kinds, excluding rasterization. | P1 | M4 | B |
| NFR-ANI-006 | The preset catalog MUST initialize lazily in under 1 ms and occupy under 1 MB of memory. | P2 | M4 | B |
| NFR-ANI-007 | Evaluation results and composed frames MUST be bit-identical across Tier 1 RIDs for the same inputs (no culture, time-zone or non-deterministic floating-point dependence; fixed operation order; no fused multiply-add assumptions). | P0 | M4 | U |
| NFR-ANI-008 | Compiled timelines MUST be immutable and safe to evaluate from multiple threads concurrently (01 §8). | P0 | M4 | U |
| NFR-ANI-009 | All chapter code MUST be NativeAOT and trim compatible: generated catalog tables, no reflection, no runtime code generation (NFR-ARC-001). | P0 | M4 | C |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-ANI-001 | A team-created corpus (`corpus/animation/`) MUST contain, made in PowerPoint by the team: one file per preset and subtype of the P0 subset, every transition kind with every option value, every build kind (text, chart, SmartArt, OLE chart), triggers, bookmarks, sounds, after-animation actions and the current Microsoft 365 3D-model and ink effects (made in current PowerPoint), each with provenance. | P0 | M4 | M |
| TR-ANI-002 | Round-trip tests MUST load and save every corpus file and compare the timing and transition XML semantically (attribute order and namespace prefixes normalized) with zero differences (S36.03 harness). | P0 | M4 | R |
| TR-ANI-003 | Written timing and transitions MUST validate against the ECMA-376 Transitional schema plus the [MS-PPTX] extension schemas (S36.05 harness). | P0 | M4 | C |
| TR-ANI-004 | Decks generated with every P0 preset, every transition kind and every build kind MUST open in PowerPoint without repair on the Windows reference runner, with the animation pane listing the expected effects (manual check recorded per release). | P0 | M4 | M |
| TR-ANI-005 | Template tests MUST expand each catalog preset and compare the XML with the team-created source file (FR-ANI-282). | P0 | M4 | R |
| TR-ANI-006 | Engine unit tests MUST cover SMIL cases for each of FR-ANI-401..427 with hand-computed expected states, including accelerate and decelerate boundary values, auto-reverse with repeat, fill variants, restart variants, endSync variants and seek on click. | P0 | M4 | U |
| TR-ANI-007 | Golden state snapshots MUST record each P0 preset's target state at progress 0, 0.25, 0.5, 0.75 and 1 in a stable text form and fail on any difference. | P0 | M4 | U |
| TR-ANI-008 | Visual frame tests MUST compare frames of P0 presets and of every transition kind near *p* = 0.25, 0.5 and 0.75 with reference frames captured by the team from PowerPoint's video export of corpus files, with SSIM ≥ 0.90 for presets and Exact kinds and ≥ 0.75 for Approximate kinds, at the best moment within one frame of the video. An Approximate kind whose pieces turn in space or bend MAY have the limit 0.50, and a kind whose pieces PowerPoint chooses at random or whose form is not known MAY have none; the test MUST state the reason for each, and the user documentation MUST name the kinds that do not match. (A transition is one frame ahead in PowerPoint's video: its first frame shows 33 ms.) | P1 | M4 | V |
| TR-ANI-009 | Fuzz targets MUST cover the timing reader, the formula parser, the path parser and the filter parser with no crash, hang or limit violation in the nightly budget (S36.06 harness). | P0 | M4 | F |
| TR-ANI-010 | Every operation of section 12 MUST have tests for valid apply, each validation error, dry run and rollback (TR-AIX-002). | P0 | M4 | U |
| TR-ANI-011 | Every lint rule of section 12 MUST have positive and negative fixtures, and its suggested operations MUST clear or reduce the finding (TR-AIX-004). | P0 | M4 | U |
| TR-ANI-012 | Benchmarks MUST cover NFR-ANI-001..006 and run in the nightly performance suite. | P1 | M4 | B |
| TR-ANI-013 | A determinism test MUST evaluate and compose the corpus on every Tier 1 RID in CI and compare state hashes and display-list hashes. | P0 | M4 | U |
| TR-ANI-014 | Editing-invariant tests MUST cover shape deletion, slide cloning, cross-presentation import, shape ID repair, grouping and paragraph deletion against FR-ANI-250..256. | P0 | M4 | U |

Epic exit criteria: TR-ANI-001..005 and TR-ANI-009..011 pass; TR-ANI-006..008 pass for the P0 presets and all Exact transition kinds; every type in section 11 is mapped; the AI surface of section 12 is complete (FR-ARC-091).

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| `Animation.AnimationTimeLine`, `IAnimationTimeLine` | `SlideTiming` (main sequence, interactive sequences, text builds) | FR-ANI-001, FR-ANI-140, FR-ANI-152 | P0 | Also on layouts and masters |
| `Animation.Sequence`, `Animation.ISequence` | `AnimationSequence`, `MainSequence`, `InteractiveSequence` | FR-ANI-140..153 | P0 | Add, insert, remove, move, per-shape and per-paragraph queries |
| `Animation.SequenceCollection`, `Animation.ISequenceCollection` | `SlideTiming.InteractiveSequences`, `AddInteractiveSequence`, `AddBookmarkSequence`, `RemoveInteractiveSequence` | FR-ANI-152, FR-ANI-264 | P0 | |
| `Animation.Effect`, `Animation.IEffect` | `AnimationEffect` | FR-ANI-141..156 | P0 | Facade over the effect par |
| `Animation.EffectType` | `EffectType` enum resolved to `EffectPresetKey` through `EffectPresets` | FR-ANI-170..181 | P0 | 157 names incl. aliases `FloatUp`, `FloatDown` |
| `Animation.EffectSubtype` | `EffectSubtype` enum mapped per preset to `presetSubtype` | FR-ANI-172, FR-ANI-174 | P0 | |
| `Animation.EffectPresetClassType` | `EffectClass` | FR-ANI-020 | P0 | Entrance, Exit, Emphasis, MotionPath, OleVerb, MediaCall |
| `Animation.EffectTriggerType` | `EffectTrigger` | FR-ANI-141, FR-ANI-150 | P0 | OnClick, WithPrevious, AfterPrevious |
| `Animation.EffectRestartType` | `TimeNodeRestart` | FR-ANI-025, FR-ANI-410 | P0 | |
| `Animation.EffectFillType` | `TimeNodeFill` | FR-ANI-025, FR-ANI-409 | P0 | |
| `Animation.Timing`, `Animation.ITiming` | `EffectTiming` | FR-ANI-151, FR-ANI-270..273, SR-ANI-213..215 | P0 | Repeat until next click or end of slide via `EffectRepeat` |
| `Animation.Behavior`, `Animation.IBehavior` | `BehaviorNode` (common behavior data) | FR-ANI-060, SR-ANI-060 | P0 | |
| `Animation.BehaviorCollection`, `Animation.IBehaviorCollection` | `BehaviorList` (`AnimationEffect.Behaviors`) | FR-ANI-073, FR-ANI-155 | P0 | |
| `Animation.BehaviorFactory`, `Animation.IBehaviorFactory` | Typed `BehaviorList.Add…` methods | FR-ANI-073 | P0 | No factory object |
| `Animation.BehaviorProperty`, `Animation.IBehaviorProperty` | `AnimatedAttribute` | FR-ANI-061 | P0 | Well-known names plus custom |
| `Animation.BehaviorPropertyCollection`, `Animation.IBehaviorPropertyCollection` | `BehaviorNode.AttributeNames` | FR-ANI-060, SR-ANI-061 | P0 | |
| `Animation.BehaviorAccumulateType` | `BehaviorAccumulate` | FR-ANI-060, FR-ANI-416 | P1 | |
| `Animation.BehaviorAdditiveType` | `BehaviorAdditive` | FR-ANI-060, FR-ANI-416 | P1 | |
| `Animation.PropertyEffect`, `Animation.IPropertyEffect` | `AnimateBehavior` | FR-ANI-062, SR-ANI-062 | P0 | |
| `Animation.PropertyCalcModeType` | `AnimateCalcMode` | FR-ANI-062, FR-ANI-413 | P0 | |
| `Animation.PropertyValueType` | `AnimateValueType` | FR-ANI-062, FR-ANI-414 | P0 | |
| `Animation.Point`, `Animation.IPoint` | `AnimationKeyframe` | FR-ANI-063, SR-ANI-063 | P0 | Time, value, formula |
| `Animation.PointCollection`, `Animation.IPointCollection` | `AnimateBehavior.Keyframes` | FR-ANI-062, FR-ANI-063 | P0 | |
| `Animation.ColorEffect`, `Animation.IColorEffect` | `AnimateColorBehavior` | FR-ANI-065, SR-ANI-065 | P0 | |
| `Animation.ColorOffset`, `Animation.IColorOffset` | `RgbOffset`, `HslOffset` | FR-ANI-065 | P1 | |
| `Animation.ColorSpace` | `ColorAnimationSpace` | FR-ANI-065, FR-ANI-414 | P1 | |
| `Animation.ColorDirection` | `ColorAnimationDirection` | FR-ANI-065, FR-ANI-414 | P1 | |
| `Animation.CommandEffect`, `Animation.ICommandEffect` | `CommandBehavior` | FR-ANI-072, FR-ANI-420, FR-ANI-810 | P1 | Never executed |
| `Animation.CommandEffectType` | `CommandKind` | FR-ANI-072 | P1 | |
| `Animation.FilterEffect`, `Animation.IFilterEffect` | `AnimateEffectBehavior` with `FilterSpec` | FR-ANI-066, FR-ANI-067, FR-ANI-440 | P0 | |
| `Animation.FilterEffectRevealType` | `FilterTransition` | FR-ANI-066 | P0 | |
| `Animation.FilterEffectType` | `FilterKind` | FR-ANI-067, FR-ANI-441 | P0 | |
| `Animation.FilterEffectSubtype` | `FilterParameter` | FR-ANI-067, FR-ANI-440 | P0 | |
| `Animation.MotionEffect`, `Animation.IMotionEffect` | `AnimateMotionBehavior` | FR-ANI-068, FR-ANI-417, SR-ANI-067 | P0 | |
| `Animation.MotionPath`, `Animation.IMotionPath` | `MotionPath` | FR-ANI-230..234, FR-ANI-450..454 | P0 | |
| `Animation.MotionCmdPath`, `Animation.IMotionCmdPath` | `MotionPathSegment` | FR-ANI-230 | P0 | |
| `Animation.MotionCommandPathType` | `MotionPathCommand` | FR-ANI-230 | P0 | MoveTo, LineTo, CurveTo, Close, End |
| `Animation.MotionOriginType` | `MotionOrigin` | FR-ANI-068 | P1 | |
| `Animation.MotionPathEditMode` | `MotionPathEditMode` | FR-ANI-068, FR-ANI-451 | P1 | |
| `Animation.MotionPathPointsType` | `MotionPointType` | FR-ANI-232 | P1 | |
| `Animation.RotationEffect`, `Animation.IRotationEffect` | `AnimateRotationBehavior` | FR-ANI-069, FR-ANI-418 | P0 | `Angle` values |
| `Animation.ScaleEffect`, `Animation.IScaleEffect` | `AnimateScaleBehavior` | FR-ANI-070, FR-ANI-418 | P0 | `ScalePoint` of `Ratio` |
| `Animation.SetEffect`, `Animation.ISetEffect` | `SetBehavior` | FR-ANI-071 | P0 | |
| `Animation.TextAnimation`, `Animation.ITextAnimation` | `ShapeTextBuild` over `ParagraphBuild` | FR-ANI-190..196, SR-ANI-210 | P0 | Background effect via `AnimateBackground` |
| `Animation.TextAnimationCollection`, `Animation.ITextAnimationCollection` | `SlideTiming.TextBuilds` | FR-ANI-190 | P0 | Lookup by shape |
| `Animation.BuildType` | `ParagraphBuildKind` with `Level` | FR-ANI-121, FR-ANI-190 | P0 | AsOneObject, AllParagraphsAtOnce, ByLevel(1..5) |
| `Animation.AnimateTextType` | `TextIteration` (`IterationUnit`) | FR-ANI-046, FR-ANI-192 | P0 | All at once, by word, by letter |
| `Animation.AfterAnimationType` | `AfterAnimation` | FR-ANI-210, FR-ANI-211 | P1 | |
| `Animation.EffectChartMajorGroupingType` | `ChartBuildGrouping` | FR-ANI-145, SR-ANI-211 | P1 | By series, by category |
| `Animation.EffectChartMinorGroupingType` | `ChartElementGrouping` | FR-ANI-145, SR-ANI-211 | P1 | By element in series or category |
| `ISlideShowTransition`, `SlideShow.SlideShowTransition` | `SlideTransition` | FR-ANI-300..312, SR-ANI-140..201 | P0 | |
| `SlideShow.TransitionType` | `TransitionKind` | FR-ANI-301, SR-ANI-141..181 | P0 | 57 kinds |
| `SlideShow.TransitionSpeed` | `TransitionSpeed` | FR-ANI-304, FR-ANI-305 | P0 | |
| `SlideShow.TransitionSoundMode` | `TransitionSound` (`StartTransitionSound`, `StopPreviousSound`) | FR-ANI-307, SR-ANI-200 | P1 | |
| `SlideShow.TransitionValueBase`, `SlideShow.ITransitionValueBase` | `TransitionOptions` | FR-ANI-301, FR-ANI-302 | P0 | Abstract options record |
| `SlideShow.EmptyTransition`, `SlideShow.IEmptyTransition` | `NoTransitionOptions` | FR-ANI-302 | P0 | |
| `SlideShow.OptionalBlackTransition`, `SlideShow.IOptionalBlackTransition` | `ThroughBlackOptions` | SR-ANI-144 | P0 | |
| `SlideShow.OrientationTransition`, `SlideShow.IOrientationTransition` | `OrientationOptions` | SR-ANI-141, SR-ANI-162 | P0 | |
| `Orientation` | `TransitionOrientation` | SR-ANI-141 | P0 | Horizontal, Vertical |
| `SlideShow.EightDirectionTransition`, `SlideShow.IEightDirectionTransition` | `EightDirectionOptions` | SR-ANI-142 | P0 | |
| `SlideShow.TransitionEightDirectionType` | `EightDirection` | SR-ANI-142 | P0 | |
| `SlideShow.SideDirectionTransition`, `SlideShow.ISideDirectionTransition` | `SideDirectionOptions` | SR-ANI-143, SR-ANI-160 | P0 | |
| `SlideShow.TransitionSideDirectionType` | `SideDirection` | SR-ANI-143 | P0 | |
| `SlideShow.CornerDirectionTransition`, `SlideShow.ICornerDirectionTransition` | `CornerDirectionOptions` | SR-ANI-146 | P0 | |
| `SlideShow.TransitionCornerDirectionType` | `CornerDirection` | SR-ANI-146 | P0 | |
| `SlideShow.InOutTransition`, `SlideShow.IInOutTransition` | `InOutOptions` | SR-ANI-146, SR-ANI-164 | P0 | |
| `SlideShow.TransitionInOutDirectionType` | `InOutDirection` | SR-ANI-145, SR-ANI-146 | P0 | |
| `SlideShow.SplitTransition`, `SlideShow.ISplitTransition` | `SplitOptions` | SR-ANI-145 | P0 | |
| `SlideShow.WheelTransition`, `SlideShow.IWheelTransition` | `WheelOptions` | FR-ANI-303, SR-ANI-146, SR-ANI-165 | P0 | |
| `SlideShow.LeftRightDirectionTransition`, `SlideShow.ILeftRightDirectionTransition` | `LeftRightOptions` | SR-ANI-161 | P1 | |
| `SlideShow.TransitionLeftRightDirectionType` | `LeftRightDirection` | SR-ANI-161 | P1 | |
| `SlideShow.RevealTransition`, `SlideShow.IRevealTransition` | `RevealOptions` | SR-ANI-164 | P1 | |
| `SlideShow.RippleTransition`, `SlideShow.IRippleTransition` | `RippleOptions` | SR-ANI-162 | P1 | |
| `SlideShow.TransitionCornerAndCenterDirectionType` | `RippleOrigin` | SR-ANI-162 | P1 | |
| `SlideShow.GlitterTransition`, `SlideShow.IGlitterTransition` | `GlitterOptions` | SR-ANI-163 | P1 | |
| `SlideShow.TransitionPattern` | `GlitterPattern` | SR-ANI-163 | P1 | |
| `SlideShow.ShredTransition`, `SlideShow.IShredTransition` | `ShredOptions` | SR-ANI-163 | P1 | |
| `SlideShow.TransitionShredPattern` | `ShredPattern` | SR-ANI-163 | P1 | |
| `SlideShow.FlyThroughTransition`, `SlideShow.IFlyThroughTransition` | `FlyThroughOptions` | SR-ANI-164 | P1 | |
| `SlideShow.MorphTransition`, `SlideShow.IMorphTransition` | `MorphOptions` | FR-ANI-311, SR-ANI-181, FR-ANI-570..576 | P1 | Frames in section 6.11 |
| `SlideShow.TransitionMorphType` | `MorphGranularity` | SR-ANI-181 | P1 | ByObject, ByWord, ByCharacter |

PowerSharp additions without an inventoried counterpart: the raw timing tree (`ParallelTimeNode`, `SequenceTimeNode`, `ExclusiveTimeNode`, `CommonTimeNode`, conditions, `MediaTimeNode`, `BuildList`), `PresetTransitionOptions` for the p15 presets, the timeline evaluation engine and the transition frame algorithms, and the enhancements marked "Enhancement:" in sections 4, 6 and 12 (intents, reduced motion, explanations, step states, mirroring, step sheets, PSL2014).

## 12. AI surface

### 12.1 DeckView fields

| Detail level | Fields this chapter adds |
|---|---|
| `Outline` | Per slide: `transition` (kind name, omitted when none) and `effectCount` (main plus interactive) — proposed for chapter 38 (section 13) |
| `Content`, `Layout`, `Style` | None |
| `Full` | Per slide `animation`: `mainSequence` (list of effects) and `interactive` (list of `{ ref, trigger: { shape ref or media ref and bookmark }, effects }`); each effect `{ ref, target (shape, paragraph, chart or SmartArt node ref), preset (camelCase name), class, subtype (name), trigger, delayMs, durationMs, repeat, autoReverse, rewind, textBuild { unit, level, intervalPercent or intervalMs, reverse, animateBackground }, afterAnimation { kind, color }, sound { name, builtIn, stopPrevious }, custom (true when not a catalog preset or not matching its template) }`; per slide `transition`: `{ ref, kind, options (family fields), speed, durationMs, advanceOnClick, advanceAfterMs, sound { name, builtIn, loop, stopPrevious } }`; `timingCanonical` (false when the facade is read-only); per animated shape `appearsAtStep` and `hiddenAtStep` (click step indices, FR-ANI-905) |

`ToPromptText()` renders effects as one line each, for example `[slide:257/timing/main/effect:2] Fly In (bottom) on [slide:257/shape:4/text/para:1] after previous, delay 250 ms, 500 ms`.

### 12.2 Ref steps

Chapter 38's grammar needs these steps (section 13, change request for [38](38-ai-agent-interface.md)):

```
step       =/ "timing" / "main" / "interactive:" index / "effect:" index / "node:" id / "transition"
```

- `slide:257/transition` addresses a slide's transition (also `layout:…/transition`, `master:…/transition`).
- `slide:257/timing/main/effect:3` is the fourth effect of the main sequence; `slide:257/timing/interactive:0/effect:1` the second effect of the first interactive sequence. Effect steps are positional; operations that target them accept `expectPreset` and `expectTarget` guards (`PSA3802` on mismatch).
- `slide:257/timing/node:12` addresses a raw time node by its `p:cTn@id` (stable across edits until the node is deleted).

### 12.3 Operations

All operations follow chapter 38's envelope, validation pipeline and results. Times are integers in milliseconds.

| Operation | Parameters (type, range) | Validation and errors |
|---|---|---|
| `setAnimation` | `target` (ref: shape, paragraph, paragraph range `para:0..2` via range syntax, chart, chart series or point, SmartArt node); `effect` (preset name or alias, or `{ class, presetId, subtype }`); `class` (`entrance`, `exit`, `emphasis`, `path`; required when the name is ambiguous); `subtype` or `direction` (name valid for the preset); `trigger` (`onClick`, `withPrevious`, `afterPrevious`, `{ onShapeClick: ref }`, `{ onBookmark: { media: ref, name } }`; default `onClick`); `position` (index in the sequence, or `end`; default `end`); `delayMs` (0–86,400,000); `durationMs` (10–3,600,000); `repeat` (number 0.001–9,999, `untilNextClick`, `untilEndOfSlide`); `autoReverse`, `rewind` (bool); `textBuild` (`whole`, `allParagraphs`, `byLevel` 1–5); `textUnit` (`element`, `word`, `letter`) with `textIntervalPercent` (0–100) or `textIntervalMs`; `chartBuild` (`asOne`, `bySeries`, `byCategory`, `bySeriesElement`, `byCategoryElement`), `smartArtBuild` (`asOne`, `allAtOnce`, `oneByOne`, `levelOneByOne`, `levelAtOnce`), `reverse` (bool); `afterAnimation` (`none`, `dim` with `color`, `hideAfter`, `hideOnNextClick`); `sound` (`{ blob or builtInName, loop }` or `stopPrevious`); `color`, `amount` (0–10,000%), `angleDegrees` (−3,600–3,600) for presets that take them; `replace` (bool: remove the target's existing effects of the same class first) | Target exists and is animatable (`PSA2003`); preset known (`PSA2001`); subtype valid (`PSA2002`); ranges (`PSA3806`); trigger shape exists on the slide (`PSA2006`); bookmark exists on the media (`PSA2013`); text build or unit on a shape without text, or chart or SmartArt build on another kind (`PSA2003`); paragraph range in bounds (`PSA2004`); sound blob exists and is audio (`PSA2010`); timing tree editable (`PSA2012`). Result: created effect refs (one per paragraph, series or node for builds) |
| `removeAnimation` | `target` (effect ref, or shape or paragraph ref meaning all its effects); `expectPreset`, `expectTarget` guards | Effect or target exists (`PSA2005`); guard (`PSA3802`); editable (`PSA2012`). Result: deleted refs |
| `moveAnimation` | `effect` (ref); `toIndex` (0–count) or `before`/`after` (effect ref); `toSequence` (`main` or `interactive:n`, default unchanged); `trigger` (optional new trigger) | Refs exist (`PSA2005`); destination valid (`PSA2015`); editable (`PSA2012`). Result: new ref |
| `clearAnimations` | `slide` (ref); `scope` (`all`, `main`, `interactive`; default `all`) | Slide exists (`PSA3803`). Result: deleted refs |
| `setAnimationTiming` | `effect` (ref); any of `trigger`, `delayMs`, `durationMs`, `repeat`, `autoReverse`, `rewind`, `restart` (`always`, `whenNotActive`, `never`), `speedPercent` (1–1,000), `accelerate`, `decelerate` (0–1, sum ≤ 1) | Ranges (`PSA3806`, `PSA2007` for accelerate plus decelerate); editable (`PSA2012`) |
| `setTextBuild` | `effect` (ref of an effect on a text shape); `build` (`whole`, `allParagraphs`, `byLevel`); `level` (1–5); `unit`, `textIntervalPercent` or `textIntervalMs`; `reverse`; `animateBackground` | Shape has text (`PSA2003`); ranges (`PSA3806`). Result: created and deleted refs |
| `setMotionPath` | `effect` (ref of a path effect) or `target` (shape ref: creates a custom path effect with `trigger`); `path`: preset (`line`, `arc`, `turn`, `circle`, `square`, `triangle`, `loop`, … with `direction`) or `{ segments: [ { cmd: "M" or "L" or "C" or "Z", points: [ { x, y } ] } ] }` with coordinates as slide fractions in [−10, 10]; `editMode` (`relative`, `fixed`); `origin` (`parent`, `layout`); `reverse` (bool); `rotateDegrees` | Path syntax and limits (`PSA2011`); target exists (`PSA2005`, `PSA3803`) |
| `setEffectBehaviors` | `effect` (ref); `behaviors`: array of `{ kind: animate or color or effect or motion or rotation or scale or set or command, attributes: [names], from, to, by, keyframes: [ { time 0–1, value, formula } ], durationMs, delayMs, … }` mirroring section 3.5 | Attribute names non-empty; keyframes ordered (`PSA2014`); formulas and filters parse (`PSA2014`); command kinds valid. Marks the effect custom (AI1: raw behaviors are editable by agents) |
| `setTransition` | `slides` (list of slide refs, or `all`); `kind` (57 camelCase names); `options` (family fields: `orientation`, `direction`, `throughBlack`, `spokes` 1–32, `pattern`, `bounce`, `invertX`, `invertY`, `granularity`); `speed` (`slow`, `medium`, `fast`); `durationMs` (0–59,990); `advanceOnClick` (bool); `advanceAfterMs` (0–86,399,990 or null to clear); `sound` (`{ blob or builtInName, loop }`, `stopPrevious`, or `none`) | Kind known (`PSA2008`); options belong to the kind's family (`PSA2009`); ranges (`PSA3806`); sound valid (`PSA2010`). Result: changed transition refs |
| `removeTransition` | `slides` (list or `all`) | Slides exist (`PSA3803`) |
| `applyTransitionToAll` | `from` (slide ref) | Slide exists and has a transition (`PSA2016`) |
| `normalizeTiming` | `slide` (ref) | Slide exists (`PSA3803`). Result: `normalized` true or false and changed refs |
| `animateIntent` (Enhancement) | `intent` (one of the table below); `target` (ref; optional where the table names a default); `preset` (override of the default preset, valid for the intent's class); `durationMs` (10–3,600,000); `pacing` (`onClick` default, or `auto` with `gapMs` 0–60,000) | Intent known (`PSA2017`); target fits the intent (`PSA2003`); then the same validation as the expanded `setAnimation` operations. Result: created refs, `intentTableVersion` and `expansion`, the exact list of `setAnimation` operations applied (also returned by dry run), both in `data` of the operation result |

`setAnimation` and `setTransition` are the operation names chapter 38 lists; the others extend the Media-and-other and Slides groups.

Animation intents (Enhancement, FR-ANI-940, FR-ANI-941). Defaults below; `preset`, `durationMs` and `pacing` override them; `pacing: auto` turns each on-click step into after-previous with `gapMs`.

| Intent | Default target | Expansion |
|---|---|---|
| `revealBulletsOneByOne` | Body placeholder of the slide, else the target text shape | Entrance Fade 500 ms, text build by level 1, each first-level paragraph on click |
| `buildChartBySeries` | The only chart on the slide, else the target | Entrance Wipe from bottom for bar, column and area charts, Fade otherwise; chart build by series, each series on click, background with the first series |
| `buildChartByCategory` | As above | As above with chart build by category |
| `emphasizeShape` | Target (required) | Emphasis Pulse 500 ms on click |
| `introduceTitle` | Title placeholder of the slide | Entrance Float In (up) 600 ms, with previous, starting with the slide |
| `fadeEverythingIn` | Every visible shape of the slide in reading order | Entrance Fade 500 ms per shape as one object; the first with previous starting with the slide, the rest after previous with 100 ms delay |
| `sequenceSmartArtNodes` | The only SmartArt on the slide, else the target | Entrance Fade 500 ms with SmartArt build one by one, each node on click |
| `focusThenDim` | Body placeholder of the slide, else the target text shape | Entrance Fade 500 ms per first-level paragraph on click, with after-animation dim to theme `tx1` lightened 50% (`lumMod 50000`, `lumOff 50000`) |

| Code | Meaning |
|---|---|
| PSA2001 | Unknown effect preset name, alias or (class, preset ID) |
| PSA2002 | Subtype or direction not valid for the preset (expected list in `expected`) |
| PSA2003 | Target cannot take the effect or build (no text for a text build, not a chart for a chart build, not SmartArt for a SmartArt build, slide target for a shape-only effect) |
| PSA2004 | Paragraph or character range out of bounds |
| PSA2005 | Effect ref does not resolve (positional index out of range) |
| PSA2006 | Trigger shape not found on the slide, or is the target itself where PowerPoint forbids it |
| PSA2007 | Timing value inconsistent (accelerate plus decelerate above 1, zero speed) |
| PSA2008 | Unknown transition kind |
| PSA2009 | Transition option not valid for the kind's family |
| PSA2010 | Sound source missing, not audio, or built-in name without audio bytes |
| PSA2011 | Motion path invalid (syntax, empty, coordinates out of range, point limit) |
| PSA2012 | Timing tree not canonical; facade edits refused (hint: run `normalizeTiming` or use `setEffectBehaviors`) |
| PSA2013 | Bookmark trigger on a shape that is not media, or unknown bookmark |
| PSA2014 | Custom behavior invalid (attribute names, keyframe order, formula or filter syntax) |
| PSA2015 | Invalid move destination |
| PSA2016 | Source slide has no transition to apply |
| PSA2017 | Unknown animation intent (valid intents in `expected`). The operation schema enumerates the intents (FR-ANI-930), so a request with another name is already refused there with `PSA3805` |

### 12.4 Lint rules

| Rule | Severity | Package | Checks (defaults) | Suggested operations |
|---|---|---|---|---|
| PSL2001 | info | core | More than 15 effects on one slide | none (advisory) |
| PSL2002 | info | core | Slide's timed animation longer than 20 s, or more than 10 click steps | `setAnimationTiming` with shorter durations |
| PSL2003 | info | core | Deck uses more than 3 distinct transition kinds, or mixes transitions with slides that have none | `applyTransitionToAll` from the most common transition |
| PSL2004 | warning | core | Auto-advance (`AdvanceAfter`) shorter than reading time: words ÷ 3 words per second + 2 s (configurable) | `setTransition` with `advanceAfterMs` raised to the reading time |
| PSL2005 | error | core | Effect, trigger or build target does not resolve (dangling, PS2001) | `removeAnimation` on the effect |
| PSL2006 | error | rendering | Effect that flashes more than 3 times in any 1 s period (blink, flicker, flash presets and repeats with period below 333 ms) on a target larger than 25% of the slide area (WCAG 2.2 §2.3.1) | `setAnimationTiming` with longer duration or fewer repeats, or `removeAnimation` |
| PSL2007 | warning | core | Morph transition where `MorphMatcher` finds no matched pair with the previous slide, or the slide is the first | `setTransition` kind `fade` |
| PSL2008 | warning | core | A shape's exit effect comes before its entrance effect in sequence order, or an entrance effect targets a shape already visible from a previous entrance without an exit in between | `moveAnimation`; `removeAnimation` for a second entrance without a later exit |
| PSL2009 | info | core | Effect on a hidden shape or on a shape that is never visible during the slide | `removeAnimation` |
| PSL2010 | warning | core | Interactive trigger shape hidden or invisible at the time its sequence could start | `moveAnimation` to the main sequence with `trigger` `onClick`, or unhide the shape |
| PSL2011 | info | rendering | Motion path or animated scale moves a shape more than 10% outside the slide at any evaluated frame | `setMotionPath` with the path scaled into the slide |
| PSL2012 | info | core | Effect duration below 100 ms or above 10 s (excluding repeats) | `setAnimationTiming` with 500 ms |
| PSL2013 | info | core | Slide with timed auto-advance and indefinite repetitions (`untilEndOfSlide`) that never end, or looping sounds without stop (WCAG 2.2 §2.2.2) | `setAnimationTiming` with a finite repeat; `setTransition` with sound `none` for a looping sound |
| PSL2014 | info | core | Enhancement: entrance order of a slide's text shapes differs from their reading order (WCAG 2.2 §1.3.2) | `moveAnimation` to reading order |

### 12.5 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-ANI-900 | `Describe` at `Full` MUST emit the animation and transition fields of section 12.1 with a ref on every effect and transition, deterministically. | P0 | M4 | U |
| FR-ANI-901 | Effect fields MUST use catalog names and subtype names; effects not in the catalog MUST show `custom: true` with the raw class, preset ID and subtype. | P0 | M4 | U |
| FR-ANI-902 | Document text MUST NOT appear in animation fields except through target refs; sound names from files MUST go in `name` data fields (38 §5.4). | P0 | M4 | U |
| FR-ANI-903 | Token budgeting MUST drop animation details before text content and keep `effectCount` and `transition` when truncating (38 §5.3). | P1 | M4 | U |
| FR-ANI-904 | `ToPromptText()` MUST render one line per effect as in section 12.1. | P1 | M4 | U |
| FR-ANI-905 | Enhancement: `Describe` at `Full` MUST give each animated shape `appearsAtStep` and `hiddenAtStep`, derived in the core package from the sequence structure (no engine), so agents can reason about progressive disclosure without rendering. | P1 | M4 | U |
| FR-ANI-910 | `ElementRef` MUST parse, format and resolve the steps of section 12.2; until chapter 38's grammar lists them, the steps MUST be added to the parser's static step table in the core assembly (explicit composition, no module initializer or reflection, AP6). | P0 | M4 | U |
| FR-ANI-911 | Effect refs MUST resolve to `AnimationEffect`, node refs to `TimeNode` and transition refs to `SlideTransition`, with `RefError` naming the nearest existing ancestor otherwise. | P0 | M4 | U |
| FR-ANI-920 | `setAnimation` MUST implement section 12.3 through the typed facade (FR-ARC-090), creating one effect per paragraph, series, category, element or node when a build is requested. | P0 | M4 | U |
| FR-ANI-921 | `setAnimation` MUST resolve preset names case-insensitively against names and aliases and MUST report all candidates in `expected` when a name is ambiguous across classes. | P0 | M4 | U |
| FR-ANI-922 | `setAnimation` with `replace: true` MUST remove the target's effects of the same class before adding, in the same atomic batch. | P1 | M4 | U |
| FR-ANI-923 | `removeAnimation`, `moveAnimation` and `clearAnimations` MUST implement section 12.3 and report deleted and created refs. | P0 | M4 | U |
| FR-ANI-924 | `setAnimationTiming` and `setTextBuild` MUST implement section 12.3 using FR-ANI-151 and FR-ANI-190..195. | P0 | M4 | U |
| FR-ANI-925 | `setMotionPath` MUST implement section 12.3 with preset and custom paths. | P1 | M4 | U |
| FR-ANI-926 | `setEffectBehaviors` MUST implement section 12.3 so that every behavior property of the typed API is reachable by an operation (AI1). | P2 | M4 | U |
| FR-ANI-927 | `setTransition`, `removeTransition` and `applyTransitionToAll` MUST implement section 12.3 for every kind and option family. | P0 | M4 | U |
| FR-ANI-928 | A `normalizeTiming` operation (`slide` ref) MUST call `SlideTiming.Normalize()` and report whether it succeeded. | P2 | M4 | U |
| FR-ANI-929 | Every operation error MUST use the codes of section 12.3 with JSON Pointer, expected and found values and a hint (38 §6.3); `PSA2002` and `PSA2009` MUST list the valid values in `expected`. | P0 | M4 | U |
| FR-ANI-930 | Operation JSON schemas MUST enumerate preset names, subtype names, transition kinds and option families from the catalog at build time, so that schema validation rejects unknown names before semantic validation. | P0 | M4 | C |
| FR-ANI-940 | Enhancement: `animateIntent` and the typed `AnimationIntents.Apply(slide, intent, target, options)` MUST expand each intent of section 12.3 deterministically into `setAnimation` operations applied in one atomic batch, and MUST return the expansion, created refs and `intentTableVersion` (dry run returns the same expansion without changes). | P1 | M4 | U |
| FR-ANI-941 | Enhancement: the intent table MUST be versioned with the preset catalog; changing an intent's expansion MUST bump `intentTableVersion`, and every intent MUST have a golden expansion test. | P1 | M4 | U |
| FR-ANI-950 | The lint rules of section 12.4 MUST be implemented with configurable thresholds through `LintOptions`, the core rules without `PowerSharp.Rendering` and PSL2006 and PSL2011 with the timeline engine. | P0 | M4 | U |
| FR-ANI-951 | PSL2006 MUST compute flash frequency from the evaluated timeline (opacity, visibility and color changes above 10% luminance per WCAG's general flash definition) rather than from preset names alone. | P1 | M4 | U |
| FR-ANI-952 | Findings MUST carry `suggestedOps` as listed in section 12.4, and applying them MUST clear or reduce the finding (TR-ANI-011). | P0 | M4 | U |
| FR-ANI-953 | Vision renders MUST be able to render a slide at a given click step and offset (`VisionRenderOptions.AnimationPosition`), so that agents can check animation states visually. | P2 | M4 | V |
| FR-ANI-954 | Enhancement: PSL2014 MUST compare the main-sequence entrance order of text shapes with the reading order used by PSL3811 and suggest the `moveAnimation` operations that restore reading order. | P2 | M4 | U |
| FR-ANI-955 | Enhancement: `RenderStepSheet(slide, options)` MUST render the settled state of every click step (FR-ANI-589) as one contact sheet with step labels and a mark map per cell, within the vision pixel budget ([38](38-ai-agent-interface.md) §8). | P2 | M4 | V |

## 13. Open questions

1. **Prism variants.** Cube, Box, Rotate and Orbit are assumed to be `p14:prism` with (`isContent`, `isInverted`) = (false, false), (false, true), (true, false), (true, true). Proposed default: use this mapping and confirm by inspecting files the team creates in PowerPoint (task in E20). Decides: E20. Resolved (T20.02.08, 2026-12-22): confirmed.
2. **Repeat count units.** `repeatCount` is assumed to be in thousandths of a repetition and to sit on the effect node. Proposed default: as assumed; confirm on team files. Decides: E20.
3. **Default transition durations by speed.** Slow 1.0 s, medium 0.75 s, fast 0.5 s are assumed for kinds without `p14:dur`. Proposed default: as assumed, with a per-kind override table if PowerPoint uses kind-specific defaults. Decides: E20. Resolved (T20.02.08, 2026-12-22): confirmed, the same for every kind.
4. **Transition inheritance.** Whether PowerPoint applies a layout's or master's `p:transition` to slides without one. Proposed default: resolve slide → layout → master in `GetEffective()` (FR-ANI-308) and change it if observation disagrees. Decides: E20. Resolved (T20.02.08, 2026-12-22): confirmed.
5. **Media bookmark markup.** The exact [MS-PPTX] representation of bookmark triggers. Proposed default: model as in FR-ANI-045 and confirm the markup from team files and [MS-PPTX] before writing it. Decides: E20 with E15. Resolved (T20.01.01, 2026-12-22): the markup is in FR-ANI-045.
6. **Master and layout animations at show time.** Whether layout and master timing trees play on slides (FR-ANI-427, P3). Proposed default: preserve only, do not evaluate, until observation shows PowerPoint plays them. Decides: E20.
7. **Chapter 38 changes.** Adopt the ref steps of section 12.2, list `removeAnimation`, `moveAnimation`, `clearAnimations`, `setAnimationTiming`, `setTextBuild`, `setMotionPath`, `setEffectBehaviors`, `normalizeTiming`, `removeTransition` and `applyTransitionToAll` in the operation groups, and add `transition` and `effectCount` to the `Outline` level. Proposed default: adopt all three. Decides: owner of chapter 38 (API review). Tracked as D-048. Resolved (lead, 2026-11-07): the steps are in [38](38-ai-agent-interface.md) §4.1 (FR-AIX-210), and the operations stay in this chapter's §12, which joins the catalog of [38] §6.6.
8. **Morph name matching.** Whether `!!` names match case-insensitively and whether `a16:creationId` takes precedence over names. Proposed default: FR-ANI-570 order. Decides: E20 after observation.
9. **Fidelity bar for p14 and p15 transitions.** Approximations (FR-ANI-540..562) are P2 at M6 with SSIM ≥ 0.75 against reference frames. Proposed default: keep P2; raise individual kinds to P1 when users ask. Decides: owner. Tracked as D-049.
10. **Counsel review of preset templates.** PowerSharp is MIT-licensed. Preset templates are factual descriptions of timing structures observed in team-created files. Proposed default: counsel confirms before 1.0 (with FR-GEN-006) that shipping them under MIT is acceptable. Decides: owner with counsel. Tracked as D-050.
11. **Intent vocabulary.** Whether more intents (for example `revealTableRowByRow`, `wipeTimelineLeftToRight`) join the eight of section 12.3 in 1.0, and whether chapter 38's `DeckOutline` slides may carry an intent. Proposed default: the eight intents now, additions through API review, outline support proposed to chapter 38. Decides: E38 API review.
12. **3D-model effect approximations.** RR-ANI-016 shows a static poster for Turntable, Swing and Jump & Turn. Proposed default: keep static until a glTF renderer exists ([15](15-media-ole-ink-zoom.md)); then animate the model. Decides: owner. Tracked as D-051.
13. **Iteration with acceleration.** Whether letters and words with acceleration or repetition each have a pass of their own, as SMIL says for each part. Proposed default: they do. Decides: E20 with reference frames of PowerPoint's video export (TR-ANI-008).
14. **Triggers that are not simulated.** `SimulatedTrigger` knows clicks on shapes and media bookmarks. Double clicks, mouse-over, `onPrev` and a condition on an event outside a container that has a time of its own are read and written, but no input of the engine sets them off. Proposed default: keep it so until a player asks for them. Decides: E30 with E20.
15. **A click for what comes after the last effect.** Whether the after effect of the last effect (dim, hide on next click) takes a click of its own before the slide goes on. Two cases of a video that PowerPoint exported without clicks show the dim halfway between the end of the last effect and the end of the slide, which looks like a step of its own; in a slide show it was not checked. Proposed default: it makes no step (FR-ANI-211), so the engine shows it only when another click follows. Decides: E20 with a look at a slide show.
16. **Time of reading and writing a timing.** The allocation budgets of NFR-ANI-001 and NFR-ANI-002 are met (1.4 MB of 1.5 MB, and under 52 KB of 512 KB), and `TimingBudgetSmokeTests` holds them. A timing is kept as the text of the file with an index of its elements; the nodes are made from it, and a save writes that text with only the changed elements replaced. A timing that this cannot serve is merged into a tree as before. On a computer of class R3 without other load, reading takes 2.86 to 3.02 ms (budget 3 ms) and writing 2.02 to 2.06 ms (budget 2 ms), measured on 2026-12-24. Proposed default: measure on R1 before more work. Decides: E20 with E35.












