# Timeline engine

`SlideTimeline.Compile(slide)` turns the timing tree of a slide into an immutable graph, and `Evaluate` returns how every animated shape looks after a number of clicks and at a time after the last one. The engine is in the core library (`src/PowerSharp/Animation/Timeline`), draws nothing, has no clock and gives the same result on every run. The rules come from [spec 20](../spec/20-animation-transitions.md) section 6.5, ECMA-376-1:2016 section 19.5 and SMIL 3.0; where files that PowerPoint made show something else, the files win.

```csharp
var timeline = SlideTimeline.Compile(slide);
SlideAnimationState state = timeline.Evaluate(new TimelinePosition(Step: 2, TimeSpan.FromMilliseconds(250)));
bool visible = !state.Shapes.TryGetValue(shapeId, out TargetAnimationState? look) || look.IsVisible;
IReadOnlyList<SlideAnimationState> pages = timeline.GetStepStates();   // one settled state for step 0 and each click
AnimationExplanation why = timeline.Explain(shapeId, state.Position);  // which behavior gave which value
foreach (AnimationFrame frame in timeline.EnumerateFrames()) { }        // frames for a video
```

A state says how a shape differs from its declared look. Offsets are fractions of the slide, scales go about the center of the shape, rotation comes on top of the rotation of the shape, and opacity multiplies. A shape that no effect names is not in `Shapes`.

## What of SMIL 3.0 is evaluated

| Feature | How |
|---|---|
| `par`, `seq`, `excl` | Yes. `concurrent`, `prevAc` and `nextAc="seek"` of sequences too: a click during a step ends the step at once and leaves its end values. |
| Begin and end conditions | Delays, `begin`, `end`, `onBegin` and `onEnd` of a node, the next click, clicks on shapes and media bookmarks. The earliest condition wins. |
| `dur`, `endSync`, `repeatCount`, `repeatDur`, `autoRev` | Yes. A container without a duration takes as long as its children. |
| `accel`, `decel`, `spd` | Yes, applied after auto-reverse. The speed changes along half a wave of the cosine, as PowerPoint does it, and not evenly as in SMIL. |
| `tmFilter` | Straight lines between its pairs of time and progress, applied after the acceleration. |
| `fill` | `remove` gives the value back; `hold`, `freeze` and `transition` keep it. |
| `restart` | `always`, `whenNotActive`, `never`. |
| Composition | The later begin wins, then the later node in the file. `sum` adds, `mult` multiplies, `base` and `repl` replace. `accumulate="always"` adds up over repetitions. |
| `calcmode` | `discrete`, `lin` and `fmla`; formulas are those of [the formula reader](../spec/20-animation-transitions.md), and `rand` gives a fixed sequence for each node and repetition. |
| `iterate` | By word and by letter, forward and backward, with the units that PowerPoint counts. |

## Measured in PowerPoint

On 2026-12-22 PowerPoint 16.0 (build 20625, Office 2019) exported two decks as video (540 lines, 30 frames per second), and the places of the colored shapes were read from the frames every 200 ms. The place of a frame is up to 35 ms late; beyond that the engine and the video agree within 0.3 % of the way.

- Acceleration follows half waves of the cosine; measured with the pairs 100/0, 0/100, 20/50 and 50/50 percent, on a behavior and on the effect, and together with `autoRev`. The formulas of SMIL are up to 7 % of the way off.
- `tmFilter` goes straight between its points and gets the accelerated time.
- A motion path of parts of different lengths is run through at an even speed.
- Of two paths of one shape at the same time the later one in the file counts; they do not add up.
- `repeatCount="0"` plays once.
- `style.rotation` turns clockwise in degrees like `r`.
- A slide whose effects are longer than its `advTm` stays until they are over.

On 2026-12-23 a third video (13 slides, 360 lines, 30 frames per second) was read frame by frame:

- What comes after an effect on the next click (dim, hide) comes earlier when an effect with the node type `afterEffect` starts in the same sequence, at the start of that effect with its delay. An effect that starts with the previous one does not bring it. When neither an effect nor a click follows, the engine does not show it, but the video does, halfway between the last effect and the end of the slide.
- A color animation without a first color starts from white where the shape has no fill and from black where it has no line. The color in `a14:hiddenFill` or `a14:hiddenLine` is not used.

## Simplifications

- Text and size: a scale never lays out text again. `ZoomContents` in the state tells the renderer whether the contents scale with the shape.
- `freeze` and `hold` keep the value equally long, because the parts of a PowerPoint timing do not outlive their parent by themselves.
- A text range uses the place of its shape for `#ppt_x` and the like, and not the place of the paragraph.
- Attributes: position, size, rotation, visibility, opacity, fill, line, text and dim colors have fields of their own. Font size and style, shear, crop, line width, shadow and switches such as `fill.on` are in `OtherAttributes`. Skew, extrusion, the other image data and gradient attributes are not evaluated.
- Filters give a kind, a parameter and a progress; drawing them is the work of the renderer. An unknown filter is evaluated as a fade.
- Double clicks, mouse-over and "previous" have no input. Animations of the layout and the master are not merged into the slide.
- Transitions: frames carry the progress of the transition. `TransitionComposer` in `PowerSharp.Rendering.Animation` draws them, and its `GetFidelity` tells how close a kind is to PowerPoint: `Exact` for the kinds of ECMA-376 and the reverse wheel, except blinds and checker, which are `Approximate` because their parts turn in space. The kinds of PowerPoint 2010 and 2013 are `Approximate` too: directions and times follow measured frames, while bends, light and the shapes of the pieces are simplified. Morph is `Approximate` when `TransitionComposeOptions.Morph` holds a `MorphScene` of the two slides, and a fade without it. An unknown transition is a `Fallback` and drawn as a fade.
- Random Effects shows an entrance or exit that is picked by the slide and node ID, and PowerPoint picks a new one for each show.
- Content without an end counts as settled 10 seconds after it started (`FrameEnumerationOptions.IndefiniteRepeatCap` changes that for frames).

## Reduced motion

With `TimelineOptions.ReducedMotion` entrances and exits become fades, movement goes away, emphasis jumps to its end and flashing is slowed below three times a second or removed. `SlideTimeline.ReducedMotion` lists what was replaced. The states at the end of each step stay the same.

## Diagnostics and limits

| Code or limit | When |
|---|---|
| PS2014 | A time filter that cannot be read, or an event filter other than `cancelBubble`; it is ignored. |
| PS2016 | A behavior that is not evaluated: an attribute of the list above, a formula with an error, a target that is not on the slide, or more than 100,000 parts of iterations; once for each node, and the other behaviors go on. |
| `MaxTimingNodes` | The reader keeps a larger timing as it is and the engine sees no animation. |
| `MaxAnimationFrames` | The enumeration stops with `FrameEndReason.FrameLimit`, or throws when the limit is set to fail. |

Repetitions are computed and not played: a node that repeats a million times costs as much as one that plays once. Events of one node stop at 1,000 for each step.
