# E20 — Animation, timing and transitions

- Status: todo
- Milestones: M4, M6
- Priority: P1
- Spec: [20-animation-transitions.md](../spec/20-animation-transitions.md)
- Depends on: E07, E09, E11, E12, E15, E16, E17, E18, E21, E24, E38
- Goal: Slide timing trees and transitions, including current Microsoft 365 content, are modelled, read and written losslessly, editable through an effect-level API with a team-authored preset library, evaluated by a deterministic SMIL-style engine that produces animated states and transition frames for export, and fully reachable by agents through DeckView fields, operations (including intents) and lint, with enhancements beyond parity such as reduced motion and explainable evaluation.

## Scope

The raw timing tree of slides, layouts and masters (time containers, common time node attributes, conditions, iteration, behaviors, media nodes, targets, build lists) and its PPTX mapping; the effect facade (main and interactive sequences, triggers, timing, text, chart and SmartArt builds, after-animation actions, sounds, motion paths, formulas); the preset catalog with templates the team authors from files it creates in PowerPoint; slide transitions for all 57 kinds with their alternate-content fallbacks; editing invariants across the model; the timeline evaluation engine, frame enumeration and transition frame algorithms in `PowerSharp.Rendering`; the rendering contribution of animated states; the AI surface; the current Microsoft 365 3D-model and ink effects with their rendering fallback; the enhancements marked "Enhancement:" in chapter 20 (animation intents, reduced motion, explanations, step states, direction mirroring used by chapter 40's RTL mirroring, step sheets, reading-order lint); and the tests, benchmarks and documentation for all of it.

PPT and ODP animation mappings belong to E22 and E23, media objects and their playback settings to E15, animated GIF, HTML5 and frame-player encoders to E30, and the shared agent engine (refs, envelope, lint engine, vision renders) to E38.

## Exit criteria

1. Every file in `corpus/animation/` round-trips with zero semantic XML differences in `p:timing` and `p:transition` (TR-ANI-002), and written XML validates against the ECMA-376 and [MS-PPTX] schemas (TR-ANI-003).
2. Decks generated with every P0 preset, every transition kind and every build kind open in PowerPoint without repair and list the expected effects (TR-ANI-004).
3. Every catalog template matches its team-created source file (TR-ANI-005), and all 157 effect type names and 52 subtype names resolve (FR-ANI-171, FR-ANI-172).
4. The engine passes the SMIL unit suite and golden state snapshots for the P0 presets (TR-ANI-006, TR-ANI-007), and every one of the 57 transition kinds produces frames, Exact kinds meeting SSIM 0.90 against reference frames (TR-ANI-008).
5. All operations and lint rules of chapter 20 section 12 exist with the tests required by TR-ANI-010 and TR-ANI-011.
6. Benchmarks for NFR-ANI-001..006 run nightly and meet their budgets on the reference machine.
7. 3D-model and ink effects from team files made in current PowerPoint round-trip losslessly and render with the fallback of RR-ANI-016; every P1 enhancement row of chapter 20 is implemented.

## Stories

### S20.01 — Timing tree model and PPTX mapping

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.04, S20.05, S20.06, S20.07, S20.08, S20.09
- Spec: FR-ANI-001..009, FR-ANI-020..031, FR-ANI-040..047, FR-ANI-060..074, FR-ANI-090..097, FR-ANI-110..113, FR-ANI-120..126, SR-ANI-001..005, SR-ANI-010..019, SR-ANI-040..050, SR-ANI-060..070, SR-ANI-090..094, SR-ANI-110..111, SR-ANI-120..125
- Story: As a document-generation developer, I want the complete timing tree (time containers, common time node attributes, conditions and triggers, every behavior kind, media nodes, build lists and iteration) modelled and mapped to PPTX, so that any animation PowerPoint writes survives load, edit and save and can be inspected in code.
- Acceptance criteria:
  1. This integration story is done when S20.04 to S20.09 are done and the end-to-end checks below pass; other epics depend on it as the single entry point for the timing tree.
  2. Every timing element and attribute listed in chapter 20 section 5 is read into the model and written back unchanged.
  3. A timing tree built only through the model API saves to XML that validates and opens in PowerPoint.

#### T20.01.01 — End-to-end timing round-trip over the corpus

- Status: done
- Estimate: M
- Depends on: none
- Spec: SR-ANI-001..005, SR-ANI-010..019, SR-ANI-060..070, TR-ANI-002
- Files: tests/PowerSharp.Conformance/Animation/TimingRoundTripTests.cs, corpus/animation/manifest.json
- Done when: Every corpus file with a `p:timing` loads, saves and compares equal to the source after semantic XML normalization (attribute order, namespace prefixes); the test lists per file which element kinds it exercised, and the union covers every element of chapter 20 sections 5.1 to 5.6.
- Tests: tests/PowerSharp.Conformance/Animation/TimingRoundTripTests.cs asserts zero differences per file and full element coverage of the union.

#### T20.01.02 — Model-built timing saves valid PowerPoint markup

- Status: done
- Estimate: S
- Depends on: T20.01.01
- Spec: FR-ANI-003, FR-ANI-073, SR-ANI-018, TR-ANI-003
- Files: tests/PowerSharp.Integration.Tests/Animation/BuiltTimingTests.cs
- Done when: A test builds a timing tree with one node of every container, behavior and media kind, every condition kind, an iterate and one build entry of each kind through the model API only, saves it, validates the part against the Transitional schema and reloads it to an equal model.
- Tests: tests/PowerSharp.Integration.Tests/Animation/BuiltTimingTests.cs asserts schema validity and model equality after reload.

#### T20.01.03 — Unknown timing content survives editing

- Status: done
- Estimate: S
- Depends on: T20.01.01
- Spec: FR-ANI-009, SR-ANI-216
- Files: tests/PowerSharp.Conformance/Animation/TimingPreservationTests.cs, corpus/animation/synthetic/unknown-timing-content.pptx
- Done when: A synthetic file with unknown elements and attributes at every anchor of the timing tree (inside `p:cTn`, `p:cBhvr`, behaviors, targets, build entries, `p:extLst`) keeps them byte-identical after load, an unrelated edit to another effect, and save.
- Tests: tests/PowerSharp.Conformance/Animation/TimingPreservationTests.cs compares preserved fragments before and after.

#### T20.01.04 — Timing model API review

- Status: done
- Estimate: S
- Depends on: T20.01.02
- Spec: IR-ANI-001..008, FR-ARC-091
- Files: src/PowerSharp/PublicAPI.Unshipped.txt, docs/api/reviews/E20-timing-model.md
- Done when: The public timing model surface is recorded in the API baseline, reviewed against API1–API12 and IR-ANI-001..008, and review findings are fixed or filed as tasks.
- Tests: Build with PublicApiAnalyzers passes; review record committed.

### S20.02 — Transitions model and PPTX mapping

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S07.01, S21.01, S21.02, S21.04, S06.03, S15.02
- Spec: FR-ANI-300..312, SR-ANI-140..148, SR-ANI-160..166, SR-ANI-180..181, SR-ANI-190..195, SR-ANI-200..201, FR-ANI-590..591
- Story: As a document-generation developer, I want every slide transition kind (ECMA, PowerPoint 2010, 2013 presets and Morph) with its options, speed, duration, advance settings and sounds modelled and mapped to PPTX with correct alternate-content fallbacks, so that decks keep and gain transitions that every PowerPoint version can play.
- Acceptance criteria:
  1. All 57 kinds with every option value round-trip, and kinds unknown to PowerSharp are preserved.
  2. New p14, p15 and p159 transitions are written inside `mc:AlternateContent` with an ECMA fallback that PowerPoint 2007 and LibreOffice accept.
  3. The prism-variant mapping, default durations and inheritance behaviour are confirmed on team-created files and the spec updated.

#### T20.02.01 — Transition model types and option families

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-300..304, FR-ANI-306, FR-ANI-307, FR-ANI-310..312
- Files: src/PowerSharp/Transitions/SlideTransition.cs, src/PowerSharp/Transitions/TransitionKind.cs, src/PowerSharp/Transitions/TransitionOptions.cs, src/PowerSharp/Transitions/TransitionSound.cs, src/PowerSharp/Transitions/TransitionEnums.cs
- Done when: `SlideTransition`, the 57-kind `TransitionKind` with `Unknown`, the options records of chapter 20 §3.7 and the sound records exist; `Set(kind, options)` rejects options of another family with `ArgumentException`; `Set(kind)` applies family defaults; spokes outside 1–32 and durations outside range throw; mutations bump the version.
- Tests: tests/PowerSharp.Tests/Transitions/SlideTransitionModelTests.cs covers family validation for every kind, defaults, ranges and version increments.

#### T20.02.02 — ECMA transition read and write

- Status: done
- Estimate: M
- Depends on: T20.02.01
- Spec: SR-ANI-140..148
- Files: src/PowerSharp/Formats/Pptx/Animation/TransitionReader.cs, src/PowerSharp/Formats/Pptx/Animation/TransitionWriter.cs
- Done when: `p:transition` attributes `spd`, `advClick`, `advTm` and the 21 ECMA children with every attribute and default map both ways; a transition without a child maps to `None`; `None` without declared attributes is not written; element position in slide, layout and master parts follows the schema.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/EcmaTransitionMappingTests.cs with one XML fixture per kind and option value, asserting model values and byte-equal re-emission.

#### T20.02.03 — PowerPoint 2010 transition read and write

- Status: done
- Estimate: M
- Depends on: T20.02.02
- Spec: SR-ANI-160..166
- Files: src/PowerSharp/Formats/Pptx/Animation/TransitionReader.P14.cs, src/PowerSharp/Formats/Pptx/Animation/TransitionWriter.P14.cs
- Done when: The 19 `p14` transition elements with their attributes and defaults map both ways, including the four prism kinds by `isContent` and `isInverted`, and `p14:dur` maps to `Duration`.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/P14TransitionMappingTests.cs with fixtures per element and option value.

#### T20.02.04 — Preset (p15) and Morph (p159) transitions

- Status: done
- Estimate: S
- Depends on: T20.02.02
- Spec: SR-ANI-180, SR-ANI-181, FR-ANI-311
- Files: src/PowerSharp/Formats/Pptx/Animation/TransitionReader.P15.cs, src/PowerSharp/Formats/Pptx/Animation/TransitionWriter.P15.cs
- Done when: `p15:prstTrans` with the 12 preset names and `invX`/`invY`, and `p159:morph` with its three options, map both ways; unknown `prst` values are kept as `Unknown` and re-emitted.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/P15MorphTransitionMappingTests.cs.

#### T20.02.05 — Alternate content choice and fallback

- Status: done
- Estimate: M
- Depends on: T20.02.03, T20.02.04
- Spec: SR-ANI-190..195, FR-ANI-590, FR-ANI-591
- Files: src/PowerSharp/Formats/Pptx/Animation/TransitionAlternateContent.cs, src/PowerSharp/Transitions/TransitionFallbacks.cs
- Done when: Reading picks the first supported choice or the fallback; unchanged transitions re-emit the original alternate content verbatim; changed non-ECMA or duration-bearing transitions emit one choice with exactly the needed `Requires` prefixes and a fallback from `TransitionFallbacks` with speed, advance and sound kept; unsupported alternate content is preserved with PS2013.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TransitionAlternateContentTests.cs covers each branch, namespace placement and the PS2013 case.

#### T20.02.06 — Transition sounds

- Status: done
- Estimate: S
- Depends on: T20.02.02
- Spec: SR-ANI-200, SR-ANI-201, FR-ANI-307
- Files: src/PowerSharp/Formats/Pptx/Animation/TransitionSoundMapping.cs
- Done when: `p:sndAc` with `p:stSnd` (loop, embedded audio, name, built-in flag) and `p:endSnd` map both ways; audio parts are stored in the blob store, deduplicated by hash and written with deterministic relationship IDs and detected content types.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TransitionSoundMappingTests.cs asserts mapping, deduplication of two slides sharing one sound, and relationship determinism.

#### T20.02.07 — Effective transition and apply to all

- Status: done
- Estimate: S
- Depends on: T20.02.01
- Spec: FR-ANI-305, FR-ANI-308, FR-ANI-309
- Files: src/PowerSharp/Transitions/EffectiveTransition.cs, src/PowerSharp/Transitions/TransitionExtensions.cs
- Done when: `GetEffective()` resolves slide, layout and master levels with source reporting and computes duration from speed when `Duration` is absent; `Presentation.ApplyTransitionToAll(source)` copies every setting to all slides.
- Tests: tests/PowerSharp.Tests/Transitions/EffectiveTransitionTests.cs covers each source level, speed defaults and apply-to-all.

#### T20.02.08 — Confirm transition assumptions on team-created files

- Status: done
- Estimate: S
- Depends on: T20.02.05
- Spec: FR-ANI-305, FR-ANI-308, SR-ANI-160, SR-ANI-180, FR-ANI-590
- Files: corpus/animation/transitions/*.pptx, corpus/animation/transitions/README.md, docs/spec/20-animation-transitions.md
- Done when: The team creates in PowerPoint one deck per transition kind (including Cube, Box, Rotate, Orbit, every speed and a custom duration) and one with layout and master transitions; the observed prism attributes, speed durations, default `prst`, fallback kinds and inheritance behaviour are recorded in the corpus README with provenance, and chapter 20 open questions 1, 3 and 4 are closed or updated.
- Tests: tests/PowerSharp.Conformance/Animation/TransitionObservationTests.cs asserts that the reader's interpretation of each team file matches the recorded observation.

### S20.03 — Timeline evaluation engine

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.16, S20.17, S20.18, S20.19, S20.20
- Spec: FR-ANI-400..427, FR-ANI-500..530, FR-ANI-580..586
- Story: As an export developer, I want a deterministic SMIL-style engine that turns a slide's timing tree into per-frame target states with click stepping, easing, repeat, auto-reverse, fill and nested containers, and transition frames as functions of progress for every transition kind, so that animated exports and previews show what PowerPoint plays.
- Acceptance criteria:
  1. This integration story is done when S20.16 to S20.20 are done and the end-to-end checks below pass; E30 and other consumers depend on it.
  2. Golden states for the P0 presets match at every click step.
  3. Every one of the 57 transition kinds yields frames with a fidelity level reported.

#### T20.03.01 — End-to-end preset states at click steps

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-422, FR-ANI-423, TR-ANI-007
- Files: tests/PowerSharp.Tests/Animation/Timeline/EndToEndStateTests.cs, tests/PowerSharp.Tests/Animation/Timeline/Golden/*.state.txt
- Done when: For each P0 corpus deck the engine evaluates every click step at offsets 0, 25%, 50%, 75% and 100% of the step duration, and the serialized states equal the reviewed golden files.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/EndToEndStateTests.cs compares states with golden files.

#### T20.03.02 — Every transition kind produces frames

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-500, FR-ANI-504, FR-ANI-581
- Files: tests/PowerSharp.Rendering.Tests/Animation/AllTransitionKindsTests.cs
- Done when: For each of the 57 kinds and each option value, `Compose` at p = 0, 0.5 and 1 returns a balanced display list equal to the outgoing page at 0 and the incoming page at 1, and `GetFidelity` returns the documented level.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AllTransitionKindsTests.cs.

#### T20.03.03 — Engine API review

- Status: done
- Estimate: S
- Depends on: T20.03.01
- Spec: IR-ANI-001, IR-ANI-006, NFR-ANI-008
- Files: src/PowerSharp/PublicAPI.Unshipped.txt, docs/api/reviews/E20-timeline-engine.md
- Done when: `SlideTimeline`, `SlideAnimationState`, `FrameEnumerationOptions`, `TransitionComposer` and related types are baselined and reviewed; immutability and thread-safety are documented on each type.
- Tests: Build with PublicApiAnalyzers passes; review record committed.

#### T20.03.04 — Engine conformance notes

- Status: done
- Estimate: S
- Depends on: T20.03.01
- Spec: FR-ANI-408, FR-ANI-409, FR-ANI-416, FR-ANI-425
- Files: docs/animation/timeline-engine.md
- Done when: The document states which SMIL 3.0 features the engine implements, every deliberate simplification (text scaling with `zoomContents`, unevaluated attributes, approximated transitions) and the diagnostics callers see.
- Tests: Manual review by the E20 owner.

### S20.04 — Time nodes, containers, conditions and iteration model

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S01.04, S01.05, S04.01, S07.01
- Spec: FR-ANI-001..009, FR-ANI-020..031, FR-ANI-040..047, IR-ANI-001..006
- Story: As a model implementer, I want typed time nodes, containers, common time node properties, conditions and iteration, so that every timing structure PowerPoint writes has a faithful in-memory form.
- Acceptance criteria:
  1. Every `p:cTn` attribute has a typed, nullable property with the units of chapter 20 §3.2.
  2. IDs are preserved, allocated without reuse and indexed for lookup.
  3. Invalid values (accelerate plus decelerate above 1, zero speed, out-of-order keyframes) are rejected with clear exceptions.

#### T20.04.01 — Time value types

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-021, FR-ANI-022, FR-ANI-804
- Files: src/PowerSharp/Animation/TimeValue.cs, src/PowerSharp/Animation/RepeatCount.cs, src/PowerSharp/Animation/KeyTime.cs
- Done when: `TimeValue` (milliseconds or indefinite), `RepeatCount` (fractional count or indefinite, thousandths conversion) and `KeyTime` (fraction or indefinite) exist as readonly record structs with parse and format helpers for the file forms; values above the limits of chapter 20 §8.2 are rejected.
- Tests: tests/PowerSharp.Tests/Animation/TimeValueTests.cs covers parsing, formatting, indefinite, thousandths conversion, limits and equality.

#### T20.04.02 — Time node hierarchy and child lists

- Status: done
- Estimate: M
- Depends on: T20.04.01
- Spec: FR-ANI-003, FR-ANI-004, FR-ANI-005, FR-ANI-007, IR-ANI-002, IR-ANI-004
- Files: src/PowerSharp/Animation/TimeNode.cs, src/PowerSharp/Animation/ParallelTimeNode.cs, src/PowerSharp/Animation/SequenceTimeNode.cs, src/PowerSharp/Animation/ExclusiveTimeNode.cs, src/PowerSharp/Animation/TimeNodeList.cs
- Done when: `TimeNode` and the three container classes exist on `ModelNode`; `TimeNodeList` implements `IReadOnlyList<TimeNode>` with `Add`, `Insert`, `Remove`, `Move` and the one-parent rule; sequence properties `Concurrent`, `PreviousAction`, `NextAction` exist; adding children to non-containers throws.
- Tests: tests/PowerSharp.Tests/Animation/TimeNodeTreeTests.cs covers attach, detach, move, double-attach failure and child rejection on leaf nodes.

#### T20.04.03 — Common time node properties

- Status: done
- Estimate: M
- Depends on: T20.04.02
- Spec: FR-ANI-020, FR-ANI-023..029, FR-ANI-031, IR-ANI-005
- Files: src/PowerSharp/Animation/CommonTimeNode.cs, src/PowerSharp/Animation/TimingEnums.cs
- Done when: Every property of chapter 20 §3.4 exists with its enum (each with `Unknown` keeping the raw token); speed zero and accelerate plus decelerate above 1 throw; setting a property to its default keeps it declared and null removes it.
- Tests: tests/PowerSharp.Tests/Animation/CommonTimeNodeTests.cs covers each property, validation messages and declared-versus-null behaviour.

#### T20.04.04 — Time node IDs and lookup

- Status: done
- Estimate: S
- Depends on: T20.04.02
- Spec: FR-ANI-006, FR-ANI-008
- Files: src/PowerSharp/Animation/TimeNodeIdAllocator.cs, src/PowerSharp/Animation/SlideTiming.Index.cs
- Done when: File IDs are reserved on load; new IDs start above the maximum in use and are never reused within the presentation lifetime; `FindNode(id)` uses an index rebuilt lazily after tree mutations.
- Tests: tests/PowerSharp.Tests/Animation/TimeNodeIdTests.cs covers reservation, no reuse after delete, determinism and lookup after mutation.

#### T20.04.05 — Conditions and condition lists

- Status: done
- Estimate: S
- Depends on: T20.04.03
- Spec: FR-ANI-040..045
- Files: src/PowerSharp/Animation/TimeCondition.cs, src/PowerSharp/Animation/ConditionTarget.cs, src/PowerSharp/Animation/ConditionList.cs
- Done when: `TimeCondition` with the trigger events of `ST_TLTriggerEvent`, `OnMediaBookmark` and `Unknown`, delay and the three target kinds exists; start, end, previous and next condition lists and `EndSync` are attached to nodes; a dangling time node reference resolves to a failure result and is reported with PS2011.
- Tests: tests/PowerSharp.Tests/Animation/TimeConditionTests.cs covers each event, target kind and dangling reference.

#### T20.04.06 — Iteration and effective defaults

- Status: done
- Estimate: S
- Depends on: T20.04.03
- Spec: FR-ANI-030, FR-ANI-046, FR-ANI-047
- Files: src/PowerSharp/Animation/TextIteration.cs, src/PowerSharp/Animation/EffectiveTimeNode.cs
- Done when: `TextIteration` enforces exactly one interval; `CommonTimeNode.GetEffective()` applies the defaults table of chapter 20 §6.1 and reports per property whether it was declared.
- Tests: tests/PowerSharp.Tests/Animation/EffectiveTimeNodeTests.cs covers every default and the iteration constructor checks.

#### T20.04.07 — SlideTiming root and part accessors

- Status: done
- Estimate: S
- Depends on: T20.04.04
- Spec: FR-ANI-001, FR-ANI-002, FR-ANI-009
- Files: src/PowerSharp/Animation/SlideTiming.cs, src/PowerSharp/Slides/Slide.Timing.cs, src/PowerSharp/Slides/SlideLayout.Timing.cs, src/PowerSharp/Slides/SlideMaster.Timing.cs
- Done when: `Timing` and `GetOrCreateTiming()` exist on slides, layouts and masters; a created timing has a `tmRoot` root; preserved-content anchors exist on every timing node type.
- Tests: tests/PowerSharp.Tests/Animation/SlideTimingTests.cs covers creation, root rules and preserved-content anchors.

### S20.05 — Behavior nodes model

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.04, S04.03
- Spec: FR-ANI-060..074, FR-ANI-440
- Story: As a model implementer, I want every behavior kind with its common behavior data, attribute vocabulary, values and keyframes, so that animations that change position, color, filters, rotation, scale and properties are represented exactly.
- Acceptance criteria:
  1. The eight behavior kinds expose every attribute and child of chapter 20 §5.4.
  2. Well-known attribute names are available as static members and custom names are kept.
  3. Filter strings parse into kind and parameter and format back unchanged.

#### T20.05.01 — Common behavior data and attribute vocabulary

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-060, FR-ANI-061
- Files: src/PowerSharp/Animation/BehaviorNode.cs, src/PowerSharp/Animation/AnimatedAttribute.cs, src/PowerSharp/Animation/AttributeNameList.cs, src/PowerSharp/Animation/BehaviorEnums.cs
- Done when: `BehaviorNode` carries additive, accumulate, transform type, raw from/to/by, runtime context, override, target and attribute names; `AnimatedAttribute` has a static member for every name of chapter 20 §3.10 and accepts custom names.
- Tests: tests/PowerSharp.Tests/Animation/AnimatedAttributeTests.cs covers every well-known name, ordinal comparison and custom names.

#### T20.05.02 — Animate behavior, keyframes and variants

- Status: done
- Estimate: M
- Depends on: T20.05.01
- Spec: FR-ANI-062, FR-ANI-063, FR-ANI-064
- Files: src/PowerSharp/Animation/AnimateBehavior.cs, src/PowerSharp/Animation/AnimationKeyframe.cs, src/PowerSharp/Animation/KeyframeList.cs, src/PowerSharp/Animation/AnimVariant.cs
- Done when: `AnimateBehavior` exposes values, calc mode, value type and keyframes; `KeyframeList` rejects out-of-order insertions; `AnimVariant` records cover bool, int, float, string and color.
- Tests: tests/PowerSharp.Tests/Animation/AnimateBehaviorTests.cs covers keyframe ordering and each variant kind.

#### T20.05.03 — Color, rotation, scale and set behaviors

- Status: done
- Estimate: S
- Depends on: T20.05.02
- Spec: FR-ANI-065, FR-ANI-069, FR-ANI-070, FR-ANI-071
- Files: src/PowerSharp/Animation/AnimateColorBehavior.cs, src/PowerSharp/Animation/ColorOffset.cs, src/PowerSharp/Animation/AnimateRotationBehavior.cs, src/PowerSharp/Animation/AnimateScaleBehavior.cs, src/PowerSharp/Animation/ScalePoint.cs, src/PowerSharp/Animation/SetBehavior.cs
- Done when: The four behaviors exist with `ColorSpec`, `Angle` and `Ratio` typed members, RGB and HSL offsets, multi-turn angles and negative scales.
- Tests: tests/PowerSharp.Tests/Animation/ColorRotationScaleSetTests.cs.

#### T20.05.04 — Effect behavior and filter parser

- Status: done
- Estimate: S
- Depends on: T20.05.01
- Spec: FR-ANI-066, FR-ANI-067, FR-ANI-440
- Files: src/PowerSharp/Animation/AnimateEffectBehavior.cs, src/PowerSharp/Animation/FilterSpec.cs, src/PowerSharp/Animation/FilterKind.cs
- Done when: `AnimateEffectBehavior` exists; `FilterSpec.Parse` implements the grammar of chapter 20 §6.7 case-insensitively, keeps raw text, formats unchanged specs back to the raw text, and marks unknown names or parameters unsupported.
- Tests: tests/PowerSharp.Tests/Animation/FilterSpecTests.cs covers every name, every parameter, spokes, multi-item strings and malformed input.

#### T20.05.05 — Motion and command behaviors

- Status: done
- Estimate: S
- Depends on: T20.05.01
- Spec: FR-ANI-068, FR-ANI-072
- Files: src/PowerSharp/Animation/AnimateMotionBehavior.cs, src/PowerSharp/Animation/SlidePoint.cs, src/PowerSharp/Animation/CommandBehavior.cs, src/PowerSharp/Animation/MediaCommand.cs
- Done when: `AnimateMotionBehavior` exposes origin, path, edit mode, rotation, point types and points; `CommandBehavior` exposes kind and command; `MediaCommand.TryParse` recognizes play, pause, stop, togglePause, resume and `playFrom(seconds)`, and verb commands carry the verb index.
- Tests: tests/PowerSharp.Tests/Animation/MotionCommandBehaviorTests.cs.

#### T20.05.06 — Behavior list creation methods and target inheritance

- Status: done
- Estimate: S
- Depends on: T20.05.03, T20.05.04, T20.05.05
- Spec: FR-ANI-073, FR-ANI-074
- Files: src/PowerSharp/Animation/BehaviorList.cs
- Done when: `AddAnimate`, `AddColor`, `AddEffect`, `AddMotion`, `AddRotation`, `AddScale`, `AddSet` and `AddCommand` create nodes with fresh IDs and the effect's target; `GetEffectiveTarget()` walks to the nearest ancestor effect target.
- Tests: tests/PowerSharp.Tests/Animation/BehaviorListTests.cs covers each method and target inheritance.

### S20.06 — Targets, media nodes and build lists model

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.04, S09.01, S11.01, S01.07, S16.01, S18.01, S15.01
- Spec: FR-ANI-090..097, FR-ANI-110..113, FR-ANI-120..126
- Story: As a model implementer, I want animation targets, media nodes and build entries that resolve to shapes, paragraphs, chart elements, SmartArt nodes and audio, so that effects can be followed to what they animate.
- Acceptance criteria:
  1. Every `p:tgtEl` form and sub-target resolves or reports why it does not.
  2. Build entries stay consistent with the effects that use them.
  3. Sound targets never load audio bytes unless asked.

#### T20.06.01 — Target records

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-090, FR-ANI-091
- Files: src/PowerSharp/Animation/AnimationTarget.cs, src/PowerSharp/Animation/ShapeSubTarget.cs
- Done when: The target and sub-target records of chapter 20 §3.5 exist with value equality and validation (ranges with start ≤ end, non-negative indices).
- Tests: tests/PowerSharp.Tests/Animation/AnimationTargetTests.cs.

#### T20.06.02 — Shape and text target resolution

- Status: done
- Estimate: M
- Depends on: T20.06.01
- Spec: FR-ANI-092, FR-ANI-093
- Files: src/PowerSharp/Animation/TargetResolver.cs, src/PowerSharp/Animation/TargetResolution.cs
- Done when: `Resolve(owner)` finds shapes by `cNvPr@id` in the owning slide, layout or master (including group members) and paragraph and character ranges in their text body; failures name the missing piece.
- Tests: tests/PowerSharp.Tests/Animation/TargetResolverTests.cs covers nested groups, ranges, out-of-range indices and missing shapes.

#### T20.06.03 — Chart, SmartArt and OLE chart targets

- Status: done
- Estimate: S
- Depends on: T20.06.02
- Spec: FR-ANI-094, FR-ANI-095, FR-ANI-097
- Files: src/PowerSharp/Animation/TargetResolver.Graphics.cs
- Done when: Chart element targets resolve series and category indices against the chart model, diagram targets resolve data-model IDs to SmartArt nodes, OLE chart element targets keep kind and level; "not applicable" indices are handled.
- Tests: tests/PowerSharp.Tests/Animation/GraphicTargetResolverTests.cs with a two-series chart and a three-node SmartArt.

#### T20.06.04 — Sound targets

- Status: done
- Estimate: S
- Depends on: T20.06.01
- Spec: FR-ANI-096, FR-ANI-811
- Files: src/PowerSharp/Animation/SoundTarget.cs
- Done when: Sound targets hold a blob reference, name and built-in flag; reading their properties never reads audio bytes; external sound relationships are flagged and not fetched.
- Tests: tests/PowerSharp.Tests/Animation/SoundTargetTests.cs uses blob-store read counters to assert no payload reads.

#### T20.06.05 — Media time nodes

- Status: done
- Estimate: S
- Depends on: T20.06.02
- Spec: FR-ANI-110..113
- Files: src/PowerSharp/Animation/MediaTimeNode.cs, src/PowerSharp/Animation/MediaPlaybackTiming.cs
- Done when: Audio and video media nodes expose narration, full-screen, volume, mute, slide count, show-when-stopped and target, and resolve their target to a media frame; the default `IMediaTimingService` reads and writes the playback of media frames through them (FR-ANI-113).
- Tests: tests/PowerSharp.Tests/Animation/MediaTimeNodeTests.cs, tests/PowerSharp.Tests/Animation/MediaPlaybackTimingTests.cs.

#### T20.06.06 — Build list entries

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-120..124
- Files: src/PowerSharp/Animation/BuildList.cs, src/PowerSharp/Animation/BuildEntry.cs, src/PowerSharp/Animation/ParagraphBuild.cs, src/PowerSharp/Animation/GraphicBuild.cs, src/PowerSharp/Animation/OleChartBuild.cs, src/PowerSharp/Animation/LegacyDiagramBuild.cs
- Done when: All build entry kinds with every attribute and the paragraph templates exist; lookup by shape and group ID works.
- Tests: tests/PowerSharp.Tests/Animation/BuildListTests.cs.

#### T20.06.07 — Build list consistency and group IDs

- Status: done
- Estimate: S
- Depends on: T20.06.06
- Spec: FR-ANI-125, FR-ANI-126
- Files: src/PowerSharp/Animation/BuildListMaintenance.cs
- Done when: Helpers create or reuse the entry for (shape, group) and remove entries whose last effect is removed; new group IDs are the smallest unused for the shape.
- Tests: tests/PowerSharp.Tests/Animation/BuildListMaintenanceTests.cs.

### S20.07 — Motion path and formula grammars

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.04, S04.02
- Spec: FR-ANI-230..236, FR-ANI-430..433, FR-ANI-450..454
- Story: As a model and engine implementer, I want parsed motion paths and animation formulas with exact round-trip formatting, so that paths and formulas can be edited and evaluated without losing what the file says.
- Acceptance criteria:
  1. Every path and formula in the corpus parses and formats back to its original text.
  2. Formula evaluation is deterministic and bounded.
  3. Paths can be built, transformed and measured in code.

#### T20.07.01 — Motion path model, parser and formatter

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-230, FR-ANI-231, FR-ANI-450
- Files: src/PowerSharp/Animation/MotionPath.cs, src/PowerSharp/Animation/MotionPathSegment.cs, src/PowerSharp/Animation/MotionPathParser.cs
- Done when: The grammar of chapter 20 §6.8 parses with implicit repeated commands, relative commands and comma or space separators; unchanged paths format to their raw text, built paths to the canonical form; the point limit raises PS2005.
- Tests: tests/PowerSharp.Tests/Animation/MotionPathParserTests.cs with corpus paths, edge cases and malformed strings.

#### T20.07.02 — Point types and path builders

- Status: done
- Estimate: S
- Depends on: T20.07.01
- Spec: FR-ANI-232, FR-ANI-234
- Files: src/PowerSharp/Animation/MotionPointType.cs, src/PowerSharp/Animation/MotionPathBuilder.cs
- Done when: `PointTypes` letters map to `MotionPointType` and are validated against the point count; builders for lines, arcs, circles, polygons and Bézier curves and `Reverse`, `Transform` and `Bounds` exist.
- Tests: tests/PowerSharp.Tests/Animation/MotionPathBuilderTests.cs.

#### T20.07.03 — Motion path geometry

- Status: done
- Estimate: S
- Depends on: T20.07.01
- Spec: FR-ANI-451..454
- Files: src/PowerSharp/Animation/MotionPathGeometry.cs
- Done when: Flattening at 0.0001 slide fractions, arc-length tables, position at a length fraction, rotation about a center and preset scaling to a target are available as pure functions.
- Tests: tests/PowerSharp.Tests/Animation/MotionPathGeometryTests.cs checks lengths of known shapes and positions along them.

#### T20.07.04 — Formula parser

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-235, FR-ANI-236, FR-ANI-430
- Files: src/PowerSharp/Animation/Formulas/AnimationFormula.cs, src/PowerSharp/Animation/Formulas/FormulaLexer.cs, src/PowerSharp/Animation/Formulas/FormulaParser.cs, src/PowerSharp/Animation/Formulas/FormulaNode.cs
- Done when: The grammar of chapter 20 §6.6 parses into an immutable syntax tree with correct precedence and associativity; raw text is kept and re-emitted; errors report position with PS2006.
- Tests: tests/PowerSharp.Tests/Animation/FormulaParserTests.cs with precedence cases, every function and variable, corpus formulas and malformed input.

#### T20.07.05 — Formula evaluator

- Status: done
- Estimate: S
- Depends on: T20.07.04
- Spec: FR-ANI-431, FR-ANI-432, FR-ANI-433, FR-ANI-421, FR-ANI-801
- Files: src/PowerSharp/Animation/Formulas/FormulaEvaluator.cs, src/PowerSharp/Animation/Formulas/SeededRandom.cs
- Done when: Compiled formulas evaluate without allocation with variable bindings, radians trigonometry, domain errors evaluating to 0 once-reported, seeded `rand`, and a depth limit of 256.
- Tests: tests/PowerSharp.Tests/Animation/FormulaEvaluatorTests.cs covers values, domain errors, determinism of `rand` and the depth limit.

### S20.08 — Timing PPTX read mapping

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.05, S20.06, S20.07, S21.01, S21.03, S21.04, S06.03, S05.02
- Spec: SR-ANI-001..005, SR-ANI-010..019, SR-ANI-040..050, SR-ANI-060..070, SR-ANI-090..094, SR-ANI-110..111, SR-ANI-120..124, FR-ANI-800, FR-ANI-804, FR-ANI-805, FR-ANI-812
- Story: As a content-processing developer, I want slide, layout and master timing read into the model with repairs and limits, so that animations of any deck can be inspected safely.
- Acceptance criteria:
  1. Every element and attribute of chapter 20 sections 5.1 to 5.6 is read.
  2. Malformed or oversized timing never fails the load; it is repaired or kept read-only with a diagnostic.
  3. Unknown content is captured as preserved payloads.

#### T20.08.01 — Timing part reader skeleton

- Status: done
- Estimate: S
- Depends on: none
- Spec: SR-ANI-001..005
- Files: src/PowerSharp/Formats/Pptx/Animation/TimingReader.cs
- Done when: `p:timing` in slide, layout and master parts (plain or inside alternate content) is read with `p:tnLst`, `p:bldLst`, `p:extLst` and unknown children captured as preserved payloads; extra root nodes are kept with PS2010; legacy build lists without a tree are kept.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TimingReaderSkeletonTests.cs.

#### T20.08.02 — Containers and common time node attributes

- Status: done
- Estimate: M
- Depends on: T20.08.01
- Spec: SR-ANI-010..019, SR-ANI-014
- Files: src/PowerSharp/Formats/Pptx/Animation/TimeNodeReader.cs
- Done when: `p:par`, `p:seq`, `p:excl` and every `p:cTn` attribute map to the model in both Transitional integer and Strict percentage forms; unknown tokens are kept as `Unknown` with raw text; children are read in schema order.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TimeNodeReaderTests.cs with one fixture per attribute and value form.

#### T20.08.03 — Conditions and iteration

- Status: done
- Estimate: S
- Depends on: T20.08.02
- Spec: SR-ANI-040..043, SR-ANI-050
- Files: src/PowerSharp/Formats/Pptx/Animation/ConditionReader.cs
- Done when: `p:cond` and `p:endSync` with events, delays and the three target kinds, the four condition lists and `p:iterate` with both interval forms are read.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/ConditionReaderTests.cs.

#### T20.08.04 — Behavior readers

- Status: done
- Estimate: M
- Depends on: T20.08.02
- Spec: SR-ANI-060..070
- Files: src/PowerSharp/Formats/Pptx/Animation/BehaviorReader.cs
- Done when: `p:cBhvr` and all eight behaviors with their attributes, keyframes, variants, color choices and points are read; filters, paths and formulas are parsed with their raw text kept.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/BehaviorReaderTests.cs with a fixture per behavior kind and variant kind.

#### T20.08.05 — Targets and media nodes

- Status: done
- Estimate: S
- Depends on: T20.08.02
- Spec: SR-ANI-090..094, SR-ANI-110, SR-ANI-111
- Files: src/PowerSharp/Formats/Pptx/Animation/TargetReader.cs
- Done when: `p:tgtEl` forms and sub-targets, `p:graphicEl` chart and diagram elements, sound targets through relationships and `p:audio`/`p:video` with `p:cMediaNode` are read; extension content is preserved.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TargetReaderTests.cs.

#### T20.08.06 — Build list reader

- Status: done
- Estimate: S
- Depends on: T20.08.01
- Spec: SR-ANI-120..124
- Files: src/PowerSharp/Formats/Pptx/Animation/BuildListReader.cs
- Done when: `p:bldP` (with templates), `p:bldGraphic` with `p:bldAsOne` or `p:bldSub` and its chart or diagram properties, `p:bldOleChart` and `p:bldDgm` are read with defaults.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/BuildListReaderTests.cs.

#### T20.08.07 — Read repairs and limits

- Status: done
- Estimate: M
- Depends on: T20.08.03, T20.08.04, T20.08.05, T20.08.06
- Spec: FR-ANI-800, FR-ANI-804, FR-ANI-805, FR-ANI-812
- Files: src/PowerSharp/Formats/Pptx/Animation/TimingReader.cs, src/PowerSharp/Formats/Pptx/Animation/TimeNodeReader.cs, src/PowerSharp/Formats/Pptx/Animation/TimingReadContext.cs
- Done when: Duplicate node IDs are renumbered with rebinding (PS2002), invalid values are dropped to preserved raw text (PS2003), accelerate plus decelerate above 100% is scaled (PS2017), limit violations keep the whole timing read-only (PS2008), cancellation is checked between parts, and no malformed timing fails the load.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TimingRepairTests.cs with one fixture per repair and limit.

### S20.09 — Timing PPTX write mapping and canonical structure

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.08, S21.02
- Spec: SR-ANI-001..005, SR-ANI-010..019, SR-ANI-060..070, SR-ANI-125, SR-ANI-216, SR-ANI-217, FR-ANI-260..264
- Story: As a document-generation developer, I want timing written exactly as read when unchanged and in PowerPoint's canonical structure when built, so that PowerPoint shows the same animation pane and plays the same animation.
- Acceptance criteria:
  1. Unedited timing re-emits identical markup.
  2. Built timing follows the canonical structure confirmed on team files.
  3. `IsCanonical` classifies every corpus file correctly.

#### T20.09.01 — Container, time node and condition writer

- Status: done
- Estimate: M
- Depends on: none
- Spec: SR-ANI-010..019, SR-ANI-040..043, SR-ANI-050
- Files: src/PowerSharp/Formats/Pptx/Animation/TimeNodeWriter.cs
- Done when: Containers, `p:cTn` attributes (declared only, original text for unchanged values), conditions, end sync and iterate are written in schema order in the document's conformance form.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TimeNodeWriterTests.cs compares output with fixtures.

#### T20.09.02 — Behavior, target and media writer

- Status: done
- Estimate: M
- Depends on: T20.09.01
- Spec: SR-ANI-060..070, SR-ANI-090..094, SR-ANI-110
- Files: src/PowerSharp/Formats/Pptx/Animation/TimeNodeWriter.cs, src/PowerSharp/Formats/Pptx/Animation/TargetWriter.cs
- Done when: All behaviors, targets (with current shape IDs) and media nodes are written; sound relationships are created deterministically; numbers use invariant culture and shortest round-trip doubles.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/BehaviorWriterTests.cs.

#### T20.09.03 — Build list writer

- Status: done
- Estimate: S
- Depends on: T20.09.01
- Spec: SR-ANI-120..125
- Files: src/PowerSharp/Formats/Pptx/Animation/BuildListWriter.cs
- Done when: Build entries are written with declared attributes only, in the order of the list; new entries are inserted by shape ID and group ID, as PowerPoint orders them (SR-ANI-125).
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/BuildListWriterTests.cs.

#### T20.09.04 — Unchanged-tree fidelity and timing alternate content

- Status: done
- Estimate: S
- Depends on: T20.09.02, T20.09.03
- Spec: SR-ANI-004, SR-ANI-216, SR-ANI-217, SR-ANI-003
- Files: src/PowerSharp/Formats/Pptx/Animation/TimingWriter.cs
- Done when: Untouched trees are written with original node order, IDs and attribute text; edited trees keep IDs of unchanged nodes; timing that was inside alternate content is re-emitted with it when unchanged and plainly with PS2015 when changed; empty created timing is not written.
- Tests: tests/PowerSharp.Tests/Formats/Pptx/Animation/TimingWriterFidelityTests.cs.

#### T20.09.05 — Canonical structure classifier

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-260
- Files: src/PowerSharp/Animation/CanonicalStructure.cs
- Done when: `SlideTiming.IsCanonical` and a `CanonicalReport` (first offending node and reason) implement the rule of chapter 20 §6.2; PS2010 is reported on load for non-canonical trees.
- Tests: tests/PowerSharp.Tests/Animation/CanonicalStructureTests.cs with canonical and non-canonical fixtures.

#### T20.09.06 — Confirm the canonical structure on team-created files

- Status: done
- Estimate: S
- Depends on: T20.09.05
- Spec: FR-ANI-261, FR-ANI-262, FR-ANI-263, FR-ANI-264
- Files: corpus/animation/structure/New-StructureDecks.ps1, corpus/animation/structure/README.md, docs/spec/20-animation-transitions.md (the deck is in the corpus store)
- Done when: The team creates decks in PowerPoint with click, with-previous and after-previous effects, a first effect starting with the slide, and two interactive triggers; the observed structure (node types, delays, conditions) is recorded and chapter 20 §6.2 corrected where it differs.
- Tests: tests/PowerSharp.Conformance/Animation/CanonicalStructureObservationTests.cs asserts the classifier accepts every team file.

### S20.10 — Preset catalog schema and P0 templates

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.05, S20.06, S20.07, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: FR-ANI-170..181, FR-ANI-280..286
- Story: As a document-generation developer, I want a catalog of named effect presets with templates the team authored from PowerPoint files it created, so that I can add the effects people use most by name and PowerPoint shows them as those presets.
- Acceptance criteria:
  1. The catalog compiles from team-authored XML into static data with provenance for every preset.
  2. The P0 subset of FR-ANI-177 expands to the exact markup of the team-created source files.
  3. Every `EffectType` and `EffectSubtype` name resolves or reports the valid alternatives.

#### T20.10.01 — Preset source format and build-time compiler

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-181, FR-ANI-280, FR-ANI-281
- Files: docs/animation/preset-format.md, src/PowerSharp/Animation/Presets/presets.xsd, src/PowerSharp/Animation/Presets/EffectPresets.g.cs, tools/PresetCompiler/PresetCompiler.cs, tools/PresetCompiler/PresetSourceCompiler.cs
- Done when: The preset XML format is documented and schema-checked; a build-time C# file-based tool compiles `src/PowerSharp/Animation/Presets/*.xml` into a generated static table with a catalog version; unknown placeholders fail the build.
- Tests: tests/PowerSharp.Tools.Tests/PresetCompilerTests.cs compiles valid and invalid sample sources.

#### T20.10.02 — Template expansion

- Status: done
- Estimate: M
- Depends on: T20.10.01
- Spec: FR-ANI-176, FR-ANI-281, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/PresetTemplate.cs, src/PowerSharp/Animation/Presets/TemplateExpander.cs
- Done when: `Expand(preset, subtype, target, options)` produces model nodes with placeholders substituted (target, duration arithmetic, direction tables, color, angle, amount, path, text unit), deterministic IDs and the attribute order the template specifies.
- Tests: tests/PowerSharp.Tests/Animation/TemplateExpanderTests.cs covers each placeholder and determinism.

#### T20.10.03 — Corpus capture procedure and provenance

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-175, TR-ANI-001
- Files: docs/animation/preset-capture.md, corpus/animation/presets/README.md, corpus/animation/presets/provenance.json
- Done when: The procedure for creating one PowerPoint file per preset and subtype (blank deck, one rectangle with two paragraphs, effect added through the object model, or from the ribbon where that refuses an option, saved without other edits) and the provenance record format (file, PowerPoint version and build, date, author) are documented and used for the P0 files.
- Tests: tests/PowerSharp.Conformance/Animation/PresetProvenanceTests.cs asserts every catalog preset has a provenance entry and an existing corpus file.

#### T20.10.04 — P0 entrance templates

- Status: done
- Estimate: L
- Depends on: T20.10.02, T20.10.03
- Spec: FR-ANI-173, FR-ANI-174, FR-ANI-177
- Files: src/PowerSharp/Animation/Presets/entrance.xml, corpus/animation/presets/entr-*.pptx
- Done when: Appear, Fade, Fly In (8 directions), Wipe (4 directions), Zoom, Split, Float In, Wheel and Random Bars are authored with all their subtypes from team files, including the observed preset IDs and subtype numbers.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs compares each expansion with its source file (TR-ANI-005).

#### T20.10.05 — P0 exit templates

- Status: done
- Estimate: M
- Depends on: T20.10.04
- Spec: FR-ANI-177
- Files: src/PowerSharp/Animation/Presets/exit.xml, corpus/animation/presets/exit-*.pptx
- Done when: Disappear, Fade, Fly Out, Wipe and Zoom exits are authored with their subtypes from team files.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.10.06 — P0 emphasis templates

- Status: done
- Estimate: M
- Depends on: T20.10.04
- Spec: FR-ANI-177, FR-ANI-283
- Files: src/PowerSharp/Animation/Presets/emphasis.xml, corpus/animation/presets/emph-*.pptx
- Done when: Spin, Grow/Shrink, Transparency, Pulse, Teeter, Color Pulse and Change Fill Color are authored with color, angle and amount parameters and their observed defaults.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.10.07 — P0 motion path templates

- Status: done
- Estimate: M
- Depends on: T20.10.04, T20.07.03
- Spec: FR-ANI-177, FR-ANI-284, FR-ANI-233
- Files: src/PowerSharp/Animation/Presets/path.xml, corpus/animation/presets/path-*.pptx
- Done when: Lines (4 directions), Arcs (4 directions), Circle, Turns and the custom path preset are authored, and get the path that PowerPoint writes for targets of other sizes.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs plus a comparison with a second team file with a larger shape.

#### T20.10.08 — Inventory name resolution tables

- Status: done
- Estimate: S
- Depends on: T20.10.01
- Spec: FR-ANI-170, FR-ANI-171, FR-ANI-172, FR-ANI-179, FR-ANI-180
- Files: src/PowerSharp/Animation/EffectType.cs, src/PowerSharp/Animation/EffectSubtype.cs, src/PowerSharp/Animation/Presets/EffectPresets.cs
- Done when: `EffectType` (157 names) and `EffectSubtype` (52 names) enums exist; `Resolve`, `Find` and `FindByName` work over the catalog with aliases; unknown presets read from files get custom keys and PS2004; `MatchesTemplate` compares subtrees ignoring IDs.
- Tests: tests/PowerSharp.Tests/Animation/EffectPresetsTests.cs covers aliases, ambiguity, unsupported pairs and custom keys.

### S20.11 — Effect facade: sequences, effects, triggers and timing

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.09, S20.10
- Spec: FR-ANI-140..156, FR-ANI-260..264, FR-ANI-270..273, SR-ANI-213..215
- Story: As a document-generation developer, I want to add, reorder, retime and remove effects with triggers through a sequence API, so that I can animate generated slides the way users do in PowerPoint's animation pane.
- Acceptance criteria:
  1. Effects added through the facade appear in PowerPoint's animation pane with the same order, triggers, delays and durations.
  2. Changing triggers and timing restructures groups exactly as PowerPoint does.
  3. Non-canonical trees stay readable and refuse facade edits with a clear exception.

#### T20.11.01 — Sequence and effect views

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-140, FR-ANI-141, FR-ANI-156
- Files: src/PowerSharp/Animation/AnimationSequence.cs, src/PowerSharp/Animation/MainSequence.cs, src/PowerSharp/Animation/AnimationEffect.cs
- Done when: `MainSequence` and effect views enumerate effect pars in order with triggers derived from group positions; views are equal between mutations and create the main sequence on first edit.
- Tests: tests/PowerSharp.Tests/Animation/SequenceViewTests.cs over corpus files with known animation panes.

#### T20.11.02 — Adding and inserting effects

- Status: done
- Estimate: M
- Depends on: T20.11.01
- Spec: FR-ANI-142, FR-ANI-143, FR-ANI-261, FR-ANI-262, FR-ANI-263
- Files: src/PowerSharp/Animation/AnimationSequence.Add.cs, src/PowerSharp/Animation/GroupBuilder.cs
- Done when: `AddEffect` and `InsertEffect` for shapes expand templates, create click, with and after groups, derive node types, compute after-group delays and handle a first effect that starts with the slide.
- Tests: tests/PowerSharp.Tests/Animation/AddEffectTests.cs compares generated XML with team-created structure files.

#### T20.11.03 — Trigger changes

- Status: done
- Estimate: S
- Depends on: T20.11.02
- Spec: FR-ANI-150, FR-ANI-262
- Files: src/PowerSharp/Animation/AnimationEffect.Trigger.cs
- Done when: Setting `Trigger` to each value from each value restructures groups and recomputes delays of later groups.
- Tests: tests/PowerSharp.Tests/Animation/TriggerChangeTests.cs with the 9 from-to combinations.

#### T20.11.04 — Remove, move, clear and queries

- Status: done
- Estimate: S
- Depends on: T20.11.02
- Spec: FR-ANI-147, FR-ANI-148, FR-ANI-149
- Files: src/PowerSharp/Animation/AnimationSequence.Edit.cs
- Done when: `RemoveEffect`, `RemoveEffects(Shape)`, `Clear`, `MoveEffect`, `AnimationEffect.MoveTo` and the per-shape and per-paragraph queries keep other effects' triggers and timing and update build entries.
- Tests: tests/PowerSharp.Tests/Animation/SequenceEditTests.cs.

#### T20.11.05 — Effect timing mapping

- Status: done
- Estimate: M
- Depends on: T20.11.01
- Spec: FR-ANI-151, FR-ANI-270..273, SR-ANI-213, SR-ANI-214, SR-ANI-215
- Files: src/PowerSharp/Animation/EffectTiming.cs
- Done when: Delay, duration with proportional scaling, repeat (count, until next click, until end of slide), rewind, auto-reverse, restart, speed, accelerate and decelerate read and write the tree as specified; mixed behavior timing reports `IsMixed`.
- Tests: tests/PowerSharp.Tests/Animation/EffectTimingTests.cs over P0 presets.

#### T20.11.06 — Interactive sequences

- Status: done
- Estimate: S
- Depends on: T20.11.02
- Spec: FR-ANI-044, FR-ANI-152, FR-ANI-264
- Files: src/PowerSharp/Animation/InteractiveSequence.cs, src/PowerSharp/Animation/SlideTiming.Interactive.cs
- Done when: Interactive sequences can be added for a trigger shape or a media bookmark, reuse an existing sequence for the same trigger, change their trigger shape and be removed with their effects and build entries.
- Tests: tests/PowerSharp.Tests/Animation/InteractiveSequenceTests.cs.

#### T20.11.07 — Non-canonical trees, normalization and custom behaviors

- Status: done
- Estimate: M
- Depends on: T20.11.05, T20.09.05
- Spec: FR-ANI-153, FR-ANI-154, FR-ANI-155
- Files: src/PowerSharp/Animation/SlideTiming.Normalize.cs, src/PowerSharp/Animation/AnimationEffect.Behaviors.cs
- Done when: Facade edits on non-canonical trees throw `FeatureNotSupportedException` naming the node; `Normalize()` applies only the documented timeline-preserving rewrite rules (flatten single-child wrapper pars, split mixed groups, move effect timing to the effect node) and returns false when other structures remain; behavior edits mark effects as not matching their template.
- Tests: tests/PowerSharp.Tests/Animation/NormalizeTests.cs asserts the canonical output for each rewrite rule and false for unsupported structures; engine equivalence is checked in T20.19.07.

### S20.12 — Text, chart and SmartArt builds

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.11, S11.01, S16.01, T18.01.03, T18.01.06
- Spec: FR-ANI-144..146, FR-ANI-190..196, SR-ANI-210..212, FR-ANI-940, FR-ANI-941
- Story: As a document-generation developer, I want to build bullets by paragraph level, words or letters, and charts by series or category, and SmartArt node by node, so that generated decks reveal content step by step like hand-made ones.
- Acceptance criteria:
  1. Text builds, chart builds and SmartArt builds created through the API appear in PowerPoint's effect options with the chosen grouping.
  2. Switching between build kinds rewrites effects without losing preset, timing or trigger.
  3. Deleting targeted paragraphs shrinks or removes the effects.

#### T20.12.01 — Paragraph effects and shape text builds

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-144, FR-ANI-190, SR-ANI-210
- Files: src/PowerSharp/Animation/ShapeTextBuild.cs, src/PowerSharp/Animation/AnimationSequence.Paragraph.cs
- Done when: `AddEffect(Paragraph, …)` targets paragraph ranges with a `ParagraphBuild` entry; `ShapeTextBuild` reports `AsOneObject`, `AllParagraphsAtOnce` or `ByLevel(n)` for a shape from its build entry and effects.
- Tests: tests/PowerSharp.Tests/Animation/ParagraphEffectTests.cs compared with team-created text build files.

#### T20.12.02 — Switching text build kinds

- Status: done
- Estimate: M
- Depends on: T20.12.01
- Spec: FR-ANI-191, FR-ANI-194, FR-ANI-195
- Files: src/PowerSharp/Animation/ShapeTextBuild.Rebuild.cs
- Done when: Changing the build between as-one, all-at-once and by-level 1–5 rewrites the effects (one per qualifying paragraph, deeper levels with their parents), honours reverse order and auto-advance, and keeps the first effect's preset, timing and trigger.
- Tests: tests/PowerSharp.Tests/Animation/TextBuildSwitchTests.cs covers every from-to pair on a five-level bullet list.

#### T20.12.03 — Word and letter iteration and background effects

- Status: done
- Estimate: S
- Depends on: T20.12.01
- Spec: FR-ANI-192, FR-ANI-193
- Files: src/PowerSharp/Animation/AnimationEffect.TextIteration.cs
- Done when: `AnimationEffect.TextIteration` sets `p:iterate` with word or letter units and the delay as a fraction or absolute time; `AnimateBackground` adds or removes the separate background effect.
- Tests: tests/PowerSharp.Tests/Animation/TextIterationEffectTests.cs.

#### T20.12.04 — Chart builds

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-145, SR-ANI-211
- Files: src/PowerSharp/Animation/AnimationSequence.Chart.cs, src/PowerSharp/Animation/ChartBuildGrouping.cs
- Done when: Chart effects by series, by category and by element in series or category create one effect per element with `a:chart` targets and a `GraphicBuild` entry; the background step is added when `AnimateBackground` is true.
- Tests: tests/PowerSharp.Tests/Animation/ChartBuildTests.cs compared with a deck written by hand that PowerPoint read and saved.

#### T20.12.05 — SmartArt builds

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-146, SR-ANI-212
- Files: src/PowerSharp/Animation/AnimationSequence.SmartArt.cs
- Done when: SmartArt effects as one object, one by one, level at once and level one by one create the matching effects with `a:dgm` targets and build properties, including reverse.
- Tests: tests/PowerSharp.Tests/Animation/SmartArtBuildTests.cs; the object model of PowerPoint refuses these builds, so there is no file to compare with.

#### T20.12.06 — Paragraph deletion cascade

- Status: done
- Estimate: S
- Depends on: T20.12.01
- Spec: FR-ANI-093, FR-ANI-196
- Files: src/PowerSharp/Animation/TextTargets.cs, src/PowerSharp/Animation/TextTargets.Builds.cs, src/PowerSharp/RichText/TextBody.Animation.cs
- Done when: Inserting and deleting paragraphs through the typed text API shifts or shrinks paragraph-range targets and removes effects whose range becomes empty, reporting them to the caller.
- Tests: tests/PowerSharp.Tests/Animation/ParagraphCascadeTests.cs.

#### T20.12.07 — Animation intents

- Status: todo
- Estimate: M
- Depends on: T20.12.02, T20.12.04, T20.12.05, T20.13.01
- Spec: FR-ANI-940, FR-ANI-941
- Files: src/PowerSharp/Animation/Intents/AnimationIntents.cs, src/PowerSharp/Animation/Intents/IntentTable.cs
- Done when: The eight intents of chapter 20 §12.3 expand deterministically into effect additions with their default targets, presets, triggers, builds and timing, honour `preset`, `durationMs` and `pacing` overrides, and report the expansion and `intentTableVersion`.
- Tests: tests/PowerSharp.Tests/Animation/AnimationIntentTests.cs holds a golden expansion per intent and override.

### S20.13 — After-animation, effect sounds and editing invariants

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.11, S09.01, S01.07, S15.02
- Spec: FR-ANI-210..213, FR-ANI-250..256, FR-ANI-285, FR-ANI-237
- Story: As a deck maintainer, I want dim and hide actions, effect sounds, and animations that follow shapes through deletion, cloning, copying and regrouping, so that edited decks never keep broken or surprising animations.
- Acceptance criteria:
  1. After-animation actions and sounds round-trip and are created as PowerPoint creates them.
  2. Deleting, cloning, copying, renumbering and regrouping shapes keep timing consistent and report removed effects.

#### T20.13.01 — After-animation actions

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-210, FR-ANI-211, FR-ANI-285
- Files: src/PowerSharp/Animation/AfterAnimation.cs, corpus/animation/presets/New-BuildDecks.ps1
- Done when: Dim with a color, hide after animation and hide on next click are read from and written to after-effect nodes as in team-created files.
- Tests: tests/PowerSharp.Tests/Animation/AfterAnimationTests.cs compared with team-created files.

#### T20.13.02 — Effect sounds

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-212, FR-ANI-213
- Files: src/PowerSharp/Animation/EffectSound.cs
- Done when: Start sound (embedded audio or built-in name with caller-supplied audio) and stop previous sound are read and written as sub-time-node structures; built-in names without audio bytes are rejected.
- Tests: tests/PowerSharp.Tests/Animation/EffectSoundTests.cs.

#### T20.13.03 — Shape deletion cascade

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-250
- Files: src/PowerSharp/Animation/TimingMaintenance.cs, src/PowerSharp/Animation/TimingMaintenance.Shapes.cs
- Done when: Deleting a shape (or a group) removes effects targeting it or descendants, behavior and media nodes targeting it and its build entries, moves the other effects of interactive sequences it triggers to the main sequence, and reports the removed effects.
- Tests: tests/PowerSharp.Tests/Animation/ShapeDeletionCascadeTests.cs.

#### T20.13.04 — Slide cloning and cross-presentation import

- Status: done
- Estimate: M
- Depends on: T20.13.03
- Spec: FR-ANI-251
- Files: src/PowerSharp/Slides/PageCloner.cs, src/PowerSharp/Formats/Pptx/Animation/PageAnimationMapper.cs
- Done when: Cloning a slide clones timing and transition with shape and time node IDs remapped, sound blobs shared, and media relationships remapped on import into another presentation.
- Tests: tests/PowerSharp.Tests/Animation/TimingCloneTests.cs clones within and across presentations and validates the result.

#### T20.13.05 — Shape copy, ID repair, grouping and layout changes

- Status: done
- Estimate: M
- Depends on: T20.13.03
- Spec: FR-ANI-252, FR-ANI-253, FR-ANI-254, FR-ANI-256
- Files: src/PowerSharp/Animation/TimingMaintenance.Shapes.cs
- Done when: Shape copy with `IncludeAnimations` appends effects on the destination; duplicate ID repair updates targets and conditions; grouping and ungrouping remove affected effects with a report; layout changes keep timing and drop effects of removed placeholders.
- Tests: tests/PowerSharp.Tests/Animation/ShapeEditInvariantTests.cs.

#### T20.13.06 — Confirm grouping behaviour and chart and SmartArt edits

- Status: todo
- Estimate: S
- Depends on: T20.13.05
- Spec: FR-ANI-254, FR-ANI-255
- Files: corpus/animation/edits/New-ShapeEditDecks.ps1, corpus/animation/edits/README.md, src/PowerSharp/SmartArt/SmartArtAnimationTargets.cs
- Done when: Team-created files confirm what PowerPoint does to effects when grouping and ungrouping; chart series or category edits and SmartArt tree edits keep resolvable effects and report dangling ones.
- Tests: tests/PowerSharp.Tests/Animation/GraphicEditInvariantTests.cs.

#### T20.13.07 — Direction mirroring for right-to-left decks

- Status: done
- Estimate: M
- Depends on: T20.13.05, T20.07.02, T20.15.06
- Spec: FR-ANI-237
- Files: src/PowerSharp/Animation/TimingMirror.cs, src/PowerSharp/Animation/Presets/mirror-table.xml, src/PowerSharp/Transitions/TransitionOptions.Mirror.cs
- Done when: `SlideTiming.Mirror(axis)` mirrors motion paths, directional subtypes through the catalog mirror table and directional transition options; mirroring twice restores the original XML; chapter 40's RTL mirroring can call it.
- Tests: tests/PowerSharp.Tests/Animation/TimingMirrorTests.cs covers every directional preset family and transition family and the double-mirror identity.

### S20.14 — Preset batches: entrance and exit

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.10
- Spec: FR-ANI-173, FR-ANI-175, FR-ANI-178, FR-ANI-282
- Story: As a document-generation developer, I want every entrance and exit preset available by name, so that any effect a designer picks in PowerPoint can be produced in code.
- Acceptance criteria:
  1. Every entrance and exit `EffectType` name has a template with all subtypes, authored from team files.
  2. Each template matches its source file.

#### T20.14.01 — Entrance batch: basic effects

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-ANI-178, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/entrance.xml, corpus/animation/presets/New-PresetDecks.ps1
- Done when: Blinds, Box, Checkerboard, Circle, Crawl In, Diamond, Dissolve In, Flash Once, Peek In, Plus, Spiral In, Stretch, Strips, Swivel, Wedge and Random Effects are authored with every subtype and provenance.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.14.02 — Entrance batch: subtle and moderate effects

- Status: done
- Estimate: L
- Depends on: T20.14.01
- Spec: FR-ANI-178, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/entrance.xml, corpus/animation/presets/New-PresetDecks.ps1
- Done when: Expand, Faded Swivel, Faded Zoom, Ascend (Float Up), Descend (Float Down), Center Revolve, Compress, Grow and Turn, Rise Up, Spinner, Glide, Ease In Out and Basic Zoom variants are authored with subtypes.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.14.03 — Entrance batch: exciting effects

- Status: done
- Estimate: L
- Depends on: T20.14.01
- Spec: FR-ANI-178, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/entrance.xml, corpus/animation/presets/New-PresetDecks.ps1
- Done when: Boomerang, Bounce, Credits, Curve Up Down, Flip, Float, Fold, Light Speed, Magnify, Pinwheel, Sling, Spiral, Swish, Thread, Unfold, Whip, Blast and Wave-style entrances present in `EffectType` are authored with subtypes.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.14.04 — Exit batch: basic effects

- Status: done
- Estimate: M
- Depends on: T20.14.01
- Spec: FR-ANI-178, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/exit.xml, corpus/animation/presets/New-PresetDecks.ps1
- Done when: The exit counterparts of the basic entrance batch are authored with subtypes.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.14.05 — Exit batch: subtle, moderate and exciting effects

- Status: done
- Estimate: L
- Depends on: T20.14.02, T20.14.03
- Spec: FR-ANI-178, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/exit.xml, corpus/animation/presets/New-PresetDecks.ps1
- Done when: The exit counterparts of the subtle, moderate and exciting entrance batches are authored with subtypes.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

### S20.15 — Preset batches: emphasis, motion paths, media calls, OLE verbs and Microsoft 365 effects

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.10, S09.02
- Spec: FR-ANI-171, FR-ANI-178, FR-ANI-282..285, FR-ANI-182, FR-ANI-184, SR-ANI-218
- Story: As a document-generation developer, I want every emphasis effect, motion path, media command and OLE verb preset available by name, so that the catalog covers everything PowerPoint offers.
- Acceptance criteria:
  1. Every remaining `EffectType` name has a template authored from team files.
  2. A completeness check proves all 157 names and 52 subtype names resolve.

#### T20.15.01 — Emphasis batch: color effects

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-ANI-178, FR-ANI-283
- Files: src/PowerSharp/Animation/Presets/emphasis.xml, corpus/animation/presets/emph-*.pptx
- Done when: Change Fill Color, Change Line Color, Change Font Color, Color Blend, Color Wave, Complementary Color, Complementary Color 2, Contrasting Color, Darken, Desaturate, Lighten, Brush On Color and Color Typewriter are authored with color parameters.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.15.02 — Emphasis batch: motion and style effects

- Status: done
- Estimate: L
- Depends on: T20.15.01
- Spec: FR-ANI-178, FR-ANI-282
- Files: src/PowerSharp/Animation/Presets/emphasis.xml, corpus/animation/presets/emph-*.pptx
- Done when: Bold Flash, Bold Reveal, Flicker, Shimmer, Wave, Change Font, Change Font Size, Change Font Style, Brush On Underline, Grow With Color, Vertical Grow and Style Emphasis are authored with their parameters.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.15.03 — Motion path batch: shapes

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-178, FR-ANI-284
- Files: src/PowerSharp/Animation/Presets/path.xml, corpus/animation/presets/path-*.pptx
- Done when: 4-, 5-, 6- and 8-point stars, Circle, Crescent Moon, Diamond, Equal Triangle, Football, Heart, Hexagon, Octagon, Parallelogram, Pentagon, Right Triangle, Square, Teardrop and Trapezoid paths are authored with reference sizes.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.15.04 — Motion path batch: lines, curves and loops

- Status: done
- Estimate: L
- Depends on: T20.15.03
- Spec: FR-ANI-178, FR-ANI-284
- Files: src/PowerSharp/Animation/Presets/path.xml, corpus/animation/presets/path-*.pptx
- Done when: The remaining `Path…` names (arcs, bounces, curvy, decaying wave, diagonals, directions, funnel, heartbeat, S curves, sine wave, spirals, spring, stairs, turns, wave, zigzag, figure 8 variants, bean, buzzsaw, curved square and X, curvy star, inverted square and triangle, loop-de-loop, neutron, peanut, plus, pointy star, swoosh) are authored.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.15.05 — Media call and OLE verb presets

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-178, FR-ANI-285, FR-ANI-072
- Files: src/PowerSharp/Animation/Presets/media.xml, src/PowerSharp/Animation/Presets/verb.xml, corpus/animation/presets/media-*.pptx
- Done when: Media Play, Pause and Stop and OLE Show, Edit and Open presets are authored from team files with their command behaviors.
- Tests: tests/PowerSharp.Conformance/Animation/PresetTemplateConformanceTests.cs.

#### T20.15.06 — Catalog completeness check

- Status: done
- Estimate: S
- Depends on: T20.15.02, T20.15.04, T20.15.05
- Spec: FR-ANI-171, FR-ANI-172
- Files: tests/PowerSharp.Tests/Animation/CatalogCompletenessTests.cs, docs/animation/preset-coverage.md
- Done when: A test proves every `EffectType` name resolves to a catalog entry with a template and every `EffectSubtype` name that has a known `presetSubtype` number is used by at least one preset (the others, and Blink, which PowerPoint cannot create, are name only and listed in the coverage document); the coverage document lists each preset with class, ID, subtypes and provenance.
- Tests: tests/PowerSharp.Tests/Animation/CatalogCompletenessTests.cs.

#### T20.15.07 — 3D-model effects from current PowerPoint

- Status: todo
- Estimate: L
- Depends on: none
- Spec: FR-ANI-182, SR-ANI-218
- Files: corpus/animation/m365/model3d-*.pptx, corpus/animation/m365/README.md, src/PowerSharp/Animation/Presets/model3d.xml, src/PowerSharp/Formats/Pptx/Animation/Model3DEffectMapping.cs
- Done when: The team creates files in current PowerPoint with Arrive, Turntable, Swing, Jump & Turn and Leave (every option) on a 3D model; their XML forms are recorded with provenance and the [MS-PPTX]/[MS-ODRAWXML] revisions consulted; catalog templates and the reader mapping exist; unknown extension markup is preserved; 3D-model frames are recognized by their graphic-data URI (through `Model3DFrame` once E15 provides it), and adding one of these effects to any other target fails with PSA2003.
- Tests: tests/PowerSharp.Conformance/Animation/Model3DEffectTests.cs round-trips the team files byte-equal in timing and compares template expansions with them.

#### T20.15.08 — Ink replay and rewind effects

- Status: todo
- Estimate: S
- Depends on: T20.15.07
- Spec: FR-ANI-184, SR-ANI-218
- Files: corpus/animation/m365/ink-*.pptx, src/PowerSharp/Animation/Presets/ink.xml
- Done when: Team files made in current PowerPoint with ink replay and rewind effects are captured; the effects map to catalog presets and their markup round-trips unchanged.
- Tests: tests/PowerSharp.Conformance/Animation/InkEffectTests.cs.

### S20.16 — Engine: time graph and begin and end resolution

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.01, S20.07
- Spec: FR-ANI-400..407, FR-ANI-587
- Story: As an export developer, I want the timing tree compiled into a time graph with SMIL begin, end and duration resolution, so that every node's active interval is known for any click sequence.
- Acceptance criteria:
  1. Begin and end times match hand-computed values for every condition kind and container kind.
  2. Clicking during a running group seeks it to its end as PowerPoint does.

#### T20.16.01 — Timeline compilation

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-400
- Files: src/PowerSharp/Animation/Timeline/SlideTimeline.cs, src/PowerSharp/Animation/Timeline/TimeGraph.cs, src/PowerSharp/Animation/Timeline/TimeGraphNode.cs
- Done when: `SlideTimeline.Compile` builds an immutable graph with resolved targets and bound version; evaluating after a model mutation throws `InvalidOperationException`.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/TimelineCompileTests.cs.

#### T20.16.02 — Begin resolution from conditions

- Status: done
- Estimate: M
- Depends on: T20.16.01
- Spec: FR-ANI-401, FR-ANI-402
- Files: src/PowerSharp/Animation/Timeline/BeginResolver.cs
- Done when: Delay-only, node-event (`begin`, `end`, `onBegin`, `onEnd`) and indefinite conditions resolve per SMIL with the earliest condition winning; indefinite children wait for the sequence's next action.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/BeginResolverTests.cs with one case per condition kind.

#### T20.16.03 — Container semantics

- Status: done
- Estimate: M
- Depends on: T20.16.02
- Spec: FR-ANI-403
- Files: src/PowerSharp/Animation/Timeline/ContainerScheduler.cs
- Done when: Parallel, sequence and exclusive containers schedule children per chapter 20 FR-ANI-403, including nested containers of all three kinds.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ContainerSchedulerTests.cs.

#### T20.16.04 — Seek on click

- Status: done
- Estimate: S
- Depends on: T20.16.03
- Spec: FR-ANI-404
- Files: src/PowerSharp/Animation/Timeline/ContainerScheduler.Seek.cs
- Done when: A click while a click group is running seeks its timed content to the end with fills applied before the next group begins (`nextAc="seek"`).
- Tests: tests/PowerSharp.Tests/Animation/Timeline/SeekOnClickTests.cs.

#### T20.16.05 — Durations, end conditions and end sync

- Status: done
- Estimate: M
- Depends on: T20.16.03
- Spec: FR-ANI-405, FR-ANI-406, FR-ANI-407
- Files: src/PowerSharp/Animation/Timeline/DurationResolver.cs
- Done when: Simple, active and implicit durations, repeat count and duration interplay, end conditions and `endSync` with `first`, `last`, `all` and node references are resolved.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/DurationResolverTests.cs.

#### T20.16.06 — Reduced-motion compilation

- Status: done
- Estimate: M
- Depends on: T20.16.01
- Spec: FR-ANI-587
- Files: src/PowerSharp/Animation/Timeline/ReducedMotion.cs, src/PowerSharp/Animation/Timeline/TimelineOptions.cs
- Done when: With `TimelineOptions.ReducedMotion`, compilation substitutes fades with equal timing for moving, scaling, rotating and wiping entrance and exit effects, suppresses emphasis motion, slows flashing below three per second, marks non-fade transitions for fade composition, and produces a `ReducedMotionReport` listing each substitution by effect ref.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ReducedMotionTests.cs covers each substitution class, the flash cap and the report.

### S20.17 — Engine: time manipulations, repeat, fill, restart and iteration

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.16, S12.03
- Spec: FR-ANI-408..411, FR-ANI-460..462
- Story: As an export developer, I want speed, acceleration, deceleration, auto-reverse, fill, restart and text iteration applied to local time, so that effects ease, repeat and build text exactly like PowerPoint.
- Acceptance criteria:
  1. Filtered times match the SMIL formulas at boundary and interior points.
  2. Word and letter iteration follows Unicode segmentation.

#### T20.17.01 — Speed, acceleration, deceleration and auto-reverse

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-408
- Files: src/PowerSharp/Animation/Timeline/TimeFilter.cs
- Done when: Local time applies speed (including negative), then auto-reverse, then the acceleration and deceleration filter of chapter 20 §6.5, exactly at the phase boundaries.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/TimeFilterTests.cs with hand-computed values at a, 1 − b and interior points.

#### T20.17.02 — Fill semantics

- Status: done
- Estimate: S
- Depends on: T20.17.01
- Spec: FR-ANI-409
- Files: src/PowerSharp/Animation/Timeline/FillResolver.cs
- Done when: Remove, freeze, hold and transition fills keep or drop values after the active end with the parent and slide scopes of FR-ANI-409.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/FillResolverTests.cs.

#### T20.17.03 — Restart

- Status: done
- Estimate: S
- Depends on: T20.17.01
- Spec: FR-ANI-410
- Files: src/PowerSharp/Animation/Timeline/RestartPolicy.cs
- Done when: Re-firing begin conditions restart nodes according to `always`, `whenNotActive` and `never`.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/RestartPolicyTests.cs with repeated trigger clicks.

#### T20.17.04 — Iteration expansion

- Status: done
- Estimate: M
- Depends on: T20.17.01
- Spec: FR-ANI-411, FR-ANI-460, FR-ANI-461, FR-ANI-802
- Files: src/PowerSharp/Animation/Timeline/IterationExpander.cs
- Done when: Iterated nodes expand per paragraph element, word or letter as PowerPoint counts them (FR-ANI-460) with fractional or absolute intervals and backwards order, extending implicit durations; the expansion limit falls back to whole-node evaluation with PS2016.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/IterationExpanderTests.cs with Latin, CJK, emoji and combining-mark text.

#### T20.17.05 — Text range states

- Status: done
- Estimate: S
- Depends on: T20.17.04
- Spec: FR-ANI-462
- Files: src/PowerSharp/Animation/Timeline/TextRangeState.cs
- Done when: Iteration instances and paragraph targets produce `TextRangeState` entries with UTF-16 ranges, visibility, color and opacity.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/TextRangeStateTests.cs.

### S20.18 — Engine: behavior interpolation and target state

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.17, S08.02
- Spec: FR-ANI-412..419, FR-ANI-422, FR-ANI-425, FR-ANI-426, FR-ANI-428
- Story: As an export developer, I want behavior values interpolated and composed into one state per target, so that a frame shows where every shape is, how big, rotated, transparent and colored, and which text is visible.
- Acceptance criteria:
  1. Every P0 preset produces the golden state at five progress points.
  2. Composition of several behaviors on one attribute follows the sandwich model.

#### T20.18.01 — From, to, by and keyframe interpolation

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-412, FR-ANI-413
- Files: src/PowerSharp/Animation/Timeline/ValueInterpolator.cs
- Done when: From-to, from-by, by and to-only animations and keyframed linear, discrete and formula calc modes with indefinite key times produce values per SMIL Animation.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ValueInterpolatorTests.cs.

#### T20.18.02 — Value types and colors

- Status: done
- Estimate: S
- Depends on: T20.18.01
- Spec: FR-ANI-414
- Files: src/PowerSharp/Animation/Timeline/ColorInterpolator.cs
- Done when: Numbers interpolate as doubles, strings step discretely, colors resolve through the slide's theme and color map and interpolate in RGB or in HSL with hue direction.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ColorInterpolatorTests.cs covers both directions across the hue wrap.

#### T20.18.03 — Formula-valued strings and shape variables

- Status: done
- Estimate: S
- Depends on: T20.18.01
- Spec: FR-ANI-415
- Files: src/PowerSharp/Animation/Timeline/ShapeVariables.cs
- Done when: Numeric string values evaluate as formulas with `#ppt_x`, `#ppt_y`, `#ppt_w`, `#ppt_h` bound to declared center and size and `ppt_*` to current animated values.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ShapeVariableTests.cs using Fly In and Spiral In formulas from the corpus.

#### T20.18.04 — Sandwich composition

- Status: done
- Estimate: M
- Depends on: T20.18.01
- Spec: FR-ANI-416
- Files: src/PowerSharp/Animation/Timeline/AttributeSandwich.cs
- Done when: Behaviors on the same attribute compose by priority with replace, sum, base, multiply and accumulate.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/AttributeSandwichTests.cs.

#### T20.18.05 — Motion, rotation, scale and set

- Status: done
- Estimate: M
- Depends on: T20.18.04
- Spec: FR-ANI-417, FR-ANI-418
- Files: src/PowerSharp/Animation/Timeline/TransformBehaviors.cs
- Done when: Motion paths move targets by arc length with edit mode and origin rules, rotations and scales apply about the center, and set behaviors apply for their duration and fill.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/TransformBehaviorTests.cs.

#### T20.18.06 — Filter states and unsupported behaviors

- Status: done
- Estimate: S
- Depends on: T20.18.01
- Spec: FR-ANI-419, FR-ANI-425
- Files: src/PowerSharp/Animation/Timeline/FilterStateBuilder.cs
- Done when: `p:animEffect` yields filter states with in or out progress and seed, `p:progress` overrides time-derived progress, and unsupported attributes, filters or targets are skipped with one PS2016 per node.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/FilterStateTests.cs.

#### T20.18.07 — Initial state and state assembly

- Status: done
- Estimate: M
- Depends on: T20.18.05, T20.18.06
- Spec: FR-ANI-422, FR-ANI-426
- Files: src/PowerSharp/Animation/Timeline/SlideAnimationState.cs, src/PowerSharp/Animation/Timeline/TargetAnimationState.cs, src/PowerSharp/Animation/Timeline/InitialStateResolver.cs
- Done when: Targets whose first visibility change is an entrance start hidden (per range for text), and evaluated attributes assemble into `TargetAnimationState` with `IsStatic` computed.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/InitialStateTests.cs.

#### T20.18.08 — Explainable evaluation

- Status: done
- Estimate: M
- Depends on: T20.18.07
- Spec: FR-ANI-428
- Files: src/PowerSharp/Animation/Timeline/AnimationExplanation.cs, src/PowerSharp/Animation/Timeline/SlideTimeline.Explain.cs
- Done when: `Explain(shapeId, position)` returns the initial-state rule and each contributing behavior (effect ref, node ID, begin, end, fill, composition step, resulting value) as a source-generated JSON record with a published schema.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ExplainTests.cs asserts explanations for hidden-before-entrance, dimmed, faded-out and moved targets, and schema validity.

### S20.19 — Engine: click stepping, triggers, events and frame enumeration

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.18
- Spec: FR-ANI-420, FR-ANI-421, FR-ANI-423, FR-ANI-424, FR-ANI-580..586, FR-ANI-589
- Story: As an export developer, I want to evaluate any click step and time, simulate trigger clicks, receive sound and media events, and enumerate frames at a frame rate, so that GIF, HTML5 and frame exports can be produced from one contract.
- Acceptance criteria:
  1. Frame enumeration covers transitions, clicks and indefinite repeats according to the advance policy without drift.
  2. Events carry frame-accurate times.

#### T20.19.01 — Click stepping

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-423
- Files: src/PowerSharp/Animation/Timeline/SlideTimeline.Evaluate.cs
- Done when: `Evaluate(step, offset)` returns the state after all earlier click groups with fills and the current group at the offset; `ClickCount` and `GetStepDuration` are exposed.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/ClickSteppingTests.cs.

#### T20.19.02 — Interactive trigger simulation

- Status: done
- Estimate: S
- Depends on: T20.19.01
- Spec: FR-ANI-424
- Files: src/PowerSharp/Animation/Timeline/TimelineInput.cs
- Done when: Trigger and bookmark activations start interactive sequences at their times with restart and next-action rules.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/TriggerSimulationTests.cs.

#### T20.19.03 — Timeline events

- Status: done
- Estimate: S
- Depends on: T20.19.01
- Spec: FR-ANI-420, FR-ANI-585, FR-ANI-810
- Files: src/PowerSharp/Animation/Timeline/TimelineEvent.cs
- Done when: Commands, media nodes and sounds produce events with kind, target, command and time; nothing is executed or played.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/TimelineEventTests.cs.

#### T20.19.04 — Frame enumeration and advance policies

- Status: done
- Estimate: M
- Depends on: T20.19.01
- Spec: FR-ANI-580, FR-ANI-582, FR-ANI-583, FR-ANI-803
- Files: src/PowerSharp/Animation/Timeline/FrameEnumerator.cs, src/PowerSharp/Animation/Timeline/FrameEnumerationOptions.cs
- Done when: `EnumerateFrames` validates options, computes frame times from integer indices, applies the three advance policies, caps indefinite content and the total duration, and stops at the frame limit.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/FrameEnumeratorTests.cs with a 10-minute drift check.

#### T20.19.05 — Transition frames, deck chaining and duplicate frames

- Status: done
- Estimate: S
- Depends on: T20.19.04
- Spec: FR-ANI-581, FR-ANI-584, FR-ANI-586
- Files: src/PowerSharp/Animation/Timeline/PresentationTimeline.cs
- Done when: Enumeration includes incoming transition frames with progress, marks frames equal to their predecessor, and chains slides for whole-deck export.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/PresentationTimelineTests.cs.

#### T20.19.06 — Deterministic randomness

- Status: done
- Estimate: S
- Depends on: T20.19.01
- Spec: FR-ANI-421, FR-ANI-286
- Files: src/PowerSharp/Animation/Timeline/AnimationRandom.cs
- Done when: Formula `rand`, random presets and Random Effects use generators seeded from slide ID, node ID and iteration index, identical across runs and platforms.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/AnimationRandomTests.cs with fixed expected sequences.

#### T20.19.07 — Normalize equivalence check

- Status: done
- Estimate: S
- Depends on: T20.19.01, T20.11.07
- Spec: FR-ANI-154
- Files: tests/PowerSharp.Tests/Animation/Timeline/NormalizeEquivalenceTests.cs
- Done when: For every non-canonical corpus file that `Normalize()` accepts, engine states at every click step and five offsets are equal before and after normalization.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/NormalizeEquivalenceTests.cs.

#### T20.19.08 — Settled step states

- Status: done
- Estimate: S
- Depends on: T20.19.01
- Spec: FR-ANI-589
- Files: src/PowerSharp/Animation/Timeline/SlideTimeline.Steps.cs
- Done when: `GetStepStates()` returns the settled state after each click step from 0 to `ClickCount`, treating indefinite content by the repeat cap of the frame options.
- Tests: tests/PowerSharp.Tests/Animation/Timeline/StepStatesTests.cs compares with `Evaluate` at each step's end.

### S20.20 — Transition frame framework, ECMA algorithms and fallback

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.02, S03.02, S03.03, S03.05, S24.01
- Spec: FR-ANI-500..505, FR-ANI-510..530, FR-ANI-441
- Story: As an export developer, I want every transition kind rendered as a function of progress over the outgoing and incoming pages, exactly for the ECMA kinds and with a fallback for the rest, so that slide changes animate in every output.
- Acceptance criteria:
  1. The 21 ECMA kinds match reference frames at SSIM 0.90 or better.
  2. Every other kind produces fallback frames until its dedicated algorithm lands.

#### T20.20.01 — Composer contract, easing, seeds and fidelity

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-500..504, FR-ANI-587
- Files: src/PowerSharp.Rendering/Animation/Transitions/TransitionComposer.cs, src/PowerSharp.Rendering/Animation/Transitions/TransitionEasing.cs, src/PowerSharp.Rendering/Animation/Transitions/TransitionFidelity.cs
- Done when: `Compose` dispatches by kind with page-exact endpoints, linear or smoothstep easing per kind, slide-ID seeds, the fade fallback for kinds without an algorithm and `GetFidelity`; `TransitionComposeOptions.ReducedMotion` composes every kind other than fade, cut and dissolve as fade.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/TransitionComposerTests.cs.

#### T20.20.02 — Shared mask library

- Status: done
- Estimate: M
- Depends on: T20.20.01
- Spec: FR-ANI-441, RR-ANI-013
- Files: src/PowerSharp.Rendering/Animation/Masks/RevealMasks.cs
- Done when: Mask path generators for every filter kind and parameter of chapter 20 §6.7 exist in a normalized box, are reused by transitions, and multi-cell masks are emitted as one even-odd path.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Masks/RevealMaskTests.cs snapshot-tests mask paths at five progress values.

#### T20.20.03 — Geometric reveal transitions

- Status: done
- Estimate: M
- Depends on: T20.20.02
- Spec: FR-ANI-510, FR-ANI-511, FR-ANI-512, FR-ANI-516, FR-ANI-520, FR-ANI-525, FR-ANI-526, FR-ANI-527, FR-ANI-528, FR-ANI-529
- Files: src/PowerSharp.Rendering/Animation/Transitions/RevealTransitions.cs
- Done when: Blinds, checker, circle, diamond, plus, split, strips, wedge, wheel and wipe compose frames per their requirements with every option value.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/RevealTransitionTests.cs with display-list snapshots.

#### T20.20.04 — Seeded transitions

- Status: done
- Estimate: S
- Depends on: T20.20.02
- Spec: FR-ANI-517, FR-ANI-523, FR-ANI-524
- Files: src/PowerSharp.Rendering/Animation/Transitions/SeededTransitions.cs
- Done when: Dissolve, random bars and random compose deterministic frames from the seed.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/SeededTransitionTests.cs asserts identical output for equal seeds and coverage growth with progress.

#### T20.20.05 — Motion transitions

- Status: done
- Estimate: S
- Depends on: T20.20.01
- Spec: FR-ANI-513, FR-ANI-514, FR-ANI-521, FR-ANI-522
- Files: src/PowerSharp.Rendering/Animation/Transitions/MotionTransitions.cs
- Done when: Comb, cover, pull and push compose frames for every direction with the easing of FR-ANI-503.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MotionTransitionTests.cs.

#### T20.20.06 — Fade, cut, zoom and newsflash

- Status: done
- Estimate: S
- Depends on: T20.20.01
- Spec: FR-ANI-515, FR-ANI-518, FR-ANI-519, FR-ANI-530
- Files: src/PowerSharp.Rendering/Animation/Transitions/OpacityScaleTransitions.cs
- Done when: Fade (with and without through black), cut (with and without through black), zoom in and out, and newsflash compose frames per their requirements.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/OpacityScaleTransitionTests.cs.

#### T20.20.07 — Strip perspective technique

- Status: done
- Estimate: M
- Depends on: T20.20.01
- Spec: FR-ANI-505
- Files: src/PowerSharp.Rendering/Animation/Transitions/StripPerspective.cs
- Done when: A helper draws a page rotating about a horizontal or vertical axis as strips with perspective-derived affine transforms and cosine shading, with strip count and camera distance as parameters.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/StripPerspectiveTests.cs checks strip corners against an exact projection within 0.5 pt.

### S20.21 — Animation rendering contribution

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.18, S20.20, S24.01, S24.02, S24.03, S03.05, S38.05, S17.01, S18.23
- Spec: RR-ANI-001..016, FR-ANI-953
- Story: As an export developer, I want scene construction to draw a slide in any animated state, so that frames show visibility, motion, scale, rotation, opacity, color changes, filters and text builds.
- Acceptance criteria:
  1. Static rendering is unchanged when no animation state is given.
  2. Frames for P0 presets match reference frames.

#### T20.21.01 — Animation state in render options

- Status: done
- Estimate: S
- Depends on: none
- Spec: RR-ANI-001, RR-ANI-002, RR-ANI-015
- Files: src/PowerSharp.Rendering/Scene/RenderOptions.Animation.cs, src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.cs
- Done when: `RenderOptions.AnimationState` is honoured; hidden targets are skipped; absent targets and static renders are unchanged; rendering never mutates the presentation.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimatedSceneTests.cs compares static display lists with and without an empty state.

#### T20.21.02 — Animated transforms and opacity

- Status: done
- Estimate: M
- Depends on: T20.21.01
- Spec: RR-ANI-003, RR-ANI-004, RR-ANI-010
- Files: src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.Transforms.cs
- Done when: Scale, rotation and offset compose with declared transforms in the order of RR-ANI-003 (group members inherit), motion offsets convert from slide fractions, and opacity wraps the whole shape in one layer.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimatedTransformTests.cs with display-list snapshots.

#### T20.21.03 — Color overrides and dim

- Status: done
- Estimate: S
- Depends on: T20.21.01
- Spec: RR-ANI-005, RR-ANI-011
- Files: src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.Colors.cs
- Done when: Animated fill, line and text colors replace effective colors after theme resolution, and dim colors apply as observed.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimatedColorTests.cs.

#### T20.21.04 — Filter masks in scenes

- Status: done
- Estimate: S
- Depends on: T20.21.01, T20.20.02
- Spec: RR-ANI-006, RR-ANI-013
- Files: src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.Filters.cs
- Done when: Filter states render the shape in a masked layer (fade as opacity) using the shared mask library in the coordinates of RR-ANI-006.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimatedFilterTests.cs.

#### T20.21.05 — Text ranges and background targets

- Status: done
- Estimate: M
- Depends on: T20.21.01
- Spec: RR-ANI-007, RR-ANI-008
- Files: src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.Text.cs
- Done when: Only visible text ranges are drawn with full-text layout kept, per-range color and opacity apply, and background targets affect only fill, line and effects.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimatedTextTests.cs.

#### T20.21.06 — Chart and SmartArt element states

- Status: done
- Estimate: S
- Depends on: T20.21.01
- Spec: RR-ANI-009
- Files: src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.Graphics.cs
- Done when: Series, category and point states are handed to chart scene construction and node states to SmartArt scene construction as visibility and opacity.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimatedGraphicTests.cs.

#### T20.21.07 — Vision renders of animation positions

- Status: done
- Estimate: S
- Depends on: T20.21.02
- Spec: RR-ANI-014, FR-ANI-953
- Files: src/PowerSharp.Rendering/Agent/Vision/VisionRenderOptions.Animation.cs
- Done when: `VisionRenderOptions.AnimationPosition` renders a click step and offset, and marks show effect refs on animated shapes.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/AnimationVisionRenderTests.cs checks the mark map.

#### T20.21.08 — 3D-model effect fallback rendering

- Status: done
- Estimate: S
- Depends on: T20.21.02, T20.15.07, S24.05
- Spec: RR-ANI-016, FR-ANI-182
- Files: src/PowerSharp.Rendering/Scene/AnimatedSceneBuilder.Model3D.cs
- Done when: 3D-model effects render on the frame's poster or fallback picture: Arrive and Leave as fade with 80% scale, Turntable, Swing and Jump & Turn as the static poster, each reporting PS2018 once. (The names of the attributes of Leave are assumed to be those of Arrive: PowerPoint 2019 offers no way to make a file with Leave.)
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Model3DEffectRenderTests.cs with display-list snapshots and a recording diagnostics sink.

### S20.22 — PowerPoint 2010 and 2013 transition approximations

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S20.20
- Spec: FR-ANI-540..545, FR-ANI-560..562
- Story: As a web-export developer, I want 2D approximations of the p14 and p15 transitions, so that animated exports show recognizable versions of PowerPoint's dynamic transitions instead of a fade.
- Acceptance criteria:
  1. Each kind reports `Approximate` fidelity and reaches SSIM 0.75 against reference frames.
  2. Every option value (direction, pattern, inversion) changes the frames as observed.

#### T20.22.01 — Flash and Reveal

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-540, FR-ANI-541
- Files: src/PowerSharp.Rendering/Animation/Transitions/P14OpacityTransitions.cs
- Done when: Flash and Reveal (both directions, through black) compose frames per their requirements.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P14OpacityTransitionTests.cs.

#### T20.22.02 — Ripple and Honeycomb

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-542
- Files: src/PowerSharp.Rendering/Animation/Transitions/P14RingTransitions.cs
- Done when: Ripple from the center and four corners and Honeycomb with seeded hexagon order compose frames.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P14RingTransitionTests.cs.

#### T20.22.03 — Vortex, Shred and Glitter

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-543
- Files: src/PowerSharp.Rendering/Animation/Transitions/P14TileTransitions.cs
- Done when: Seeded tile breakups with every direction and pattern compose frames.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P14TileTransitionTests.cs.

#### T20.22.04 — Rotating-face transitions

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-ANI-544
- Files: src/PowerSharp.Rendering/Animation/Transitions/P14FaceTransitions.cs
- Done when: Switch, Flip, Cube, Box, Rotate, Orbit, Doors, Window and Ferris use the strip perspective helper with each kind's axis, direction and content-only flag.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P14FaceTransitionTests.cs.

#### T20.22.05 — Gallery, Conveyor, Pan, Warp and Flythrough

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-545
- Files: src/PowerSharp.Rendering/Animation/Transitions/P14MotionTransitions.cs
- Done when: The five kinds compose frames for every direction, with the flythrough bounce overshoot.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P14MotionTransitionTests.cs.

#### T20.22.06 — Fall Over, Drape, Curtains and Wind

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-560
- Files: src/PowerSharp.Rendering/Animation/Transitions/P15StripTransitions.cs
- Done when: The four presets compose strip-based frames honouring `invX` and `invY`.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P15StripTransitionTests.cs.

#### T20.22.07 — Prestige, Fracture and Crush

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-561
- Files: src/PowerSharp.Rendering/Animation/Transitions/P15TileTransitions.cs
- Done when: The three presets compose seeded tile frames honouring inversion flags.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P15TileTransitionTests.cs.

#### T20.22.08 — Peel Off, Page Curl, Airplane and Origami

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-ANI-562
- Files: src/PowerSharp.Rendering/Animation/Transitions/P15FoldTransitions.cs
- Done when: Fold-line approximations for Peel Off, Page Curl Single, Page Curl Double, Airplane and Origami compose frames.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/P15FoldTransitionTests.cs.

### S20.23 — Morph transition frames

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: S20.20, S20.26, S24.02, S24.03
- Spec: FR-ANI-570..575, FR-ANI-577
- Story: As a web-export developer, I want Morph rendered by matching and interpolating shapes between slides, so that decks built around Morph keep their motion in animated exports.
- Acceptance criteria:
  1. Matched shapes move, resize, rotate and recolor smoothly; unmatched shapes fade.
  2. Word and character granularity move matching text units.

#### T20.23.01 — Matched shape interpolation

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-571
- Files: src/PowerSharp.Rendering/Animation/Transitions/Morph/MorphInterpolator.cs
- Done when: Position, size, rotation (shorter arc), solid fill and line colors, line width and opacity interpolate with the easing of FR-ANI-571 for each matched pair.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MorphInterpolatorTests.cs.

#### T20.23.02 — Geometry interpolation and cross-fades

- Status: done
- Estimate: M
- Depends on: T20.23.01
- Spec: FR-ANI-572
- Files: src/PowerSharp.Rendering/Animation/Transitions/Morph/MorphGeometry.cs
- Done when: The outlines of matched shapes interpolate point by point as in FR-ANI-572; geometries whose paths do not correspond cross-fade inside the interpolated bounds.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MorphGeometryTests.cs.

#### T20.23.03 — Picture interpolation

- Status: done
- Estimate: S
- Depends on: T20.23.01
- Spec: FR-ANI-573
- Files: src/PowerSharp.Rendering/Animation/Transitions/Morph/MorphPictures.cs
- Done when: Same-image pictures interpolate crop rectangles; different images cross-fade.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MorphPictureTests.cs.

#### T20.23.04 — Text by word and by character

- Status: done
- Estimate: L
- Depends on: T20.23.01
- Spec: FR-ANI-574
- Files: src/PowerSharp.Rendering/Animation/Transitions/Morph/MorphText.cs
- Done when: By-object text cross-fades; by-word and by-character granularity match equal units in any order (FR-ANI-574) and move them between laid-out positions with unmatched units fading.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MorphTextTests.cs.

#### T20.23.05 — Frame composition

- Status: done
- Estimate: S
- Depends on: T20.23.02, T20.23.03
- Spec: FR-ANI-575
- Files: src/PowerSharp.Rendering/Animation/Transitions/Morph/MorphComposer.cs
- Done when: Unmatched shapes fade, backgrounds cross-fade and drawing follows the incoming z-order with fading-out shapes beneath; `GetFidelity(Morph)` reports `Approximate`.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MorphComposerTests.cs.

#### T20.23.06 — Morph between 3D-model frames

- Status: done
- Estimate: S
- Depends on: T20.23.01, T20.21.08
- Spec: FR-ANI-577
- Files: src/PowerSharp.Rendering/Animation/Transitions/Morph/MorphModel3D.cs, corpus file morph-model3d (group team-authored, in the corpus store)
- Done when: Matched 3D-model frames interpolate position, size and rotation and cross-fade their posters, with PS2018 for orientation and camera changes; the team file made in current PowerPoint round-trips and renders.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/Transitions/MorphModel3DTests.cs.

### S20.24 — AI surface: DeckView fields and refs

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.11, S20.02, S38.01, T38.02.05, T38.02.08
- Spec: FR-ANI-900..905, FR-ANI-910, FR-ANI-911, FR-ANI-955
- Story: As an AI agent, I want animations and transitions described compactly with refs, so that I can understand and target them without reading XML.
- Acceptance criteria:
  1. `Describe` at `Full` lists every effect and transition with refs, deterministically.
  2. Effect, node and transition refs parse, format and resolve.

#### T20.24.01 — Full-level animation and transition fields

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-900, FR-ANI-901, FR-ANI-902
- Files: src/PowerSharp/Agent/Views/AnimationViewBuilder.cs, src/PowerSharp/Agent/Views/AnimationViewContracts.cs
- Done when: The fields of chapter 20 §12.1 are emitted through source-generated contracts with catalog names, custom markers and data-field placement of file-derived names.
- Tests: tests/PowerSharp.Tests/Agent/Views/AnimationViewTests.cs.

#### T20.24.02 — Outline fields and budgeting

- Status: done
- Estimate: S
- Depends on: T20.24.01
- Spec: FR-ANI-903
- Files: src/PowerSharp/Agent/Views/AnimationViewBuilder.Outline.cs
- Done when: `transition` and `effectCount` are emitted at `Outline` (pending chapter 38 adoption) and animation details are dropped before text content under a token budget.
- Tests: tests/PowerSharp.Tests/Agent/Views/AnimationViewBudgetTests.cs.

#### T20.24.03 — Prompt text lines

- Status: done
- Estimate: S
- Depends on: T20.24.01
- Spec: FR-ANI-904
- Files: src/PowerSharp/Agent/Views/AnimationPromptText.cs
- Done when: `ToPromptText()` renders one line per effect and one per transition in the format of chapter 20 §12.1.
- Tests: tests/PowerSharp.Tests/Agent/Views/AnimationPromptTextTests.cs.

#### T20.24.04 — Ref steps for timing and transitions

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-910, FR-ANI-911
- Files: src/PowerSharp/Agent/Refs/AnimationRefSteps.cs
- Done when: `timing`, `main`, `interactive:n`, `effect:n`, `node:id` and `transition` steps parse, format and resolve to effects, nodes and transitions, with `RefError` naming the nearest ancestor.
- Tests: tests/PowerSharp.Tests/Agent/Refs/AnimationRefTests.cs round-trips every step form.

#### T20.24.05 — DeckView snapshots for animated decks

- Status: done
- Estimate: S
- Depends on: T20.24.03
- Spec: FR-ANI-900, TR-AIX-001
- Files: tests/PowerSharp.Tests/Agent/Views/Snapshots/AnimationViewSnapshotTests.animation_*.txt
- Done when: Golden decks with effects of every class, interactive sequences, builds and every transition family have reviewed `Full` and `Outline` snapshots.
- Tests: tests/PowerSharp.Tests/Agent/Views/AnimationViewSnapshotTests.cs.

#### T20.24.06 — Appear and hide steps in DeckView

- Status: done
- Estimate: S
- Depends on: T20.24.01
- Spec: FR-ANI-905
- Files: src/PowerSharp/Agent/Views/AnimationStepSummary.cs
- Done when: `Full` views give each animated shape `appearsAtStep` and `hiddenAtStep` computed in the core package from the sequence structure.
- Tests: tests/PowerSharp.Tests/Agent/Views/AnimationStepSummaryTests.cs, cross-checked against engine step states in tests/PowerSharp.Rendering.Tests/Animation/StepSummaryAgreementTests.cs.

#### T20.24.07 — Click-step sheets for vision

- Status: done
- Estimate: S
- Depends on: T20.21.07, T20.19.08
- Spec: FR-ANI-955
- Files: src/PowerSharp.Rendering/Agent/Vision/StepSheetRenderer.cs
- Done when: `RenderStepSheet(slide, options)` renders every settled click step in one contact sheet with step labels and per-cell mark maps within the vision pixel budget.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Vision/StepSheetTests.cs checks layout, labels, budget and mark maps.

### S20.25 — AI surface: animation and transition operations

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.24, S20.12, S20.13, S38.03
- Spec: FR-ANI-920..930, FR-ANI-940
- Story: As an AI agent, I want validated operations to add, change, move and remove animations and transitions, so that I can animate decks with the same power as the typed API.
- Acceptance criteria:
  1. Every operation of chapter 20 §12.3 validates, applies atomically, supports dry run and rolls back.
  2. Errors carry the PSA20xx codes with expected values and hints.

#### T20.25.01 — setAnimation

- Status: done
- Estimate: L
- Depends on: none
- Spec: FR-ANI-920, FR-ANI-921, FR-ANI-922
- Files: src/PowerSharp/Agent/Operations/Animation/SetAnimationOperation.cs, src/PowerSharp/Agent/Operations/Animation/SetAnimationValidator.cs
- Done when: All parameters of `setAnimation` validate and apply through the facade, including builds producing one effect per element, ambiguous names reporting candidates and `replace`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/SetAnimationOperationTests.cs covers valid apply, each error code, dry run and rollback (TR-AIX-002).

#### T20.25.02 — removeAnimation, moveAnimation and clearAnimations

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-923
- Files: src/PowerSharp/Agent/Operations/Animation/RemoveAnimationOperation.cs, src/PowerSharp/Agent/Operations/Animation/MoveAnimationOperation.cs, src/PowerSharp/Agent/Operations/Animation/ClearAnimationsOperation.cs
- Done when: The three operations apply with guards and report deleted and created refs.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/AnimationEditOperationTests.cs.

#### T20.25.03 — setAnimationTiming and setTextBuild

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-924
- Files: src/PowerSharp/Agent/Operations/Animation/SetAnimationTimingOperation.cs, src/PowerSharp/Agent/Operations/Animation/SetTextBuildOperation.cs
- Done when: Both operations apply all their parameters with range validation and report changed refs.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/AnimationTimingOperationTests.cs.

#### T20.25.04 — setMotionPath

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-925
- Files: src/PowerSharp/Agent/Operations/Animation/SetMotionPathOperation.cs
- Done when: Preset and custom paths apply to path effects or create custom path effects on shapes, with syntax and limit validation.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/SetMotionPathOperationTests.cs.

#### T20.25.05 — setEffectBehaviors and normalizeTiming

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-926, FR-ANI-928
- Files: src/PowerSharp/Agent/Operations/Animation/SetEffectBehaviorsOperation.cs, src/PowerSharp/Agent/Operations/Animation/NormalizeTimingOperation.cs
- Done when: Custom behaviors of every kind can be set by operation with validation, and `normalizeTiming` reports whether normalization succeeded.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/CustomBehaviorOperationTests.cs.

#### T20.25.06 — Transition operations

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-927
- Files: src/PowerSharp/Agent/Operations/Animation/SetTransitionOperation.cs, src/PowerSharp/Agent/Operations/Animation/RemoveTransitionOperation.cs, src/PowerSharp/Agent/Operations/Animation/ApplyTransitionToAllOperation.cs
- Done when: `setTransition` handles every kind and option family, sounds and advance settings for listed slides or all; the other two operations apply as specified.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/TransitionOperationTests.cs.

#### T20.25.07 — Error codes and schema enumerations

- Status: done
- Estimate: S
- Depends on: T20.25.01, T20.25.06
- Spec: FR-ANI-929, FR-ANI-930
- Files: src/PowerSharp/Agent/Operations/Animation/AnimationErrorCodes.cs, src/PowerSharp/Agent/Schema/AnimationSchemaEnums.cs
- Done when: PSA2001..2017 are registered with messages and hints; operation schemas enumerate preset names, subtype names, intents, transition kinds and option families from the catalog at build time.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/AnimationSchemaTests.cs validates unknown names fail at schema validation.

#### T20.25.08 — animateIntent

- Status: done
- Estimate: S
- Depends on: T20.25.01
- Spec: FR-ANI-940
- Files: src/PowerSharp/Agent/Operations/Animation/AnimateIntentOperation.cs
- Done when: `animateIntent` validates intent and target, applies the expansion as one atomic batch through `AnimationIntents`, and returns created refs, `expansion` and `intentTableVersion`, identically under dry run.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/AnimateIntentOperationTests.cs covers each intent, PSA2017, PSA2003, dry run and rollback.

### S20.26 — AI surface: animation lint rules

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.24, S20.19, S38.04
- Spec: FR-ANI-950..952, FR-ANI-570, FR-ANI-576, FR-ANI-954
- Story: As an AI agent, I want findings about excessive, broken, inaccessible or inconsistent animation with ready-to-apply fixes, so that I can check and repair the decks I animate.
- Acceptance criteria:
  1. PSL2001 to PSL2013 report with the default thresholds of chapter 20 §12.4 and are configurable.
  2. Suggested operations clear or reduce each finding.

#### T20.26.01 — Count and duration rules

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-950
- Files: src/PowerSharp/Agent/Lint/Animation/AnimationVolumeRules.cs
- Done when: PSL2001 (effects per slide), PSL2002 (timed length and click steps) and PSL2012 (very short or long durations) report with configurable thresholds.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Animation/AnimationVolumeRuleTests.cs.

#### T20.26.02 — Transition consistency and reading time

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ANI-950, FR-ANI-952
- Files: src/PowerSharp/Agent/Lint/Animation/TransitionRules.cs
- Done when: PSL2003 (distinct kinds and mixed slides) and PSL2004 (auto-advance below words ÷ 3 per second + 2 s) report with suggested `applyTransitionToAll` and `setTransition` operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Animation/TransitionRuleTests.cs.

#### T20.26.03 — Structural rules

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-950, FR-ANI-952
- Files: src/PowerSharp/Agent/Lint/Animation/AnimationStructureRules.cs
- Done when: PSL2005 (dangling targets), PSL2008 (exit before entrance, double entrance), PSL2009 (hidden targets), PSL2010 (invisible trigger shapes) and PSL2013 (endless repeats with auto-advance, looping sounds) report with their suggested operations.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Animation/AnimationStructureRuleTests.cs.

#### T20.26.04 — Morph matcher and PSL2007

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-570, FR-ANI-576, FR-ANI-950
- Files: src/PowerSharp/Animation/Morph/MorphMatcher.cs, src/PowerSharp/Agent/Lint/Animation/MorphRule.cs
- Done when: `MorphMatcher.Match` pairs shapes in the order of FR-ANI-570 without rendering; PSL2007 reports Morph slides without matches or without a previous slide and suggests a fade.
- Tests: tests/PowerSharp.Tests/Animation/MorphMatcherTests.cs and tests/PowerSharp.Tests/Agent/Lint/Animation/MorphRuleTests.cs.

#### T20.26.05 — Rendering rules: flashing and off-slide motion

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-ANI-950, FR-ANI-951
- Files: src/PowerSharp.Rendering/Agent/Lint/Animation/FlashRule.cs, src/PowerSharp.Rendering/Agent/Lint/Animation/OffSlideMotionRule.cs
- Done when: PSL2006 computes flash frequency from evaluated opacity, visibility and luminance changes over 1 s windows for targets above 25% of the slide area; PSL2011 samples evaluated frames for shapes more than 10% outside the slide.
- Tests: tests/PowerSharp.Rendering.Tests/Agent/Lint/Animation/AnimationRenderingRuleTests.cs with flashing and safe fixtures.

#### T20.26.06 — Suggested fixes verification

- Status: done
- Estimate: S
- Depends on: T20.26.01, T20.26.02, T20.26.03, T20.26.05
- Spec: FR-ANI-952, TR-ANI-011
- Files: tests/PowerSharp.Tests/Agent/Lint/Animation/AnimationLintFixTests.cs
- Done when: For each rule's positive fixture, applying the suggested operations clears or reduces the finding.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Animation/AnimationLintFixTests.cs.

#### T20.26.07 — Reading-order rule PSL2014

- Status: done
- Estimate: S
- Depends on: T20.26.03
- Spec: FR-ANI-954
- Files: src/PowerSharp/Agent/Lint/Animation/ReadingOrderRule.cs
- Done when: PSL2014 compares main-sequence entrance order of text shapes with the reading order used by PSL3811 and suggests the `moveAnimation` operations that restore it.
- Tests: tests/PowerSharp.Tests/Agent/Lint/Animation/ReadingOrderRuleTests.cs with matching and mismatching fixtures and fix verification.

### S20.27 — Round-trip, conformance and fuzz tests

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.01, S20.02, T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.03, S36.05, S36.06
- Spec: TR-ANI-001..005, TR-ANI-009, TR-ANI-014
- Story: As a maintainer, I want corpus round-trips, schema validation, PowerPoint checks, fuzzing and editing-invariant suites for animation, so that regressions in timing and transitions are caught before release.
- Acceptance criteria:
  1. The suites run in CI (round-trip and schema on every PR, fuzzing nightly).
  2. The PowerPoint check is recorded for each release candidate.

#### T20.27.01 — Animation corpus manifest

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-ANI-001
- Files: corpus/animation/manifest.json, corpus/animation/README.md
- Done when: Every team-created animation and transition file is listed with provenance, license (team-created) and the features it exercises; the corpus pipeline indexes it.
- Tests: tests/PowerSharp.Conformance/Animation/CorpusManifestTests.cs asserts every file is listed and every listed feature is exercised.

#### T20.27.02 — Round-trip suite

- Status: done
- Estimate: S
- Depends on: T20.27.01
- Spec: TR-ANI-002
- Files: tests/PowerSharp.Conformance/Animation/AnimationRoundTripSuite.cs
- Done when: The round-trip harness runs over the animation corpus comparing `p:timing` and `p:transition` semantically and reports per-file differences.
- Tests: tests/PowerSharp.Conformance/Animation/AnimationRoundTripSuite.cs.

#### T20.27.03 — Schema validation of written markup

- Status: done
- Estimate: S
- Depends on: T20.27.01
- Spec: TR-ANI-003
- Files: tests/PowerSharp.Conformance/Animation/AnimationSchemaValidationTests.cs
- Done when: Saved corpus files and generated decks validate against the Transitional schema and the [MS-PPTX] extension schemas.
- Tests: tests/PowerSharp.Conformance/Animation/AnimationSchemaValidationTests.cs.

#### T20.27.04 — PowerPoint open check

- Status: done
- Estimate: S
- Depends on: T20.27.02
- Spec: TR-ANI-004, TR-ANI-005
- Files: docs/testing/animation-powerpoint-check.md, tools/PowerPointCheck/Check-Animations.ps1, tests/PowerSharp.Integration.Tests/Animation/GenerateCheckDecks.cs, tests/PowerSharp.Integration.Tests/Animation/CheckDecks.cs
- Done when: A generator writes decks with every P0 preset, transition kind and build kind; the documented manual procedure on the Windows reference runner records no repair prompt and the expected animation pane entries.
- Tests: Manual check record per release; generator covered by tests/PowerSharp.Integration.Tests/Animation/GenerateCheckDecks.cs.

#### T20.27.05 — Fuzz targets

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-ANI-009, FR-ANI-812
- Files: fuzz/PowerSharp.Fuzz/Targets/AnimationTargets.cs (`animation-timing`, `animation-filter`), fuzz/PowerSharp.Fuzz/Targets/ExpressionTargets.cs (`animation-formula`, `motion-path`), fuzz/seeds/animation-timing/, fuzz/seeds/animation-filter/
- Done when: Four fuzz targets with corpus-derived seeds run in the nightly budget with no crash, hang or limit violation.
- Tests: Nightly fuzz job report; fuzz/PowerSharp.Fuzz.Tests/AnimationTargetTests.cs; regression inputs added to fuzz/regressions/ and tests/PowerSharp.Tests/Animation/FuzzRegressionTests.cs.

#### T20.27.06 — Editing invariant suite

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-ANI-014
- Files: tests/PowerSharp.Integration.Tests/Animation/EditingInvariantSuite.cs
- Done when: Shape deletion, slide cloning, cross-presentation import, ID repair, grouping and paragraph deletion scenarios run over animated corpus decks and the saved results validate and reload with consistent timing.
- Tests: tests/PowerSharp.Integration.Tests/Animation/EditingInvariantSuite.cs.

### S20.28 — Visual and frame tests

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.03, S20.21, S36.04
- Spec: TR-ANI-006, TR-ANI-007, TR-ANI-008, TR-ANI-013
- Story: As a maintainer, I want golden states, reference-frame comparisons and cross-platform determinism checks, so that animated output stays faithful and identical everywhere.
- Acceptance criteria:
  1. P0 presets and Exact transition kinds meet the SSIM thresholds of TR-ANI-008.
  2. State and display-list hashes are identical on every Tier 1 RID.

#### T20.28.01 — Reference frame capture

- Status: done
- Estimate: M
- Depends on: none
- Spec: TR-ANI-008
- Files: docs/testing/animation-reference-frames.md, corpus/animation/frames/, tools/VideoFrames/VideoFrames.cs, tests/PowerSharp.Rendering.Tests/Animation/ReferenceFrames.cs
- Done when: The team exports corpus decks to video from PowerPoint, extracts frames at the progress points of TR-ANI-008 with a documented tool chain, and stores them with provenance.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/ReferenceFrameManifestTests.cs asserts each reference has provenance.

#### T20.28.02 — Golden state snapshots

- Status: done
- Estimate: S
- Depends on: none
- Spec: TR-ANI-006, TR-ANI-007
- Files: tests/PowerSharp.Rendering.Tests/Animation/Snapshots/, tests/PowerSharp.Rendering.Tests/Animation/StateSnapshotWriter.cs
- Done when: A stable text serializer for `SlideAnimationState` exists and golden states for every P0 preset at five progress points are reviewed and committed.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/PresetStateSnapshotTests.cs.

#### T20.28.03 — Preset frame comparisons

- Status: done
- Estimate: M
- Depends on: T20.28.01
- Spec: TR-ANI-008
- Files: tests/PowerSharp.Rendering.Tests/Animation/PresetFrameTests.cs
- Done when: Rendered frames of P0 presets reach SSIM 0.90 against the references, with per-preset results in the visual report.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/PresetFrameTests.cs.

#### T20.28.04 — Transition frame comparisons

- Status: done
- Estimate: M
- Depends on: T20.28.01
- Spec: TR-ANI-008
- Files: tests/PowerSharp.Rendering.Tests/Animation/TransitionFrameTests.cs
- Done when: Frames of every Exact kind reach SSIM 0.90 and Approximate kinds 0.75 against the references; calibrated parameters are recorded in code with the measured scores.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/TransitionFrameTests.cs.

#### T20.28.05 — Cross-platform determinism

- Status: done
- Estimate: S
- Depends on: T20.28.02
- Spec: TR-ANI-013, NFR-ANI-007
- Files: tests/PowerSharp.Rendering.Tests/Animation/DeterminismTests.cs (the job "test" of .github/workflows/ci.yml already runs it on every Tier 1 RID)
- Done when: CI computes state hashes and composed display-list hashes for the corpus on every Tier 1 RID and fails on any difference from the committed hashes.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/DeterminismTests.cs.

### S20.29 — Performance

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.03, S20.09
- Spec: NFR-ANI-001..009, TR-ANI-012
- Story: As a server developer, I want animation reading, writing, evaluation and transition composition within fixed budgets, so that decks with heavy animation convert and export as fast as plain ones.
- Acceptance criteria:
  1. Benchmarks cover NFR-ANI-001..006 and run nightly with trend storage.
  2. Thread-safety and AOT checks pass.

#### T20.29.01 — Read and write benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-ANI-001, NFR-ANI-002, TR-ANI-012
- Files: benchmarks/PowerSharp.Benchmarks/Animation/TimingReadWriteBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Animation/AnimationBenchmarkDeck.cs, tests/PowerSharp.Rendering.Tests/Benchmarks/AnimationBenchmarkTests.cs
- Done when: Benchmarks read and write a 200-effect slide and report time and allocations against the budgets.
- Tests: Nightly benchmark report; budget assertions in tests/PowerSharp.Tests/Animation/TimingBudgetSmokeTests.cs.

#### T20.29.02 — Engine benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-ANI-003, NFR-ANI-004
- Files: benchmarks/PowerSharp.Benchmarks/Animation/TimelineBenchmarks.cs
- Done when: Benchmarks cover compile, evaluate and 30-second enumeration at 30 fps against the budgets.
- Tests: Nightly benchmark report.

#### T20.29.03 — Transition and catalog benchmarks

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-ANI-005, NFR-ANI-006
- Files: benchmarks/PowerSharp.Benchmarks/Animation/TransitionBenchmarks.cs
- Done when: Benchmarks cover composition of every kind and catalog initialization against the budgets.
- Tests: Nightly benchmark report.

#### T20.29.04 — Concurrent evaluation stress test

- Status: done
- Estimate: S
- Depends on: none
- Spec: NFR-ANI-008
- Files: tests/PowerSharp.Rendering.Tests/Animation/ConcurrentEvaluationTests.cs
- Done when: Eight threads evaluate one compiled timeline at random positions and match single-threaded results.
- Tests: tests/PowerSharp.Rendering.Tests/Animation/ConcurrentEvaluationTests.cs.

#### T20.29.05 — AOT and trimming check

- Status: done
- Estimate: XS
- Depends on: none
- Spec: NFR-ANI-009
- Files: tests/PowerSharp.Aot.Smoke/AnimationSmoke.cs
- Done when: The AOT smoke app loads an animated deck, adds an effect and a transition, evaluates frames and saves, with zero trim or AOT warnings.
- Tests: CI AOT publish and run.

#### T20.29.06 — Read timing within its budget

- Status: review (2.86 to 3.02 ms on a computer of class R3; the time on R1 decides)
- Estimate: M
- Depends on: none
- Spec: NFR-ANI-001
- Files: src/PowerSharp/Formats/Pptx/Animation/TimingReader.cs, src/PowerSharp/Formats/Pptx/Animation/TimingReadContext.cs
- Done when: Reading the 200-effect slide of T20.29.01 meets the time budget of 3 ms (8.2 ms measured on 2026-12-24; the allocations are within budget) by reading the timing from the bytes of the part, without a copy through `XmlReader` and `XmlWriter` and a second parse, and every animation deck of the corpus reads as before.
- Tests: tests/PowerSharp.Tests/Animation/TimingBudgetSmokeTests.cs asserts the allocation budget; the benchmark of T20.29.01 reports the time.

#### T20.29.07 — Write timing within its budget

- Status: done
- Estimate: M
- Depends on: none
- Spec: NFR-ANI-002
- Files: src/PowerSharp/Formats/Pptx/Animation/TimingWriter.cs, src/PowerSharp/Formats/Pptx/Animation/TimingMerge.cs
- Done when: Writing builds the timing tree once and streams it, and meets the time budget of 2 ms (3.7 ms measured on 2026-12-24; the allocations are within budget); the bytes written for the animation decks of the corpus do not change.
- Tests: tests/PowerSharp.Tests/Animation/TimingBudgetSmokeTests.cs asserts the allocation budget; the conformance round trips of the animation decks pass.

#### T20.29.08 — Compile timelines within the budget

- Status: done
- Estimate: M
- Depends on: none
- Spec: NFR-ANI-003
- Files: src/PowerSharp/Animation/Timeline/SlideTimeline.cs
- Done when: `SlideTimeline.Compile` of the 200-effect slide meets its time budget (measured on 2026-12-23: 16.6 ms for a budget of 5 ms) with the same evaluated states.
- Tests: The benchmark of T20.29.02 reports the time; tests/PowerSharp.Rendering.Tests/Animation/DeterminismTests.cs keeps its hashes.

### S20.30 — Documentation and samples

- Status: todo
- Milestone: M4
- Priority: P1
- Depends on: S20.11, S20.02, S20.03
- Spec: FR-ARC-091, FR-AIX-091, FR-AIX-092, IR-ANI-001..008
- Story: As a developer or agent, I want concepts, samples and code catalogs for animation and transitions, so that I can use the API, operations and lint without reading the spec.
- Acceptance criteria:
  1. Conceptual docs and samples cover the persona tasks of spec 00 §4 that involve animation.
  2. Every PS20xx, PSA20xx and PSL20xx code has a catalog entry with remediation text.

#### T20.30.01 — Conceptual documentation

- Status: done
- Estimate: M
- Depends on: none
- Spec: IR-ANI-001..008, FR-ARC-091
- Files: docs/animation/overview.md, docs/animation/timing-tree.md, docs/animation/presets.md, docs/animation/transitions.md
- Done when: The documents explain the raw tree versus the facade, canonical structure, presets and provenance, builds, the engine and transitions with code snippets that compile in the docs test project.
- Tests: tests/PowerSharp.Rendering.Tests/Docs/AnimationGuideSnippets.cs compiles and runs the snippets.

#### T20.30.02 — Samples

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-ARC-091
- Files: samples/Animation/BuildBullets/Program.cs, samples/Animation/ChartBySeries/Program.cs, samples/Animation/DeckTransitions/Program.cs, samples/Animation/ExportFrames/Program.cs
- Done when: Four samples build in CI: bullets by paragraph, chart by series, deck-wide transitions, and frame enumeration to PNG files.
- Tests: `powersharp-eng run-samples` compares what each sample prints; tests/PowerSharp.Samples.Tests/AnimationSampleTests.cs checks its output files.

#### T20.30.03 — Diagnostic, error and lint catalog entries

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-AIX-091
- Files: docs/agents/codes/PS20xx.md, docs/agents/codes/PSA20xx.md, docs/agents/codes/PSL20xx.md
- Done when: Every code of chapter 20 sections 8.1, 12.3 and 12.4 has an entry with meaning, example and remediation.
- Tests: tests/PowerSharp.Tests/Docs/TextCodeCatalogTests.cs finds an entry for every registered code.

#### T20.30.04 — Agent documentation

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-AIX-092
- Files: docs/agents/operations/animation.md
- Done when: Agent-facing examples for every animation and transition operation (request, result, typical errors) are written and included in the generated `llms-full.txt`.
- Tests: tests/PowerSharp.Tests/Agent/Operations/Animation/AnimationOperationDocsTests.cs applies every example; the llms generation check in CI includes the new section.






