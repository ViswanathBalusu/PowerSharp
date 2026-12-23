# Animation diagnostic codes PS2001 to PS2019

The diagnostics of animations and transitions (spec 20 section 8.1). Each is reported through the diagnostics of the load, save, edit or rendering that met it. None of them loses content of the file. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PS2001

- Name: `TargetNamesShapeIDThatDoes`
- Meaning: A target names a shape ID that does not exist on the slide, layout or master; node kept.
- Severity: warning
- Raised by: reading a file
- Example: An effect targets `spid="7"` and the slide has no shape with the ID 7.

Remediation: Nothing is lost: the effect is kept and has no result. Remove it with `AnimationEffect.Remove`, or give it another target with `Retarget`. Lint rule PSL2005 lists such effects.

## PS2002

- Name: `DuplicateTimeNodeIDs`
- Meaning: Duplicate time node IDs; later duplicates renumbered and conditions referencing them rebound in document order.
- Severity: warning
- Raised by: reading a file
- Example: Two `p:cTn` elements have `id="5"`.

Remediation: Nothing to do: the later node has a new ID in the model, and it is written when the timing is changed. Have the producer of the file give each time node its own ID.

## PS2003

- Name: `InvalidAttributeValue`
- Meaning: Invalid attribute value (time, percentage, enum token); attribute dropped from the model and kept as preserved raw text.
- Severity: warning
- Raised by: reading a file
- Example: `<p:cTn dur="fast"/>`: the duration is absent in the model.

Remediation: Correct the value in the source file, or set the property in the model, which replaces the kept text.

## PS2004

- Name: `EffectPreset`
- Meaning: Effect preset (class, ID) not in the catalog; effect kept as custom.
- Severity: info
- Raised by: reading a file
- Example: `presetClass="entr" presetID="9999"`.

Remediation: Nothing to do: the effect plays from its behaviors. To make it an effect of the gallery, replace it with `AnimationEffect.ChangeEffect`.

## PS2005

- Name: `MotionPathOrPointTypesCannot`
- Meaning: Motion path or point types cannot be parsed or exceed limits; raw text kept, behavior not evaluated.
- Severity: warning
- Raised by: reading a file
- Example: `<p:animMotion path="M 0 0 X 1 1"/>`: `X` is no path command.

Remediation: Correct the path, or set `AnimateMotionBehavior.Path` to one made with `MotionPath.Parse`. If the path has too many points, raise the limit in `ResourceLimits` or use fewer points.

## PS2006

- Name: `FormulaCannotBeParsedOrEvaluates`
- Meaning: Formula cannot be parsed, or evaluates with a domain error; raw text kept.
- Severity: warning
- Raised by: reading a file
- Example: `<p:tav fmla="#ppt_x+sqrt(-1)"/>` has no value at any time.

Remediation: Correct the formula of the keyframe. The text is kept in the file; the engine uses the value of the shape in its place.

## PS2007

- Name: `TransitionChildUnknown`
- Meaning: Transition child unknown; preserved as Unknown.
- Severity: info
- Raised by: reading a file
- Example: A `p:transition` has a child from a namespace that no known version of PowerPoint uses.

Remediation: Nothing to do: the transition is written back as it was read, and pictures show a fade. Set another kind if the slide must look the same everywhere.

## PS2008

- Name: `TimingTreeExceedsLimitOfSection`
- Meaning: Timing tree exceeds a limit of section 8.2; the whole p:timing kept as preserved content and the model's Timing is read-only.
- Severity: error
- Raised by: reading a file
- Example: A timing with more time nodes than the limit allows.

Remediation: The slide is saved with its timing unchanged. Raise the limits of timing trees in `ResourceLimits` if the source is trusted and the timing must be read or edited.

## PS2009

- Name: `BuildEntryWithoutReferencingEffect`
- Meaning: Build entry without a referencing effect, or effect group ID without a build entry where one is expected.
- Severity: info
- Raised by: reading a file
- Example: A `p:bldP` with `grpId="3"` and no effect with that group.

Remediation: Nothing to do. PowerPoint ignores such an entry; `SlideTiming.Normalize` rebuilds the build list.

## PS2010

- Name: `TimingTreeIsNotCanonical`
- Meaning: Timing tree is not canonical (section 6.2); facade read-only until Normalize().
- Severity: info
- Raised by: reading a file
- Example: An effect stands directly below the main sequence, without the two levels between.

Remediation: Call `SlideTiming.Normalize` before editing effects; `GetCanonicalReport` says what is different. The tree can be read, played and edited through `SlideTiming.Root` without that.

## PS2011

- Name: `ConditionReferencesMissingTimeNode`
- Meaning: Condition references a missing time node.
- Severity: warning
- Raised by: reading a file
- Example: `<p:tn val="99"/>` in a start condition, and no node has the ID 99.

Remediation: The condition never becomes true. Remove it from the condition list, or let it refer to a node that exists.

## PS2012

- Name: `SoundOrMediaRelationshipMissing`
- Meaning: Sound or media relationship missing or not audio; target kept, not evaluated.
- Severity: warning
- Raised by: reading a file
- Example: `<p:sndTgt r:embed="rId9"/>`, and the slide has no relationship `rId9`.

Remediation: Set the sound of the effect or of the transition again from an audio file, or remove the sound.

## PS2013

- Name: `AlternateContentWithNoSupportedChoice`
- Meaning: Alternate content with no supported choice and no fallback.
- Severity: warning
- Raised by: reading a file
- Example: `mc:AlternateContent` with one choice that requires an unknown namespace, and no `mc:Fallback`.

Remediation: Nothing is lost: the first branch is read, and the block is written back as it was. Have the producer add an `mc:Fallback` for programs that do not know the namespace.

## PS2014

- Name: `UnsupportedTmFilterOrEvtFilterIgnored`
- Meaning: Unsupported tmFilter or evtFilter ignored by the engine.
- Severity: info
- Raised by: the timeline engine, when frames are made
- Example: `<p:cTn tmFilter="abc"/>`.

Remediation: The effect plays without the filter, and the attribute is kept. Write a time filter as pairs of numbers, such as `0,0; .5,1; 1,1`.

## PS2015

- Name: `StaleMcAlternateContentAroundEditedP`
- Meaning: Stale mc:AlternateContent around an edited p:timing dropped on write.
- Severity: info
- Raised by: writing a changed timing
- Example: A timing with a choice for PowerPoint 2010 and a fallback is read, and an effect is changed.

Remediation: Nothing to do. The changed timing is written with a new block where it needs one; the old fallback would show the old effects.

## PS2016

- Name: `BehaviorSkippedByEngine`
- Meaning: Behavior skipped by the engine (unsupported attribute, filter or target).
- Severity: info
- Raised by: the timeline engine, when frames are made
- Example: `<p:animEffect filter="spiral(in)"/>`: there is no filter with this name.

Remediation: The behavior is kept in the file and has no result in pictures and videos. Use a filter or an attribute that the timeline engine knows; `docs/animation/timeline-engine.md` lists them.

## PS2017

- Name: `AccelDecelAbove100OnRead`
- Meaning: Accel + decel above 100% on read; both scaled down proportionally.
- Severity: warning
- Raised by: reading a file
- Example: `<p:cTn accel="80000" decel="60000"/>` is read as about 57% and 43%.

Remediation: Set `Accelerate` and `Decelerate` so that their sum is not above 100%.

## PS2018

- Name: `ThreeDModelOrInkEffect`
- Meaning: 3D-model or ink effect, or Morph between 3D models, rendered as a 2D approximation or static state.
- Severity: info
- Raised by: the renderer, when frames are made
- Example: The turntable effect of a 3D model in a video.

Remediation: Nothing to do for the file, which keeps the effect. To show the turning in a picture or video, put a video of the model on the slide.

## PS2019

- Name: `AnimationEffectsRemoved`
- Meaning: {count} animation effects were removed, because what they animated is gone.
- Severity: info
- Raised by: editing: a shape, a paragraph or a slide part is removed
- Example: A shape with two effects is removed from the slide.

Remediation: Nothing to do. To keep the effects, give them another target with `Retarget` before the shape is removed.
