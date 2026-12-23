# The timing tree

A file has no list of effects. It has a tree of time nodes (`p:timing`), and PowerPoint recognizes effects in it by their place and their attributes. PowerSharp gives access to both:

| | Facade | Tree |
|---|---|---|
| Entry | `SlideTiming.MainSequence`, `InteractiveSequences`, `TextBuilds` | `SlideTiming.Root`, `Builds` |
| Unit | `AnimationEffect` | `TimeNode` with a `CommonTimeNode` and behaviors |
| Use it for | everything that the animation pane of PowerPoint can do | custom behaviors, and looking at what a file has |

Both show the same objects. A change of the tree is seen by the facade at once.

```csharp
AnimationEffect effect = timing.MainSequence.Effects[0];
CommonTimeNode node = effect.Node.Timing;
Console.WriteLine($"{node.PresetClass} {node.PresetId}, {effect.Behaviors.Count} behaviors");
```

## The canonical structure

PowerPoint nests effects four levels deep, and the facade edits only a tree of this form:

```text
root                        nodeType tmRoot
└ main sequence             nodeType mainSeq
  └ click                   starts at the next click
    └ group                 what starts after the previous one
      └ effect              nodeType clickEffect, withEffect or afterEffect; preset class, number and option
        └ behaviors         set, animate, animate color, filter, motion, rotation, scale, command
```

An interactive sequence stands beside the main sequence and waits for clicks on a shape. A paragraph, chart or SmartArt build has an entry in the build list as well, which its effects name by a group number. The facade keeps the two in step.

## Files that have another structure

Other programs write other trees. PowerSharp reads and plays them, but the facade does not change them until they are normalized:

```csharp
CanonicalReport report = timing.GetCanonicalReport();
if (!report.IsCanonical)
{
    Console.WriteLine(report.Reason);
    _ = timing.Normalize();
}
```

`Normalize` keeps the effects and their order. It returns `false` when it cannot rebuild the tree, and then nothing has changed.

A timing over the limits of [limits.md](../reference/limits.md) is not read at all: `IsReadOnly` is `true`, and the timing is saved as it was. What the reader does not know is kept in place too. The codes `PS2001` to `PS2019` report such things; [PS20xx](../agents/codes/PS20xx.md) explains them.

## Change behaviors

```csharp
effect.Behaviors[0].Timing.Duration = TimeValue.FromMilliseconds(900);
bool isPreset = effect.MatchesTemplate;
```

Prefer `effect.Timing` for the times of a whole effect: it scales all behaviors together. A behavior that the engine does not know is written to the file and not evaluated; `PS2016` says so. [timeline-engine.md](timeline-engine.md) lists what is evaluated.