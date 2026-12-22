# API review: timing model (T20.01.04, T20.06, T20.09.05)

Scope: the public types of `PowerSharp.Animation` for the timing tree of spec 20 sections 3.1 to 3.6, checked on 2026-12-22 against API1 to API12 ([spec 01](../../spec/01-architecture.md) section 12) and IR-ANI-001 to 008 ([spec 20](../../spec/20-animation-transitions.md)). Transitions are in `PowerSharp.Transitions` and follow the same rules. This is the review of the author; the owner of the API still has to approve it.

| Rule | Result |
|---|---|
| API1 | Met. |
| API2 | Met. `TimeNode.Timing`, `Children`, `Builds` and the condition lists are never null. |
| API3, IR-ANI-002 | Met. `TimeNode`, `BehaviorNode`, `BuildEntry`, `AnimationTarget` and `ShapeSubTarget` are abstract; every concrete class or record is sealed. |
| API4, IR-ANI-004 | Met. Lists are changed through their methods; no list can be replaced. |
| API5, IR-ANI-003 | Met. `TimeValue`, `Ratio`, `Angle` and `SlidePoint`. `FloatVariant` holds a plain number, because the unit depends on the attribute. |
| API6, API7 | Nothing in scope: no long operation and no binary input. Sounds are `BlobId` values from `Presentation.Media`. |
| API8, IR-ANI-006 | Met for `TimeCondition`, targets, keyframes and iterations: immutable records that check their values. |
| API9 | Met; the compiler enforces it. |
| API10 | Met: `PublicAPI.Unshipped.txt`. |
| API11, IR-ANI-008 | To be decided, see below. |
| API12, IR-ANI-007 | Met. Colors are `ColorSpec`. |
| IR-ANI-001 | Met. |
| IR-ANI-005 | Met as narrowed, see below. The enums of the nodes and behaviors have `Unknown`; those of builds, sub-targets, `IterationUnit`, `RuntimeNode`, `PreviousAction` and `NextAction` do not. |

## Points to decide

The coordinator accepted the four defaults on 2026-12-22; the owner of the API still has to.

1. `[EditorBrowsable(Advanced)]` on the raw tree (IR-ANI-008). Set with the effect API (S20.11): `SlideTiming.Root`, `SlideTiming.Builds` and `PresetTemplate` have it, which are the ways into the tree and the expansion. `AnimationEffect.Node` and `Behaviors` stay visible, because a custom effect is changed through them.
2. `SlideTiming.IsReadOnly` is public. A timing over the limits of spec 20 section 11 is kept as it was read, and its root cannot be used. Default: keep the property, so that a caller can ask before an `InvalidOperationException` tells.
3. Content that the model does not know stays with the node and is not listed in `Preserved`. Default: keep it so; list it when a user needs to see it.
4. Enums without `Unknown` (IR-ANI-005). An unknown token of these gives PS2003 and no value in the model (or no sub-target, when the token is required), and the text of the file is written again. Default: keep it so, which is what PS2003 describes, and limit IR-ANI-005 to the enums whose value decides what an effect is; otherwise add `Unknown` and the raw token before 1.0.
5. `AnimationTarget.Resolve(SlideBase)` returns a `TargetResolution` with a `Status`, a `Problem` in words and the parts that were found, instead of null or an exception. Default: keep it; a caller that repairs targets needs to know which part is missing.
6. `SlideTiming.GetCanonicalReport()` is a method beside the property `IsCanonical`, because it walks the tree. `CanonicalReport` has the first node and one reason. Default: keep it; list all nodes only when `Normalize()` (T20.11.07) needs them.
7. `Presentation.MediaTimingService` has the service of the library from the start and takes null. Default: keep it, so that `MediaFrame.Playback` works without a setup.
