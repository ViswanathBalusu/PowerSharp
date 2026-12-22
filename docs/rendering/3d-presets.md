# 3D preset tables

The approximations of chapter 24 section 6.8 use tables that the PowerSharp team measured. No standard publishes their values. The rendering reads them from the core library: `CameraPresets`, `LightRigPresets` and `MaterialPresets`.

## Cameras

### Method (ADR-0006 section 4, T10.04.04)

The deck `camera-presets.pptx`, written by `tools/corpus-decks/GenerateCameraPresetDeck.cs`, shows for every preset a picture of 35 discs on a 280 x 200 pt rectangle, once in the plane z = 0 and once raised to z = 60 pt. PowerPoint 16.0 build 20625 (32-bit, Office Home & Business 2019 retail) exported its slides at 1920 x 1080 pixels, 2 pixels to the point.

- Rotations and fields of view were read from the object model of PowerPoint for the preset, rounded to 0.001 degrees and confirmed against the renders: angles fitted to the disc centres differ by at most 0.14 degrees, fields of view by at most 0.7 degrees. A parallel camera shows no field of view; 45 degrees is stored.
- The kind of projection, the oblique shifts, the eye distance and the legacy eye position were fitted to the renders. The measured shifts per unit of depth were 0.495 to 0.503 (legacy) and 0.298 to 0.301 (oblique), stored as 0.5 and 0.3.
- The eye distance scale was measured as 453.9 +- 1.7 pt and is stored as 16 cm (453.54 pt), an assumption within the error. The eye distance is this length divided by the tangent of half the field of view.
- The legacy eye margin was measured as 98.6 to 98.9 +- 0.4 pt and is stored as 1,250,000 EMU (98.43 pt), the default viewpoint offset of [MS-ODRAW], an assumption within the error.

The coordinates and the order of the rotations are described on `CameraPresets`.

### Values

Angles are in degrees. Side x and side y name the side of an oblique or legacy perspective preset (-1 left or top, 1 right or bottom). Depth is the shift of an oblique camera per unit of depth.

| Preset | Projection | Latitude | Longitude | Revolution | Field of view | Side x | Side y | Depth |
|---|---|---|---|---|---|---|---|---|
| legacyObliqueTopLeft | oblique | 0 | 0 | 0 | 45 | -1 | -1 | 0.5 |
| legacyObliqueTop | oblique | 0 | 0 | 0 | 45 | 0 | -1 | 0.5 |
| legacyObliqueTopRight | oblique | 0 | 0 | 0 | 45 | 1 | -1 | 0.5 |
| legacyObliqueLeft | oblique | 0 | 0 | 0 | 45 | -1 | 0 | 0.5 |
| legacyObliqueFront | orthographic | 0 | 0 | 0 | 45 | 0 | 0 | 0 |
| legacyObliqueRight | oblique | 0 | 0 | 0 | 45 | 1 | 0 | 0.5 |
| legacyObliqueBottomLeft | oblique | 0 | 0 | 0 | 45 | -1 | 1 | 0.5 |
| legacyObliqueBottom | oblique | 0 | 0 | 0 | 45 | 0 | 1 | 0.5 |
| legacyObliqueBottomRight | oblique | 0 | 0 | 0 | 45 | 1 | 1 | 0.5 |
| legacyPerspectiveTopLeft | perspective | 0 | 0 | 0 | 65 | -1 | -1 | 0 |
| legacyPerspectiveTop | perspective | 0 | 0 | 0 | 65 | 0 | -1 | 0 |
| legacyPerspectiveTopRight | perspective | 0 | 0 | 0 | 65 | 1 | -1 | 0 |
| legacyPerspectiveLeft | perspective | 0 | 0 | 0 | 65 | -1 | 0 | 0 |
| legacyPerspectiveFront | perspective | 0 | 0 | 0 | 65 | 0 | 0 | 0 |
| legacyPerspectiveRight | perspective | 0 | 0 | 0 | 65 | 1 | 0 | 0 |
| legacyPerspectiveBottomLeft | perspective | 0 | 0 | 0 | 65 | -1 | 1 | 0 |
| legacyPerspectiveBottom | perspective | 0 | 0 | 0 | 65 | 0 | 1 | 0 |
| legacyPerspectiveBottomRight | perspective | 0 | 0 | 0 | 65 | 1 | 1 | 0 |
| orthographicFront | orthographic | 0 | 0 | 0 | 45 | 0 | 0 | 0 |
| isometricTopUp | orthographic | 324.604 | 314.719 | 60.162 | 45 | 0 | 0 | 0 |
| isometricTopDown | orthographic | 324.604 | 45.281 | 299.838 | 45 | 0 | 0 | 0 |
| isometricBottomUp | orthographic | 35.396 | 45.281 | 60.162 | 45 | 0 | 0 | 0 |
| isometricBottomDown | orthographic | 35.396 | 314.719 | 299.838 | 45 | 0 | 0 | 0 |
| isometricLeftUp | orthographic | 325 | 45 | 0 | 45 | 0 | 0 | 0 |
| isometricLeftDown | orthographic | 35 | 45 | 0 | 45 | 0 | 0 | 0 |
| isometricRightUp | orthographic | 35 | 315 | 0 | 45 | 0 | 0 | 0 |
| isometricRightDown | orthographic | 325 | 315 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis1Left | orthographic | 18 | 64 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis1Right | orthographic | 18 | 334 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis1Top | orthographic | 301.262 | 306.546 | 57.643 | 45 | 0 | 0 | 0 |
| isometricOffAxis2Left | orthographic | 18 | 26 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis2Right | orthographic | 18 | 296 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis2Top | orthographic | 301.262 | 53.454 | 302.357 | 45 | 0 | 0 | 0 |
| isometricOffAxis3Left | orthographic | 342 | 64 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis3Right | orthographic | 342 | 334 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis3Bottom | orthographic | 58.738 | 306.546 | 302.357 | 45 | 0 | 0 | 0 |
| isometricOffAxis4Left | orthographic | 342 | 26 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis4Right | orthographic | 342 | 296 | 0 | 45 | 0 | 0 | 0 |
| isometricOffAxis4Bottom | orthographic | 58.738 | 53.454 | 57.643 | 45 | 0 | 0 | 0 |
| obliqueTopLeft | oblique | 0 | 0 | 0 | 45 | -1 | -1 | 0.3 |
| obliqueTop | oblique | 0 | 0 | 0 | 45 | 0 | -1 | 0.3 |
| obliqueTopRight | oblique | 0 | 0 | 0 | 45 | 1 | -1 | 0.3 |
| obliqueLeft | oblique | 0 | 0 | 0 | 45 | -1 | 0 | 0.3 |
| obliqueRight | oblique | 0 | 0 | 0 | 45 | 1 | 0 | 0.3 |
| obliqueBottomLeft | oblique | 0 | 0 | 0 | 45 | -1 | 1 | 0.3 |
| obliqueBottom | oblique | 0 | 0 | 0 | 45 | 0 | 1 | 0.3 |
| obliqueBottomRight | oblique | 0 | 0 | 0 | 45 | 1 | 1 | 0.3 |
| perspectiveFront | perspective | 0 | 0 | 0 | 45 | 0 | 0 | 0 |
| perspectiveLeft | perspective | 0 | 20 | 0 | 45 | 0 | 0 | 0 |
| perspectiveRight | perspective | 0 | 340 | 0 | 45 | 0 | 0 | 0 |
| perspectiveAbove | perspective | 340 | 0 | 0 | 45 | 0 | 0 | 0 |
| perspectiveBelow | perspective | 20 | 0 | 0 | 45 | 0 | 0 | 0 |
| perspectiveAboveLeftFacing | perspective | 39.306 | 14.338 | 341.124 | 45 | 0 | 0 | 0 |
| perspectiveAboveRightFacing | perspective | 39.306 | 345.662 | 18.876 | 45 | 0 | 0 | 0 |
| perspectiveContrastingLeftFacing | perspective | 10.396 | 43.939 | 356.446 | 45 | 0 | 0 | 0 |
| perspectiveContrastingRightFacing | perspective | 10.396 | 316.061 | 3.554 | 45 | 0 | 0 | 0 |
| perspectiveHeroicLeftFacing | perspective | 348.984 | 14.293 | 2.627 | 45 | 0 | 0 | 0 |
| perspectiveHeroicRightFacing | perspective | 348.984 | 345.707 | 357.373 | 45 | 0 | 0 | 0 |
| perspectiveHeroicExtremeLeftFacing | perspective | 8.122 | 34.461 | 357.091 | 80 | 0 | 0 | 0 |
| perspectiveHeroicExtremeRightFacing | perspective | 8.122 | 325.539 | 2.909 | 80 | 0 | 0 | 0 |
| perspectiveRelaxed | perspective | 309.56 | 0 | 0 | 45 | 0 | 0 | 0 |
| perspectiveRelaxedModerately | perspective | 324.844 | 0 | 0 | 45 | 0 | 0 | 0 |

### Residuals

Distances in points between the 2 x 35 disc centres of the render and those computed from the stored values, with nothing fitted. One pixel of the render is 0.5 pt.

| Preset | Root mean square | Largest |
|---|---|---|
| legacyObliqueTopLeft | 0.24 | 0.46 |
| legacyObliqueTop | 0.23 | 0.42 |
| legacyObliqueTopRight | 0.25 | 0.46 |
| legacyObliqueLeft | 0.20 | 0.45 |
| legacyObliqueFront | 0.14 | 0.40 |
| legacyObliqueRight | 0.20 | 0.42 |
| legacyObliqueBottomLeft | 0.25 | 0.46 |
| legacyObliqueBottom | 0.19 | 0.41 |
| legacyObliqueBottomRight | 0.25 | 0.46 |
| legacyPerspectiveTopLeft | 0.14 | 0.35 |
| legacyPerspectiveTop | 0.14 | 0.28 |
| legacyPerspectiveTopRight | 0.14 | 0.35 |
| legacyPerspectiveLeft | 0.19 | 0.39 |
| legacyPerspectiveFront | 0.19 | 0.39 |
| legacyPerspectiveRight | 0.19 | 0.39 |
| legacyPerspectiveBottomLeft | 0.14 | 0.35 |
| legacyPerspectiveBottom | 0.14 | 0.28 |
| legacyPerspectiveBottomRight | 0.14 | 0.35 |
| orthographicFront | 0.14 | 0.40 |
| isometricTopUp | 0.09 | 0.24 |
| isometricTopDown | 0.09 | 0.25 |
| isometricBottomUp | 0.09 | 0.25 |
| isometricBottomDown | 0.09 | 0.25 |
| isometricLeftUp | 0.11 | 0.40 |
| isometricLeftDown | 0.11 | 0.41 |
| isometricRightUp | 0.11 | 0.40 |
| isometricRightDown | 0.11 | 0.40 |
| isometricOffAxis1Left | 0.12 | 0.34 |
| isometricOffAxis1Right | 0.17 | 0.35 |
| isometricOffAxis1Top | 0.12 | 0.29 |
| isometricOffAxis2Left | 0.17 | 0.35 |
| isometricOffAxis2Right | 0.12 | 0.34 |
| isometricOffAxis2Top | 0.12 | 0.28 |
| isometricOffAxis3Left | 0.12 | 0.34 |
| isometricOffAxis3Right | 0.17 | 0.35 |
| isometricOffAxis3Bottom | 0.12 | 0.28 |
| isometricOffAxis4Left | 0.17 | 0.35 |
| isometricOffAxis4Right | 0.12 | 0.34 |
| isometricOffAxis4Bottom | 0.12 | 0.28 |
| obliqueTopLeft | 0.26 | 0.46 |
| obliqueTop | 0.19 | 0.45 |
| obliqueTopRight | 0.24 | 0.46 |
| obliqueLeft | 0.24 | 0.46 |
| obliqueRight | 0.24 | 0.46 |
| obliqueBottomLeft | 0.26 | 0.46 |
| obliqueBottom | 0.19 | 0.45 |
| obliqueBottomRight | 0.24 | 0.46 |
| perspectiveFront | 0.14 | 0.32 |
| perspectiveLeft | 0.14 | 0.41 |
| perspectiveRight | 0.14 | 0.41 |
| perspectiveAbove | 0.11 | 0.30 |
| perspectiveBelow | 0.11 | 0.30 |
| perspectiveAboveLeftFacing | 0.18 | 0.45 |
| perspectiveAboveRightFacing | 0.18 | 0.45 |
| perspectiveContrastingLeftFacing | 0.17 | 0.40 |
| perspectiveContrastingRightFacing | 0.17 | 0.41 |
| perspectiveHeroicLeftFacing | 0.19 | 0.39 |
| perspectiveHeroicRightFacing | 0.19 | 0.39 |
| perspectiveHeroicExtremeLeftFacing | 0.11 | 0.35 |
| perspectiveHeroicExtremeRightFacing | 0.11 | 0.34 |
| perspectiveRelaxed | 0.08 | 0.19 |
| perspectiveRelaxedModerately | 0.17 | 0.36 |

### Observation effort

Chapter 24 open question 11 asks for the effort of the observation. The cameras took one generated deck (124 pictures) and one export by PowerPoint, inside a task estimated M; no hours were recorded. The light rigs and materials were measured by T10.04.05 and are held by `LightRigPresets` and `MaterialPresets`.
