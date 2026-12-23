# Animations and transitions

A slide has a **timing**, which holds its animation effects, and a **transition**, which says how it comes in. PowerSharp reads, creates and edits both, works out how a slide looks at any moment, and draws it.

| To | Read |
|---|---|
| choose an effect and set its options | [presets.md](presets.md) |
| work with effects that PowerPoint's gallery does not have, or with a file whose timing cannot be edited | [timing-tree.md](timing-tree.md) |
| set transitions, and know which of them look as in PowerPoint | [transitions.md](transitions.md) |
| know how a moment is worked out | [timeline-engine.md](timeline-engine.md) |
| let an agent do it | [animation operations](../agents/operations/animation.md) |

The programs in `samples/Animation` can be run as they are: `BuildBullets`, `ChartBySeries`, `DeckTransitions` and `ExportFrames`.

## Add an effect

The effects of a slide are in its main sequence, in the order of the animation pane. An effect has a target, a preset and a trigger: `OnClick`, `WithPrevious` or `AfterPrevious`.

```csharp
SlideTiming timing = slide.GetOrCreateTiming();
AnimationEffect effect = timing.MainSequence.AddEffect(title, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
effect.Timing.Duration = TimeSpan.FromMilliseconds(700);
effect.Timing.Delay = TimeSpan.FromMilliseconds(200);
```

An effect that starts with a click on another shape is in an interactive sequence:

```csharp
InteractiveSequence clicked = timing.AddInteractiveSequence(button);
_ = clicked.AddEffect(title, EffectPresets.Resolve(EffectType.Wipe, EffectSubtype.Left, EffectClass.Exit), EffectTrigger.OnClick);
```

`Slide.Timing` is `null` for a slide without animations; `GetOrCreateTiming` makes one. Deleting a shape deletes its effects, and cloning a slide clones them.

## Builds

A build shows the parts of a shape one after the other.

```csharp
AnimationEffect bullets = timing.MainSequence.AddEffect(list, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
bullets.TextBuild!.ShowByLevel();
```

After that each paragraph has an effect of its own. Charts and SmartArt graphics have `AddEffects` with a `ChartBuildKind` or a `DiagramBuildKind`, which returns all the effects of the build:

```csharp
IReadOnlyList<AnimationEffect> parts = timing.MainSequence.AddEffects(chart, ChartBuildKind.Series, EffectPresets.Resolve(EffectType.Wipe, EffectSubtype.Bottom), EffectTrigger.OnClick);
```

## Look at a moment

`SlideTimeline` works out the state of every shape. A position is a number of clicks and the time since the last one. The compiled timeline does not change, and several threads can use it at once.

```csharp
var timeline = SlideTimeline.Compile(slide);
SlideAnimationState state = timeline.Evaluate(new TimelinePosition(Step: 1, TimeSpan.FromMilliseconds(400)));
```

Give the state to a render session to draw the slide at that moment:

```csharp
using var session = RenderSession.Create(presentation, new RenderOptions { AnimationState = state });
DisplayList page = session.BuildPage(session.GetPages(PageSelection.AllSlides)[0]).DisplayList;
```

Without a state a slide is drawn as it is in the editor, with all its shapes.

## Limits of the pictures

The file is always complete: what PowerSharp cannot draw it still writes, and PowerPoint plays it. In pictures and videos made by PowerSharp

- effects with random parts (Random Bars, Dissolve, Random Effects) have other random parts than in PowerPoint, which picks new ones for each show;
- the effects of 3D models and the turning of 3D shapes are not drawn;
- text with a warp appears as a whole when its effect goes by paragraph, word or letter;
- animated font sizes, and fades of only the fill or only the line, are not drawn;
- some transitions do not look like those of PowerPoint. [transitions.md](transitions.md) lists them.