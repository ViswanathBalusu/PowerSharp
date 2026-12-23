# Presets

A preset is an entry of PowerPoint's animation gallery. A file identifies it by three values, which `EffectPresetKey` holds: the class (entrance, exit, emphasis, motion path, media or verb), the number of the preset and the number of its option, such as a direction.

## Find a preset

```csharp
EffectPresetKey fade = EffectPresets.Resolve(EffectType.Fade);
EffectPresetKey fromLeft = EffectPresets.Resolve(EffectType.Fly, EffectSubtype.Left);
EffectPreset? byName = EffectPresets.FindByName("fly", EffectClass.Entrance);
```

`Resolve` takes the entrance when a name has several classes and none is given. `EffectPresets.All` lists the catalog. An entry has its display name, its aliases and its options:

```csharp
foreach (EffectSubtypeInfo option in byName!.Subtypes)
{
    Console.WriteLine($"{option.Name}: {option.Id}");
}
```

## Set its options

Some presets take a color, an amount, an angle, a font or a path. `EffectOptions` has them, together with the times, the sound and what happens afterwards.

```csharp
var options = new EffectOptions { Duration = TimeSpan.FromSeconds(1), AfterAnimation = AfterAnimation.Dim(ColorSpec.FromSrgb(160, 160, 160)) };
AnimationEffect effect = timing.MainSequence.AddEffect(shape, fromLeft, EffectTrigger.AfterPrevious, options);
AnimationEffect moved = timing.MainSequence.AddEffect(shape, new EffectPresetKey(EffectClass.MotionPath, 0), EffectTrigger.OnClick, new EffectOptions { Path = MotionPath.Parse("M 0 0 L 0.25 0.1") });
```

The coordinates of a path are parts of the slide, seen from where the shape stands.

`AnimationEffect.MatchesTemplate` tells whether an effect still is what the preset makes. When the behaviors of an effect were changed it is `false`, and PowerPoint shows the effect as a custom one.

## Where the catalog comes from

Every template was read from a deck that the team made in PowerPoint; nothing was taken from a program or its documentation. `EffectPreset.Provenance` names the deck, the version and the date:

```csharp
PresetProvenance source = byName.Provenance;
```

An option without a template has a name and a number, but no markup, so it can be read and not created. [preset-coverage.md](preset-coverage.md) lists every preset with its options, [preset-capture.md](preset-capture.md) says how the decks were made, and [preset-format.md](preset-format.md) describes the templates.