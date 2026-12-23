# Animation error codes PSA2001 to PSA2017

The errors of the [animation and transition operations](../operations/animation.md) (spec 20 section 12.3). They reject the operation and change nothing; xpected, ound and hint of the error have the values. Every code is in the embedded catalog (codes.json, generated from ng/diagnostics/registry.json and listed in [the code reference](../../reference/codes.md)).

## PSA2001

- Name: `UnknownEffectPresetNameAlias`
- Meaning: Unknown effect preset name, alias or (class, preset ID).
- Severity: error
- Raised by: the animation and transition operations
- Example: `"effect":"flyin sideways"`; `expected` has the nearest names of the catalog.

Remediation: Use a name from `expected` or from `docs/animation/preset-coverage.md`, or give the class and the number of the preset.

## PSA2002

- Name: `SubtypeOrDirectionNotValid`
- Meaning: Subtype or direction not valid for the preset (expected list in expected).
- Severity: error
- Raised by: the animation and transition operations
- Example: `"effect":"wipe","direction":"center"`; `expected` is up, down, left and right.

Remediation: Use a direction from `expected`, or leave it out to get the usual one of the effect.

## PSA2003

- Name: `TargetCannotTakeEffectOrBuild`
- Meaning: Target cannot take the effect or build (no text for a text build, not a chart for a chart build, not SmartArt for a SmartArt build, slide target for a shape-only effect).
- Severity: error
- Raised by: the animation and transition operations
- Example: A build by paragraph for a picture.

Remediation: Leave the build out, or choose a target that has what the build goes through: text, a chart or a SmartArt graphic.

## PSA2004

- Name: `ParagraphOrCharacterRangeOut`
- Meaning: Paragraph or character range out of bounds.
- Severity: error
- Raised by: the animation and transition operations
- Example: `"paragraphs":[4,6]` for a text with three paragraphs.

Remediation: Count paragraphs and characters from 0, and stay within the counts that `found` and the view of the shape give.

## PSA2005

- Name: `EffectRefDoesNotResolve`
- Meaning: Effect ref does not resolve (positional index out of range).
- Severity: error
- Raised by: the animation and transition operations
- Example: `slide:256/timing/main/effect:7` when the main sequence has five effects.

Remediation: Read the view of the slide again: the numbers of effects change when effects are added, moved or removed. Then use a ref from it.

## PSA2006

- Name: `TriggerShapeNotFoundOnSlide`
- Meaning: Trigger shape not found on the slide, or is the target itself where PowerPoint forbids it.
- Severity: error
- Raised by: the animation and transition operations
- Example: `"trigger":{"onShapeClick":"slide:256/shape:99"}`, and the slide has no such shape.

Remediation: Use the ref of a shape on the same slide as the effect.

## PSA2007

- Name: `TimingValueInconsistent`
- Meaning: Timing value inconsistent (accelerate plus decelerate above 1, zero speed).
- Severity: error
- Raised by: the animation and transition operations
- Example: `"accelerate":0.7,"decelerate":0.6`.

Remediation: Keep the sum of accelerate and decelerate at 1 or less, and use a speed other than 0.

## PSA2008

- Name: `UnknownTransitionKind`
- Meaning: Unknown transition kind.
- Severity: error
- Raised by: the animation and transition operations
- Example: `"kind":"swoosh"`.

Remediation: Use a kind from `expected`; `docs/animation/transitions.md` lists all of them with their options.

## PSA2009

- Name: `TransitionOptionNotValidForKind`
- Meaning: Transition option not valid for the kind's family.
- Severity: error
- Raised by: the animation and transition operations
- Example: `"kind":"push","orientation":"vertical"`: a push has a direction and no orientation.

Remediation: Use the options that `expected` lists for the kind, or leave the options out.

## PSA2010

- Name: `SoundSourceMissingNotAudio`
- Meaning: Sound source missing, not audio, or built-in name without audio bytes.
- Severity: error
- Raised by: the animation and transition operations
- Example: `"sound":{"name":"applause"}` without the audio.

Remediation: Give the bytes of the audio as WAV. PowerSharp has no sounds of its own, so the name of a built-in sound is not enough.

## PSA2011

- Name: `MotionPathInvalid`
- Meaning: Motion path invalid (syntax, empty, coordinates out of range, point limit).
- Severity: error
- Raised by: the animation and transition operations
- Example: A path whose first segment is `L`.

Remediation: Start the path with M, give L one point, C three and Z none, and use coordinates that are parts of the slide. Stay below the point limit.

## PSA2012

- Name: `TimingTreeNotCanonical`
- Meaning: Timing tree not canonical; facade edits refused (hint: run normalizeTiming or use setEffectBehaviors).
- Severity: error
- Raised by: the animation and transition operations
- Example: `setAnimation` on a slide whose timing another program wrote.

Remediation: Run `normalizeTiming` first, or change the behaviors of the effect with `setEffectBehaviors`.

## PSA2013

- Name: `BookmarkTriggerOnShape`
- Meaning: Bookmark trigger on a shape that is not media, or unknown bookmark.
- Severity: error
- Raised by: the animation and transition operations
- Example: `"trigger":{"onBookmark":{"media":"slide:256/shape:4","name":"Intro"}}`, and the shape 4 is a picture.

Remediation: Use a media shape and the name of one of its bookmarks, which its view lists.

## PSA2014

- Name: `CustomBehaviorInvalid`
- Meaning: Custom behavior invalid (attribute names, keyframe order, formula or filter syntax).
- Severity: error
- Raised by: the animation and transition operations
- Example: A keyframe at 0.5 before one at 0.2.

Remediation: Put the keyframes in the order of their times, and use the attributes, formulas and filters that `expected` lists.

## PSA2015

- Name: `InvalidMoveDestination`
- Meaning: Invalid move destination.
- Severity: error
- Raised by: the animation and transition operations
- Example: An effect is moved in front of itself, or behind an effect of another slide.

Remediation: Use the ref of another effect of the same slide as the destination, or a position from 0 to the number of effects.

## PSA2016

- Name: `SourceSlideHasNoTransition`
- Meaning: Source slide has no transition to apply.
- Severity: error
- Raised by: the animation and transition operations
- Example: `applyTransitionToAll` from a slide without a transition.

Remediation: Set a transition on the source slide first, or name another slide as the source.

## PSA2017

- Name: `UnknownAnimationIntent`
- Meaning: Unknown animation intent (valid intents in expected).
- Severity: error
- Raised by: the animation and transition operations
- Example: `"intent":"sparkle"`.

Remediation: Use an intent from `expected`, or name the effect itself.
