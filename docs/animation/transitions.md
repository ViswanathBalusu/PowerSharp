# Transitions

A transition belongs to the slide that comes in. It has a kind, options that depend on the kind, a duration, a sound, and says when the slide advances.

```csharp
SlideTransition transition = slide.GetOrCreateTransition();
transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
transition.Duration = TimeSpan.FromMilliseconds(700);
transition.AdvanceAfter = TimeSpan.FromSeconds(5);
```

`Set` takes the usual options of the kind when none are given, and refuses options of another kind. A layout and a master can have a transition too: `Slide.GetEffectiveTransition` finds the one that counts.

The kinds of PowerPoint 2010 and later are written together with a fade for older programs, as PowerPoint does.

## Morph

Morph moves what two slides have in common. `MorphMatcher` shows what belongs together:

```csharp
next.GetOrCreateTransition().Set(TransitionKind.Morph, new MorphOptions(MorphGranularity.ByObject));
IReadOnlyList<MorphPair> pairs = MorphMatcher.Match(slide, next, MorphGranularity.ByObject);
foreach (MorphPair pair in pairs)
{
    Console.WriteLine($"{pair.Outgoing.Name} becomes {pair.Incoming.Name}");
}
```

Shapes whose names begin with `!!` belong together when the names are equal. When there is no pair, Morph looks like a fade, and lint rule `PSL2007` says so.

## Frames

`TransitionComposer` makes the picture between two slides:

```csharp
using var session = RenderSession.Create(presentation, new RenderOptions());
IReadOnlyList<PageRef> pages = session.GetPages(PageSelection.AllSlides);
DisplayList before = session.BuildPage(pages[0]).DisplayList;
DisplayList after = session.BuildPage(pages[1]).DisplayList;
DisplayList middle = TransitionComposer.Compose(next.GetEffectiveTransition(), 0.5, before, after, new TransitionComposeOptions { Morph = MorphScene.Create(session, slide, next) });
```

`TransitionComposeOptions.ReducedMotion` shows a fade in place of kinds that move, for people whom motion makes ill.

## Do frames look as in PowerPoint?

**The file is always right.** PowerPoint plays the transition that the file names, however PowerSharp draws it. This section is about pictures and videos that PowerSharp makes.

`TransitionComposer.GetFidelity` tells two groups apart: `Exact` kinds are built from the same shapes as in PowerPoint, `Approximate` kinds are not. Each kind was compared with the video that PowerPoint exports, at a quarter, half and three quarters of its duration. [The report of the comparison](../testing/animation-reference-frames.md) has the numbers.

| How near | Kinds |
|---|---|
| The same picture, but for the soft edges of the video (0.90 or more) | Cut, Fade, Push, Wipe, Split, Strips, Circle, Diamond, Plus, Wedge, Wheel, Wheel Reverse, Zoom, Newsflash, Cover, Pull, Comb |
| The same movement, with edges in slightly other places (0.75 or more) | Flash, Reveal, Ripple, Pan |
| The same pieces in about the same places; depth, bends and light differ (0.50 or more) | Blinds, Doors, Window, Warp, Flythrough, Gallery, Conveyor, Ferris, Switch, Flip, Cube, Box, Rotate, Orbit, Airplane, Origami, Page Curl Single and Double, Peel Off, Fall Over, Curtains, Drape, Crush |
| **Do not match**, because PowerPoint chooses something at random | Random, Random Bars, Dissolve, Glitter, Fracture |
| **Do not match**: only the idea is the same | **Honeycomb, Vortex, Shred**, Wind, Prestige, Checker |

Morph is the same movement for shapes, text and backgrounds; 3D models and warped text fade instead.

Directions, times and the order of movements were measured for all kinds. The shapes of pieces, the bend of paper and cloth, and light were not: they follow the public description of each kind only roughly.