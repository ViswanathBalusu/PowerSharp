# API review: timeline engine (T20.03.03)

Scope: the public types of the timeline engine in `PowerSharp.Animation` (spec 20 section 3.9), checked on 2026-12-22 against API1 to API12 ([spec 01](../../spec/01-architecture.md) section 12) and IR-ANI-001 to 008 ([spec 20](../../spec/20-animation-transitions.md)). `TransitionComposer`, `TransitionComposeOptions` and `TransitionFidelity` of `PowerSharp.Rendering.Animation` were added to the review on 2026-12-23. This is the review of the author; the owner of the API still has to approve it.

| Rule | Result |
|---|---|
| IR-ANI-001 | Changed: the engine is in the core assembly, because the agent interface, HTML and video need it and it draws nothing. `TransitionComposer` stays with the renderer; it is static, keeps no state and returns immutable display lists, so it can be used from several threads. |
| API2 | Met. No list or dictionary is null; "not changed" is null for `Colors`, `Filter`, `Background` and `ZoomContents`. |
| API3, IR-ANI-002 | Met. `AnimatedState` is abstract; every other class or record is sealed. |
| API5, IR-ANI-003 | Met. `SlidePoint` for offsets, `Angle` for rotation, `TimeSpan` for times and `TimeValue` where a time can be indefinite. |
| API6 | Met. Frames are made while they are read and take a `CancellationToken`; the other calls are short. |
| API8, IR-ANI-006 | Met. `SlideTimeline` and every state, event, frame and explanation are immutable. |
| API9, API10 | Met; the compiler and the analyzer of the public API enforce them. |
| API12 | Met. Colors of a state are resolved `Rgba32`, because a mixture of two theme colors has no name. |
| NFR-ANI-008 | Met. `SlideTimeline` can be used from several threads at once, which its documentation says; a test evaluates it in parallel. |

## Differences from the sketch

1. `TargetAnimationState`, `TextRangeState`, `ElementAnimationState` and `BackgroundAnimationState` share the base `AnimatedState`, so that a renderer handles a shape, a letter, a bar of a chart and the shape without its text in one way.
2. Offsets are fractions of the slide and not points, as in motion paths.
3. `OtherAttributes` has the name of the attribute as key and an `AnimatedValue` instead of `object`.
4. Options are records with init-only properties, as everywhere.
5. `AnimationFrame.End` tells in the last frame why the frames end, how many clicks remain and whether an endless effect was cut.
6. `SlideAnimationState.RunningEffects` and `LooksLike` are additions: which effects run, and whether two states draw the same.
7. `SlideTimeline.ReducedMotion` lists what was replaced for reduced motion.

## Points to decide

1. After any change of the presentation every call throws `InvalidOperationException` (FR-ANI-400), also when the change was on another slide. Default: keep it; compiling a slide is cheap.
2. A step without an end reports an indefinite duration, while `GetStepStates` and the start of the next step take the moment ten seconds after the endless content started. Default: keep both, as documented on the members.
