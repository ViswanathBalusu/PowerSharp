# Animation presets in ODF

This table is the source of spec 23 table 5.10 and of `src/PowerSharp/Formats/Odf/Tables/AnimationPresetTable.cs` (FR-ODP-293, FR-ODP-386, SR-040).

ODF 1.4 defines the attributes `presentation:preset-class`, `presentation:preset-id` and `presentation:preset-sub-type` but no values for the last two. Applications that show the preset
in their user interface read the identifiers of LibreOffice, so PowerSharp reads and writes those.

## Evidence

All rows were observed on files that the team made; no product code, resource or string table was read (ADR-0006).

- **E1**: PowerSharp wrote a presentation with one slide for each preset that its catalog can create, with the numbers that PowerPoint gives the presets. LibreOffice Impress 26.8.3.1 opened it and
  saved it as flat ODF. The row pairs the `presetClass` and `presetID` of the slide with the `presentation:preset-id` of the page of the same name.
- **E2**: the same run with one slide for each subtype of the preset. The row pairs `presetSubtype` with `presentation:preset-sub-type`.

The observation date of every row is 2026-12-23.

## What the rows do not cover

- The custom effect (preset ID 0) has no identifier; LibreOffice writes an empty one.
- Emphasis 35 (Blink) and the emphasis subtypes that the catalog cannot create yet were not observed. Blink is written without an identifier and reported as `PS2354`.
- Subtypes of emphasis effects are written as numbers; so is every subtype that has no name below (the spokes of Wheel, 20 and 544).
- Media calls and OLE verbs have an empty identifier; the command tells which one it is.

## Subtype names

A name stands for one number in every preset. A number has different names: 10 and 5 are `vertical` and `horizontal`, but `across` and `downward` for the checkerboard and `across` for stretch;
9, 3, 6 and 12 are `from-top-left`, `from-top-right`, `from-bottom-right` and `from-bottom-left`, but `left-to-top`, `right-to-top`, `right-to-bottom` and `left-to-bottom` for the strips.

## Entrance

| `presentation:preset-id` | Preset ID | Preset | Subtypes (`presentation:preset-sub-type` = preset subtype) | Evidence |
|---|---|---|---|---|
| `ooo-entrance-appear` | 1 | appear | none | E1 |
| `ooo-entrance-fly-in` | 2 | fly | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8, `from-top-left` = 9, `from-top-right` = 3, `from-bottom-right` = 6, `from-bottom-left` = 12 | E1, E2 |
| `ooo-entrance-venetian-blinds` | 3 | blinds | `vertical` = 10, `horizontal` = 5 | E1, E2 |
| `ooo-entrance-box` | 4 | box | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-entrance-checkerboard` | 5 | checkerboard | `across` = 10, `downward` = 5 | E1, E2 |
| `ooo-entrance-circle` | 6 | circle | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-entrance-fly-in-slow` | 7 | crawl | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8, `from-top-left` = 9, `from-top-right` = 3, `from-bottom-right` = 6, `from-bottom-left` = 12 | E1, E2 |
| `ooo-entrance-diamond` | 8 | diamond | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-entrance-dissolve-in` | 9 | dissolve | none | E1 |
| `ooo-entrance-fade-in` | 10 | fade | none | E1 |
| `ooo-entrance-flash-once` | 11 | flashOnce | none | E1 |
| `ooo-entrance-peek-in` | 12 | peek | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8 | E1, E2 |
| `ooo-entrance-plus` | 13 | plus | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-entrance-random-bars` | 14 | randomBars | `vertical` = 10, `horizontal` = 5 | E1, E2 |
| `ooo-entrance-spiral-in` | 15 | spiral | none | E1 |
| `ooo-entrance-split` | 16 | split | `horizontal-in` = 26, `horizontal-out` = 42, `vertical-in` = 21, `vertical-out` = 37 | E1, E2 |
| `ooo-entrance-stretchy` | 17 | stretch | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8, `across` = 10 | E1, E2 |
| `ooo-entrance-diagonal-squares` | 18 | strips | `left-to-top` = 9, `right-to-top` = 3, `right-to-bottom` = 6, `left-to-bottom` = 12 | E1, E2 |
| `ooo-entrance-swivel` | 19 | swivel | `vertical` = 10, `horizontal` = 5 | E1, E2 |
| `ooo-entrance-wedge` | 20 | wedge | none | E1 |
| `ooo-entrance-wheel` | 21 | wheel | `1` = 1, `2` = 2, `3` = 3, `4` = 4, `8` = 8 | E1, E2 |
| `ooo-entrance-wipe` | 22 | wipe | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8 | E1, E2 |
| `ooo-entrance-zoom` | 23 | zoom | `in` = 16, `out` = 32, `in-slightly` = 272, `in-from-screen-center` = 528, `out-slightly` = 288, `out-from-screen-center` = 36 | E1, E2 |
| `ooo-entrance-random` | 24 | randomEffects | none | E1 |
| `ooo-entrance-boomerang` | 25 | boomerang | none | E1 |
| `ooo-entrance-bounce` | 26 | bounce | none | E1 |
| `ooo-entrance-colored-lettering` | 27 | colorTypewriter | none | E1 |
| `ooo-entrance-movie-credits` | 28 | credits | none | E1 |
| `ooo-entrance-ease-in` | 29 | easeInOut | none | E1 |
| `ooo-entrance-float` | 30 | float | none | E1 |
| `ooo-entrance-turn-and-grow` | 31 | growAndTurn | none | E1 |
| `ooo-entrance-breaks` | 34 | lightSpeed | none | E1 |
| `ooo-entrance-pinwheel` | 35 | pinwheel | none | E1 |
| `ooo-entrance-rise-up` | 37 | riseUp | none | E1 |
| `ooo-entrance-falling-in` | 38 | swish | none | E1 |
| `ooo-entrance-thread` | 39 | thread | none | E1 |
| `ooo-entrance-unfold` | 40 | unfold | none | E1 |
| `ooo-entrance-whip` | 41 | whip | none | E1 |
| `ooo-entrance-ascend` | 42 | ascend | none | E1 |
| `ooo-entrance-center-revolve` | 43 | centerRevolve | none | E1 |
| `ooo-entrance-fade-in-and-swivel` | 45 | fadedSwivel | none | E1 |
| `ooo-entrance-descend` | 47 | descend | none | E1 |
| `ooo-entrance-sling` | 48 | sling | none | E1 |
| `ooo-entrance-spin-in` | 49 | spinner | none | E1 |
| `ooo-entrance-compress` | 50 | compress | none | E1 |
| `ooo-entrance-magnify` | 51 | magnify | none | E1 |
| `ooo-entrance-curve-up` | 52 | curveUpDown | none | E1 |
| `ooo-entrance-fade-in-and-zoom` | 53 | fadedZoom | `in` = 16, `in-from-screen-center` = 528 | E1, E2 |
| `ooo-entrance-glide` | 54 | glide | none | E1 |
| `ooo-entrance-expand` | 55 | expand | none | E1 |
| `ooo-entrance-flip` | 56 | flip | none | E1 |
| `ooo-entrance-fold` | 58 | fold | none | E1 |

## Emphasis

| `presentation:preset-id` | Preset ID | Preset | Subtypes (`presentation:preset-sub-type` = preset subtype) | Evidence |
|---|---|---|---|---|
| `ooo-emphasis-fill-color` | 1 | changeFillColor | `2` = 2 | E1, E2 |
| `ooo-emphasis-font` | 2 | changeFont | none | E1 |
| `ooo-emphasis-font-color` | 3 | changeFontColor | `2` = 2 | E1, E2 |
| `ooo-emphasis-font-size` | 4 | changeFontSize | `2` = 2 | E1, E2 |
| `ooo-emphasis-font-style` | 5 | changeFontStyle | `1` = 1 | E1, E2 |
| `ooo-emphasis-grow-and-shrink` | 6 | growShrink | none | E1 |
| `ooo-emphasis-line-color` | 7 | changeLineColor | `2` = 2 | E1, E2 |
| `ooo-emphasis-spin` | 8 | spin | none | E1 |
| `ooo-emphasis-transparency` | 9 | transparency | none | E1 |
| `ooo-emphasis-bold-flash` | 10 | boldFlash | none | E1 |
| `ooo-emphasis-blast` | 14 | blast | none | E1 |
| `ooo-emphasis-bold-reveal` | 15 | boldReveal | none | E1 |
| `ooo-emphasis-color-over-by-word` | 16 | brushOnColor | none | E1 |
| `ooo-emphasis-reveal-underline` | 18 | brushOnUnderline | none | E1 |
| `ooo-emphasis-color-blend` | 19 | colorBlend | none | E1 |
| `ooo-emphasis-color-over-by-letter` | 20 | colorWave | none | E1 |
| `ooo-emphasis-complementary-color` | 21 | complementaryColor | none | E1 |
| `ooo-emphasis-complementary-color-2` | 22 | complementaryColor2 | none | E1 |
| `ooo-emphasis-contrasting-color` | 23 | contrastingColor | none | E1 |
| `ooo-emphasis-darken` | 24 | darken | none | E1 |
| `ooo-emphasis-desaturate` | 25 | desaturate | none | E1 |
| `ooo-emphasis-flash-bulb` | 26 | flashBulb | none | E1 |
| `ooo-emphasis-flicker` | 27 | flicker | none | E1 |
| `ooo-emphasis-grow-with-color` | 28 | growWithColor | none | E1 |
| `ooo-emphasis-lighten` | 30 | lighten | none | E1 |
| `ooo-emphasis-style-emphasis` | 31 | styleEmphasis | none | E1 |
| `ooo-emphasis-teeter` | 32 | teeter | none | E1 |
| `ooo-emphasis-vertical-highlight` | 33 | verticalGrow | none | E1 |
| `ooo-emphasis-wave` | 34 | wave | none | E1 |
| `ooo-emphasis-shimmer` | 36 | shimmer | none | E1 |

## Exit

| `presentation:preset-id` | Preset ID | Preset | Subtypes (`presentation:preset-sub-type` = preset subtype) | Evidence |
|---|---|---|---|---|
| `ooo-exit-disappear` | 1 | appear | none | E1 |
| `ooo-exit-fly-out` | 2 | fly | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8, `from-top-left` = 9, `from-top-right` = 3, `from-bottom-right` = 6, `from-bottom-left` = 12 | E1, E2 |
| `ooo-exit-venetian-blinds` | 3 | blinds | `vertical` = 10, `horizontal` = 5 | E1, E2 |
| `ooo-exit-box` | 4 | box | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-exit-checkerboard` | 5 | checkerboard | `across` = 10, `downward` = 5 | E1, E2 |
| `ooo-exit-circle` | 6 | circle | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-exit-crawl-out` | 7 | crawl | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8, `from-top-left` = 9, `from-top-right` = 3, `from-bottom-right` = 6, `from-bottom-left` = 12 | E1, E2 |
| `ooo-exit-diamond` | 8 | diamond | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-exit-dissolve` | 9 | dissolve | none | E1 |
| `ooo-exit-fade-out` | 10 | fade | none | E1 |
| `ooo-exit-flash-once` | 11 | flashOnce | none | E1 |
| `ooo-exit-peek-out` | 12 | peek | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8 | E1, E2 |
| `ooo-exit-plus` | 13 | plus | `in` = 16, `out` = 32 | E1, E2 |
| `ooo-exit-random-bars` | 14 | randomBars | `vertical` = 10, `horizontal` = 5 | E1, E2 |
| `ooo-exit-spiral-out` | 15 | spiral | none | E1 |
| `ooo-exit-split` | 16 | split | `horizontal-in` = 26, `horizontal-out` = 42, `vertical-in` = 21, `vertical-out` = 37 | E1, E2 |
| `ooo-exit-collapse` | 17 | stretch | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8, `across` = 10 | E1, E2 |
| `ooo-exit-diagonal-squares` | 18 | strips | `left-to-top` = 9, `right-to-top` = 3, `right-to-bottom` = 6, `left-to-bottom` = 12 | E1, E2 |
| `ooo-exit-swivel` | 19 | swivel | `vertical` = 10, `horizontal` = 5 | E1, E2 |
| `ooo-exit-wedge` | 20 | wedge | none | E1 |
| `ooo-exit-wheel` | 21 | wheel | `1` = 1, `2` = 2, `3` = 3, `4` = 4, `8` = 8 | E1, E2 |
| `ooo-exit-wipe` | 22 | wipe | `from-top` = 1, `from-right` = 2, `from-bottom` = 4, `from-left` = 8 | E1, E2 |
| `ooo-exit-zoom` | 23 | zoom | `out` = 32, `in` = 16, `in-slightly` = 272, `20` = 20, `out-slightly` = 288, `544` = 544 | E1, E2 |
| `ooo-exit-random` | 24 | randomEffects | none | E1 |
| `ooo-exit-boomerang` | 25 | boomerang | none | E1 |
| `ooo-exit-bounce` | 26 | bounce | none | E1 |
| `ooo-exit-colored-lettering` | 27 | colorTypewriter | none | E1 |
| `ooo-exit-movie-credits` | 28 | credits | none | E1 |
| `ooo-exit-ease-out` | 29 | easeInOut | none | E1 |
| `ooo-exit-float` | 30 | float | none | E1 |
| `ooo-exit-turn-and-grow` | 31 | growAndTurn | none | E1 |
| `ooo-exit-breaks` | 34 | lightSpeed | none | E1 |
| `ooo-exit-pinwheel` | 35 | pinwheel | none | E1 |
| `ooo-exit-sink-down` | 37 | riseUp | none | E1 |
| `ooo-exit-swish` | 38 | swish | none | E1 |
| `ooo-exit-thread` | 39 | thread | none | E1 |
| `ooo-exit-unfold` | 40 | unfold | none | E1 |
| `ooo-exit-whip` | 41 | whip | none | E1 |
| `ooo-exit-descend` | 42 | ascend | none | E1 |
| `ooo-exit-center-revolve` | 43 | centerRevolve | none | E1 |
| `ooo-exit-fade-out-and-swivel` | 45 | fadedSwivel | none | E1 |
| `ooo-exit-ascend` | 47 | descend | none | E1 |
| `ooo-exit-sling` | 48 | sling | none | E1 |
| `ooo-exit-spin-out` | 49 | spinner | none | E1 |
| `ooo-exit-stretchy` | 50 | compress | none | E1 |
| `ooo-exit-magnify` | 51 | magnify | none | E1 |
| `ooo-exit-curve-down` | 52 | curveUpDown | none | E1 |
| `ooo-exit-fade-out-and-zoom` | 53 | fadedZoom | `out` = 32, `544` = 544 | E1, E2 |
| `ooo-exit-glide` | 54 | glide | none | E1 |
| `ooo-exit-contract` | 55 | expand | none | E1 |
| `ooo-exit-flip` | 56 | flip | none | E1 |
| `ooo-exit-fold` | 58 | fold | none | E1 |

## Motion paths

<!--MotionPath-->