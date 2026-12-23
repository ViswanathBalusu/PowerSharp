# Animation lint rules PSL2001 to PSL2014

The lint rules about animations and transitions (spec 20 section 12.4). A finding has the ref of the effect, shape or slide and, where one helps, operations to apply. Every code is in the code registry ([the code reference](../../reference/codes.md)).

## PSL2001

- Name: `MoreThan15EffectsOnOne`
- Meaning: More than 15 effects on one slide.
- Severity: info
- Raised by: lint
- Example: A slide with sixteen boxes that fly in one by one.

Remediation: Animate the boxes as one group or by build steps, or spread the content over more slides. This is advice; the deck works as it is.

## PSL2002

- Name: `SlideSTimedAnimationLonger`
- Meaning: Slide's timed animation longer than 20 s, or more than 10 click steps.
- Severity: info
- Raised by: lint
- Example: Twelve bullets, each on its own click.

Remediation: Use setAnimationTiming with shorter durations, or let several effects start together, so that the slide needs fewer clicks.

## PSL2003

- Name: `DeckUsesMoreThan3Distinct`
- Meaning: Deck uses more than 3 distinct transition kinds, or mixes transitions with slides that have none.
- Severity: info
- Raised by: lint
- Example: A deck with fade, push, cube and vortex.

Remediation: Use applyTransitionToAll from the slide with the most common transition.

## PSL2004

- Name: `AutoAdvance`
- Meaning: Auto-advance (AdvanceAfter) shorter than reading time: words ÷ 3 words per second + 2 s (configurable).
- Severity: warning
- Raised by: lint
- Example: A slide with 90 words that advances after five seconds.

Remediation: Use setTransition with advanceAfterMs raised to the reading time that the finding gives.

## PSL2005

- Name: `EffectTriggerOrBuildTargetDoes`
- Meaning: Effect, trigger or build target does not resolve (dangling, PS2001).
- Severity: error
- Raised by: lint
- Example: An effect of a shape that another program has deleted.

Remediation: Use removeAnimation on the effect; nothing shows it, because its shape is gone.

## PSL2006

- Name: `EffectThatFlashesMoreThan3`
- Meaning: Effect that flashes more than 3 times in any 1 s period (blink, flicker, flash presets and repeats with period below 333 ms) on a target larger than 25% of the slide area (WCAG 2.2 §2.3.1).
- Severity: error
- Raised by: lint
- Example: A blink that repeats every 200 ms on a picture that fills the slide.

Remediation: Use setAnimationTiming with a longer duration or fewer repeats, or removeAnimation. Fast flashing can cause seizures.

## PSL2007

- Name: `MorphTransitionWhereMorphMatcherFinds`
- Meaning: Morph transition where MorphMatcher finds no matched pair with the previous slide, or the slide is the first.
- Severity: warning
- Raised by: lint
- Example: Morph on a slide that shares no shape, text or name with the slide before.

Remediation: Use setTransition with the kind fade, or give the shapes that belong together the same name with two exclamation marks in front.

## PSL2008

- Name: `ShapeSExitEffectComesBefore`
- Meaning: A shape's exit effect comes before its entrance effect in sequence order, or an entrance effect targets a shape already visible from a previous entrance without an exit in between.
- Severity: warning
- Raised by: lint
- Example: A shape flies out in the second step and fades in in the fourth, and nothing hid it before.

Remediation: Use moveAnimation to put the entrance in front of the exit, or remove the second entrance.

## PSL2009

- Name: `EffectOnHiddenShape`
- Meaning: Effect on a hidden shape or on a shape that is never visible during the slide.
- Severity: info
- Raised by: lint
- Example: An entrance effect of a shape with `hidden="1"`.

Remediation: Use removeAnimation, or show the shape if it was hidden by mistake.

## PSL2010

- Name: `InteractiveTriggerShapeHiddenOrInvisible`
- Meaning: Interactive trigger shape hidden or invisible at the time its sequence could start.
- Severity: warning
- Raised by: lint
- Example: A click on a button starts an effect, and the button is hidden at that time.

Remediation: Use setAnimation with the trigger onClick, or show the shape that is to be clicked.

## PSL2011

- Name: `MotionPathOrAnimatedScaleMoves`
- Meaning: Motion path or animated scale moves a shape more than 10% outside the slide at any evaluated frame.
- Severity: info
- Raised by: lint
- Example: A motion path that ends at 1.4 slide widths.

Remediation: Use setMotionPath with the path scaled into the slide, unless the shape is meant to leave it.

## PSL2012

- Name: `EffectDurationBelow100Ms`
- Meaning: Effect duration below 100 ms or above 10 s (excluding repeats).
- Severity: info
- Raised by: lint
- Example: A fade of 20 ms.

Remediation: Use setAnimationTiming with about 500 ms, which people can follow and need not wait for.

## PSL2013

- Name: `SlideWithTimedAutoAdvance`
- Meaning: Slide with timed auto-advance and indefinite repetitions (untilEndOfSlide) that never end, or looping sounds without stop (WCAG 2.2 §2.2.2).
- Severity: info
- Raised by: lint
- Example: A spinner repeats until the end of the slide, and the slide advances after ten seconds.

Remediation: Use setAnimationTiming with a finite repeat, or let the presenter advance the slide.

## PSL2014

- Name: `Enhancement2`
- Meaning: Enhancement: entrance order of a slide's text shapes differs from their reading order (WCAG 2.2 §1.3.2).
- Severity: info
- Raised by: lint
- Example: The title fades in after the text below it.

Remediation: Use moveAnimation to bring the effects into the reading order, or change the reading order if that is what is wrong.
