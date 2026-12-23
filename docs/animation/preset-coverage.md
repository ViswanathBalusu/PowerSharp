# Coverage of the effect catalog

Every preset of `EffectPresets`, its class, its number (`presetID`), its options and where its numbers and markup come from. `CatalogCompletenessTests` compares this table with the catalog.

A source is a deck of the corpus group `team-authored`, made in PowerPoint 16.0 build 20625 (Office 2019 retail) on 2026-12-22 by a script of `corpus/animation` ([preset-capture.md](preset-capture.md)), or a table of [MS-PPT] (`TimeEffectID`). An option marked "name only" has no captured markup, so it cannot be created.

## Without markup

- `custom` of each class stands for an effect of a file that has no preset.
- `blink` (emphasis 35): no value of `MsoAnimEffect` creates it in PowerPoint 2019.
- Instant and cycling color changes, italic and underline of Change Font Style, and Instant of Change Font Size: the object model refuses these options.
- No preset has the option names Center, ObjectCenter, SlideCenter, Clockwise, CounterClockwise, Down, FontAllCaps, FontShadow, FontStrikethrough, OrdinalMask, Slightly and Up: no deck and no specification gives them a number.
- The OLE verb Show has no markup of its own; `OLEObjectShow` stands for the preset of the first verb, which PowerPoint writes for Edit.

| Class | ID | Preset | Options | Source |
|---|---|---|---|---|
| Entrance | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| Entrance | 1 | appear | None | animations-entrance |
| Entrance | 2 | fly | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-entrance |
| Entrance | 3 | blinds | Horizontal, Vertical | animations-entrance |
| Entrance | 4 | box | In, Out | animations-entrance |
| Entrance | 5 | checkerboard | Across, Vertical | animations-entrance |
| Entrance | 6 | circle | In, Out | animations-entrance |
| Entrance | 7 | crawl | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-entrance |
| Entrance | 8 | diamond | In, Out | animations-entrance |
| Entrance | 9 | dissolve | None | animations-entrance |
| Entrance | 10 | fade | None | animations-entrance |
| Entrance | 11 | flashOnce | None | animations-entrance |
| Entrance | 12 | peek | Top, Right, Bottom, Left | animations-entrance |
| Entrance | 13 | plus | In, Out | animations-entrance |
| Entrance | 14 | randomBars | Horizontal, Vertical | animations-entrance |
| Entrance | 15 | spiral | None | animations-entrance |
| Entrance | 16 | split | HorizontalIn, HorizontalOut, VerticalIn, VerticalOut | animations-entrance |
| Entrance | 17 | stretch | Top, Right, Bottom, Left, Across | animations-entrance |
| Entrance | 18 | strips | UpLeft, UpRight, DownRight, DownLeft | animations-entrance |
| Entrance | 19 | swivel | Horizontal, Vertical | animations-entrance |
| Entrance | 20 | wedge | None | animations-entrance |
| Entrance | 21 | wheel | Wheel1, Wheel2, Wheel3, Wheel4, Wheel8 | animations-entrance |
| Entrance | 22 | wipe | Top, Right, Bottom, Left | animations-entrance |
| Entrance | 23 | zoom | In, Out, InSlightly, InCenter, OutSlightly, OutBottom | animations-entrance |
| Entrance | 24 | randomEffects | None | animations-entrance |
| Entrance | 25 | boomerang | None | animations-entrance |
| Entrance | 26 | bounce | None | animations-entrance |
| Entrance | 27 | colorTypewriter | None | animations-entrance |
| Entrance | 28 | credits | None | animations-entrance |
| Entrance | 29 | easeInOut | None | animations-entrance |
| Entrance | 30 | float | None | animations-entrance |
| Entrance | 31 | growAndTurn | None | animations-entrance |
| Entrance | 34 | lightSpeed | None | animations-entrance |
| Entrance | 35 | pinwheel | None | animations-entrance |
| Entrance | 37 | riseUp | None | animations-entrance |
| Entrance | 38 | swish | None | animations-entrance |
| Entrance | 39 | thread | None | animations-entrance |
| Entrance | 40 | unfold | None | animations-entrance |
| Entrance | 41 | whip | None | animations-entrance |
| Entrance | 42 | ascend | None | animations-entrance |
| Entrance | 43 | centerRevolve | None | animations-entrance |
| Entrance | 45 | fadedSwivel | None | animations-entrance |
| Entrance | 47 | descend | None | animations-entrance |
| Entrance | 48 | sling | None | animations-entrance |
| Entrance | 49 | spinner | None | animations-entrance |
| Entrance | 50 | compress | None | animations-entrance |
| Entrance | 51 | magnify | None | animations-entrance |
| Entrance | 52 | curveUpDown | None | animations-entrance |
| Entrance | 53 | fadedZoom | In, InCenter | animations-entrance |
| Entrance | 54 | glide | None | animations-entrance |
| Entrance | 55 | expand | None | animations-entrance |
| Entrance | 56 | flip | None | animations-entrance |
| Entrance | 58 | fold | None | animations-entrance |
| Exit | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| Exit | 1 | appear | None | animations-exit |
| Exit | 2 | fly | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-exit |
| Exit | 3 | blinds | Horizontal, Vertical | animations-exit |
| Exit | 4 | box | In, Out | animations-exit |
| Exit | 5 | checkerboard | Across, Vertical | animations-exit |
| Exit | 6 | circle | In, Out | animations-exit |
| Exit | 7 | crawl | Top, Right, Bottom, Left, TopLeft, TopRight, BottomRight, BottomLeft | animations-exit |
| Exit | 8 | diamond | In, Out | animations-exit |
| Exit | 9 | dissolve | None | animations-exit |
| Exit | 10 | fade | None | animations-exit |
| Exit | 11 | flashOnce | None | animations-exit |
| Exit | 12 | peek | Top, Right, Bottom, Left | animations-exit |
| Exit | 13 | plus | In, Out | animations-exit |
| Exit | 14 | randomBars | Horizontal, Vertical | animations-exit |
| Exit | 15 | spiral | None | animations-exit |
| Exit | 16 | split | HorizontalIn, HorizontalOut, VerticalIn, VerticalOut | animations-exit |
| Exit | 17 | stretch | Top, Right, Bottom, Left, Across | animations-exit |
| Exit | 18 | strips | UpLeft, UpRight, DownRight, DownLeft | animations-exit |
| Exit | 19 | swivel | Horizontal, Vertical | animations-exit |
| Exit | 20 | wedge | None | animations-exit |
| Exit | 21 | wheel | Wheel1, Wheel2, Wheel3, Wheel4, Wheel8 | animations-exit |
| Exit | 22 | wipe | Top, Right, Bottom, Left | animations-exit |
| Exit | 23 | zoom | Out, In, InSlightly, InBottom, OutSlightly, OutCenter | animations-exit |
| Exit | 24 | randomEffects | None | animations-exit |
| Exit | 25 | boomerang | None | animations-exit |
| Exit | 26 | bounce | None | animations-exit |
| Exit | 27 | colorTypewriter | None | animations-exit |
| Exit | 28 | credits | None | animations-exit |
| Exit | 29 | easeInOut | None | animations-exit |
| Exit | 30 | float | None | animations-exit |
| Exit | 31 | growAndTurn | None | animations-exit |
| Exit | 34 | lightSpeed | None | animations-exit |
| Exit | 35 | pinwheel | None | animations-exit |
| Exit | 37 | riseUp | None | animations-exit |
| Exit | 38 | swish | None | animations-exit |
| Exit | 39 | thread | None | animations-exit |
| Exit | 40 | unfold | None | animations-exit |
| Exit | 41 | whip | None | animations-exit |
| Exit | 42 | ascend | None | animations-exit |
| Exit | 43 | centerRevolve | None | animations-exit |
| Exit | 45 | fadedSwivel | None | animations-exit |
| Exit | 47 | descend | None | animations-exit |
| Exit | 48 | sling | None | animations-exit |
| Exit | 49 | spinner | None | animations-exit |
| Exit | 50 | compress | None | animations-exit |
| Exit | 51 | magnify | None | animations-exit |
| Exit | 52 | curveUpDown | None | animations-exit |
| Exit | 53 | fadedZoom | Out, OutCenter | animations-exit |
| Exit | 54 | glide | None | animations-exit |
| Exit | 55 | expand | None | animations-exit |
| Exit | 56 | flip | None | animations-exit |
| Exit | 58 | fold | None | animations-exit |
| Emphasis | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| Emphasis | 1 | changeFillColor | Instant (name only), Gradual, GradualAndCycleClockwise (name only), GradualAndCycleCounterClockwise (name only) | [MS-PPT] TimeEffectID, animations-emphasis |
| Emphasis | 2 | changeFont | None | animations-emphasis |
| Emphasis | 3 | changeFontColor | Instant (name only), Gradual, GradualAndCycleClockwise (name only), GradualAndCycleCounterClockwise (name only) | animations-effects, animations-emphasis |
| Emphasis | 4 | changeFontSize | Instant (name only), Gradual | animations-effects, animations-emphasis |
| Emphasis | 5 | changeFontStyle | FontBold, FontItalic (name only), FontUnderline (name only) | animations-effects, animations-emphasis |
| Emphasis | 6 | growShrink | None | animations-emphasis |
| Emphasis | 7 | changeLineColor | Instant (name only), Gradual, GradualAndCycleClockwise (name only), GradualAndCycleCounterClockwise (name only) | animations-effects, animations-emphasis |
| Emphasis | 8 | spin | None | animations-emphasis |
| Emphasis | 9 | transparency | None | animations-emphasis |
| Emphasis | 10 | boldFlash | None | animations-emphasis |
| Emphasis | 14 | blast | None | animations-emphasis |
| Emphasis | 15 | boldReveal | None | animations-emphasis |
| Emphasis | 16 | brushOnColor | None | animations-emphasis |
| Emphasis | 18 | brushOnUnderline | None | animations-emphasis |
| Emphasis | 19 | colorBlend | None | animations-emphasis |
| Emphasis | 20 | colorWave | None | animations-emphasis |
| Emphasis | 21 | complementaryColor | None | animations-emphasis |
| Emphasis | 22 | complementaryColor2 | None | animations-emphasis |
| Emphasis | 23 | contrastingColor | None | animations-emphasis |
| Emphasis | 24 | darken | None | animations-emphasis |
| Emphasis | 25 | desaturate | None | animations-emphasis |
| Emphasis | 26 | flashBulb | None | animations-emphasis |
| Emphasis | 27 | flicker | None | animations-emphasis |
| Emphasis | 28 | growWithColor | None | animations-emphasis |
| Emphasis | 30 | lighten | None | animations-emphasis |
| Emphasis | 31 | styleEmphasis | None | animations-emphasis |
| Emphasis | 32 | teeter | None | animations-emphasis |
| Emphasis | 33 | verticalGrow | None | animations-emphasis |
| Emphasis | 34 | wave | None | animations-emphasis |
| Emphasis | 35 | blink | None (name only) | [MS-PPT] TimeEffectID |
| Emphasis | 36 | shimmer | None | animations-entrance |
| MotionPath | 0 | pathUser | None | animations-paths |
| MotionPath | 1 | pathCircle | None | animations-paths |
| MotionPath | 2 | pathRightTriangle | None | animations-paths-all |
| MotionPath | 3 | pathDiamond | None | animations-paths-all |
| MotionPath | 4 | pathHexagon | None | animations-paths-all |
| MotionPath | 5 | path5PointStar | None | animations-paths-all |
| MotionPath | 6 | pathCrescentMoon | None | animations-paths-all |
| MotionPath | 7 | pathSquare | None | animations-paths-all |
| MotionPath | 8 | pathTrapezoid | None | animations-paths-all |
| MotionPath | 9 | pathHeart | None | animations-paths-all |
| MotionPath | 10 | pathOctagon | None | animations-paths-all |
| MotionPath | 11 | path6PointStar | None | animations-paths-all |
| MotionPath | 12 | pathFootball | None | animations-paths-all |
| MotionPath | 13 | pathEqualTriangle | None | animations-paths-all |
| MotionPath | 14 | pathParallelogram | None | animations-paths-all |
| MotionPath | 15 | pathPentagon | None | animations-paths-all |
| MotionPath | 16 | path4PointStar | None | animations-paths-all |
| MotionPath | 17 | path8PointStar | None | animations-paths-all |
| MotionPath | 18 | pathTeardrop | None | animations-paths-all |
| MotionPath | 19 | pathPointyStar | None | animations-paths-all |
| MotionPath | 20 | pathCurvedSquare | None | animations-paths-all |
| MotionPath | 21 | pathCurvedX | None | animations-paths-all |
| MotionPath | 22 | pathVerticalFigure8 | None | animations-paths-all |
| MotionPath | 23 | pathCurvyStar | None | animations-paths-all |
| MotionPath | 24 | pathLoopdeLoop | None | animations-paths-all |
| MotionPath | 25 | pathBuzzsaw | None | animations-paths-all |
| MotionPath | 26 | pathHorizontalFigure8 | None | animations-paths-all |
| MotionPath | 27 | pathPeanut | None | animations-paths-all |
| MotionPath | 28 | pathFigure8Four | None | animations-paths-all |
| MotionPath | 29 | pathNeutron | None | animations-paths-all |
| MotionPath | 30 | pathSwoosh | None | animations-paths-all |
| MotionPath | 31 | pathBean | None | animations-paths-all |
| MotionPath | 32 | pathPlus | None | animations-paths-all |
| MotionPath | 33 | pathInvertedTriangle | None | animations-paths-all |
| MotionPath | 34 | pathInvertedSquare | None | animations-paths-all |
| MotionPath | 35 | pathLeft | None | animations-paths |
| MotionPath | 36 | pathTurnRight | None | animations-paths |
| MotionPath | 37 | pathArcDown | None | animations-paths |
| MotionPath | 38 | pathZigzag | None | animations-paths-all |
| MotionPath | 39 | pathSCurve2 | None | animations-paths-all |
| MotionPath | 40 | pathSineWave | None | animations-paths-all |
| MotionPath | 41 | pathBounceLeft | None | animations-paths-all |
| MotionPath | 42 | pathDown | None | animations-paths |
| MotionPath | 43 | pathTurnUp | None | animations-paths |
| MotionPath | 44 | pathArcUp | None | animations-paths |
| MotionPath | 45 | pathHeartbeat | None | animations-paths-all |
| MotionPath | 46 | pathSpiralRight | None | animations-paths-all |
| MotionPath | 47 | pathWave | None | animations-paths-all |
| MotionPath | 48 | pathCurvyLeft | None | animations-paths-all |
| MotionPath | 49 | pathDiagonalDownRight | None | animations-paths-all |
| MotionPath | 50 | pathTurnDown | None | animations-paths |
| MotionPath | 51 | pathArcLeft | None | animations-paths |
| MotionPath | 52 | pathFunnel | None | animations-paths-all |
| MotionPath | 53 | pathSpring | None | animations-paths-all |
| MotionPath | 54 | pathBounceRight | None | animations-paths-all |
| MotionPath | 55 | pathSpiralLeft | None | animations-paths-all |
| MotionPath | 56 | pathDiagonalUpRight | None | animations-paths-all |
| MotionPath | 57 | pathTurnUpRight | None | animations-paths |
| MotionPath | 58 | pathArcRight | None | animations-paths |
| MotionPath | 59 | pathSCurve1 | None | animations-paths-all |
| MotionPath | 60 | pathDecayingWave | None | animations-paths-all |
| MotionPath | 61 | pathCurvyRight | None | animations-paths-all |
| MotionPath | 62 | pathStairsDown | None | animations-paths-all |
| MotionPath | 63 | pathRight | None | animations-paths |
| MotionPath | 64 | pathUp | None | animations-paths |
| MediaCall | 0 | custom | None (name only) | [MS-PPT] TimeEffectID |
| MediaCall | 1 | mediaPlay | None | animations-media-verbs |
| MediaCall | 2 | mediaPause | None | animations-media-verbs |
| MediaCall | 3 | mediaStop | None | animations-media-verbs |
| OleVerb | 0 | custom | None | animations-media-verbs |
| OleVerb | 1 | oleObjectOpen | None | animations-media-verbs |
