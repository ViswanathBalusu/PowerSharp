# 3D preset tables

The approximations of chapter 24 section 6.8 use tables that the PowerSharp team measured. No standard publishes their values. The rendering reads them from the core library (`CameraPresets`, `LightRigPresets` and `MaterialPresets`) and from `BevelProfiles` of `PowerSharp.Rendering`.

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

## Light rigs, materials and bevels (T10.04.05, T24.06.02)

The values are those of `LightRigPresets` and `MaterialPresets` of the core library, which the rendering reads. The bevel presets have no highlight and shadow strengths of their own: the rendering lights the measured cross section of each preset (`BevelProfiles` of `PowerSharp.Rendering`, T10.14.01) with these tables.

<!-- light-and-material:begin -->

### Light rigs

Ambient light and each light of a rig as red, green and blue intensities; the direction points from the surface to the light.

| Rig | Ambient | Lights (direction x y z / diffuse / specular) |
|---|---|---|
| LegacyFlat1 | 0.585 0.585 0.585 | 0 0 1 / 0.58 0.58 0.58 / 0.58 0.58 0.58; 0 0 1 / 0.29 0.29 0.29 / 0 0 0; 0 0 -1 / -0.29 -0.29 -0.29 / 0 0 0 |
| LegacyFlat2 | 0.585 0.585 0.585 | -0.70014 -0.70014 0.140028 / 0.58 0.58 0.58 / 0.58 0.58 0.58; 0.980581 0 0.196116 / 0.29 0.29 0.29 / 0 0 0; -0.980581 0 -0.196116 / -0.29 -0.29 -0.29 / 0 0 0 |
| LegacyFlat3 | 0.585 0.585 0.585 | -0.980581 0 0.196116 / 0.58 0.58 0.58 / 0.58 0.58 0.58; 0.980581 0 0.196116 / 0.29 0.29 0.29 / 0 0 0; -0.980581 0 -0.196116 / -0.29 -0.29 -0.29 / 0 0 0 |
| LegacyFlat4 | 0.585 0.585 0.585 | -0.70014 0.70014 0.140028 / 0.58 0.58 0.58 / 0.58 0.58 0.58; 0.980581 0 0.196116 / 0.29 0.29 0.29 / 0 0 0; -0.980581 0 -0.196116 / -0.29 -0.29 -0.29 / 0 0 0 |
| LegacyNormal1 | 0.326 0.326 0.326 | 0 0 1 / 0.672 0.672 0.672 / 0.672 0.672 0.672; 0 0 1 / 0.184 0.184 0.184 / 0 0 0; 0 0 -1 / -0.184 -0.184 -0.184 / 0 0 0 |
| LegacyNormal2 | 0.326 0.326 0.326 | -0.70014 -0.70014 0.140028 / 0.672 0.672 0.672 / 0.672 0.672 0.672; 0.980581 0 0.196116 / 0.184 0.184 0.184 / 0 0 0; -0.980581 0 -0.196116 / -0.184 -0.184 -0.184 / 0 0 0 |
| LegacyNormal3 | 0.326 0.326 0.326 | -0.980581 0 0.196116 / 0.672 0.672 0.672 / 0.672 0.672 0.672; 0.980581 0 0.196116 / 0.184 0.184 0.184 / 0 0 0; -0.980581 0 -0.196116 / -0.184 -0.184 -0.184 / 0 0 0 |
| LegacyNormal4 | 0.326 0.326 0.326 | -0.70014 0.70014 0.140028 / 0.672 0.672 0.672 / 0.672 0.672 0.672; 0.980581 0 0.196116 / 0.184 0.184 0.184 / 0 0 0; -0.980581 0 -0.196116 / -0.184 -0.184 -0.184 / 0 0 0 |
| LegacyHarsh1 | 0.047 0.047 0.047 | 0 0 1 / 0.798 0.798 0.798 / 0.798 0.798 0.798; 0 0 1 / 0.22 0.22 0.22 / 0 0 0 |
| LegacyHarsh2 | 0.047 0.047 0.047 | -0.70014 -0.70014 0.140028 / 0.798 0.798 0.798 / 0.798 0.798 0.798; 0.980581 0 0.196116 / 0.22 0.22 0.22 / 0 0 0 |
| LegacyHarsh3 | 0.047 0.047 0.047 | -0.980581 0 0.196116 / 0.798 0.798 0.798 / 0.798 0.798 0.798; 0.980581 0 0.196116 / 0.22 0.22 0.22 / 0 0 0 |
| LegacyHarsh4 | 0.047 0.047 0.047 | -0.70014 0.70014 0.140028 / 0.798 0.798 0.798 / 0.798 0.798 0.798; 0.980581 0 0.196116 / 0.22 0.22 0.22 / 0 0 0 |
| ThreePoint | 0 0 0 | -0.282908 0.566815 -0.773747 / 0.989 0.989 0.989 / 0.989 0.989 0.989; -0.267058 -0.648142 0.713156 / 1.13 1.13 1.13 / 1.13 1.13 1.13; 0.253062 0.847209 0.467115 / 0.491 0.491 0.491 / 0.491 0.491 0.491 |
| Balanced | 0.124 0.124 0.124 | 0.762004 0.092001 -0.641004 / 0.496 0.496 0.496 / 0.496 0.496 0.496; -0.404834 0.527784 0.746695 / 1.046 1.046 1.046 / 1.046 1.046 1.046; 0.344024 -0.938065 0.041003 / 0.997 0.997 0.997 / 0.997 0.997 0.997 |
| Soft | 0.69 0.69 0.69 | 0.246897 -0.686714 0.683715 / 0.401 0.401 0.401 / 0.801 0.801 0.801; -0.246897 0.686714 -0.683715 / -0.401 -0.401 -0.401 / 0 0 0 |
| Harsh | 0.271 0.271 0.271 | -0.672827 0.670828 0.31192 / 0.878 0.878 0.878 / 0.878 0.878 0.878; -0.73382 -0.593854 0.329919 / 0.879 0.879 0.879 / 0.879 0.879 0.879 |
| Flood | 0.124 0.124 0.124 | -0.762964 0.569973 0.304986 / 1.093 1.093 1.093 / 1.093 1.093 1.093; -0.95861 -0.236904 0.157936 / 1.094 1.094 1.094 / 1.094 1.094 1.094; 0.137988 -0.897923 0.417964 / 0.547 0.547 0.547 / 0.547 0.547 0.547 |
| Contrasting | 1 1 1 | -1 0 0 / 0 0 0 / 1 1 1; 1 0 0 / 0 0 0 / 1 1 1 |
| Morning | 0 0 0 | 0.968836 -0.182969 -0.166972 / 0.894 0.83 0.712 / 0.894 0.83 0.712; -0.619886 0.667877 0.411924 / 0.878 0.838 0.813 / 0 0 0; -0.456805 -0.269885 0.847639 / 0.447 0.442 0.373 / 0 0 0; -0.722962 0.663965 0.19099 / 0.675 0.654 0.599 / 0.675 0.654 0.599 |
| Sunrise | 0 0 0 | -0.622907 0.6669 0.408939 / 0.807 0.696 0.627 / 0 0 0; 0.968523 -0.18191 -0.169916 / 1.489 1.298 0.975 / 0 0 0; -0.456928 -0.268958 0.847867 / 0.448 0.448 0.361 / 0 0 0; -0.724398 0.662364 0.191105 / 0.671 0.631 0.524 / 0.671 0.631 0.524 |
| Sunset | 0 0 0 | -0.721727 0.664748 0.192927 / 0.665 0.14 0.144 / 0.665 0.14 0.144; 0.890314 -0.42515 -0.163058 / 0.746 0.675 0.383 / 0 0 0; -0.62204 0.667042 0.410026 / 0.771 0.633 0.518 / 0 0 0; -0.357172 0.102049 0.928447 / 0.444 0.433 0.314 / 0 0 0 |
| Chilly | 0.102 0.102 0.102 | -0.722141 0.66513 0.190037 / 0.327 0.336 0.342 / 0.327 0.336 0.342; 0.799806 -0.57686 -0.16596 / 0.408 0.448 0.479 / 0.408 0.448 0.479; -0.15295 -0.353884 0.922698 / 0.447 0.447 0.447 / 0 0 0; -0.612812 0.673793 0.412873 / 1.008 0.999 1.123 / 0 0 0 |
| Freezing | 0 0 0 | -0.62204 0.667042 0.410026 / 0.642 0.627 0.891 / 0 0 0; 0.968284 -0.183054 -0.17005 / 0.952 1.169 1.343 / 0.952 1.169 1.343; -0.454957 -0.268975 0.848921 / 0.359 0.451 0.449 / 0 0 0; -0.722278 0.665256 0.189073 / 0.522 0.563 0.659 / 0.522 0.563 0.659 |
| Flat | 1 1 1 | -0.755245 0.642209 0.131043 / 0 0 0 / 2.55 2.55 2.55; -0.675131 0.665129 0.319062 / 0 0 0 / 0.985 0.985 0.985; 0.860125 0.003 -0.510074 / 0 0 0 / 2.02 2.42 2.73; -0.162943 -0.953669 0.252912 / 0 0 0 / 0.825 0.825 0.825 |
| TwoPoint | 0.248 0.248 0.248 | -0.404958 0.525946 0.747923 / 0.831 0.831 0.831 / 0.831 0.831 0.831; 0.239852 -0.893448 0.379765 / 0.292 0.292 0.292 / 0.292 0.292 0.292 |
| Glow | 0.99 0.99 0.99 | -1 0 0 / 0.995 0.995 0.995 / 0.995 0.995 0.995; 1 0 0 / 0.695 0.695 0.695 / 0.695 0.695 0.695 |
| BrightRoom | 1.492 1.492 1.492 | -1 0 0 / 0.993 0.993 0.993 / 0 0 0; 1 0 0 / 0.494 0.494 0.494 / 0 0 0; 0 0 1 / -0.505 -0.505 -0.505 / 0 0 0; -0.18496 0.821823 0.538884 / 0 0 0 / 1 1 1 |

### Directions

| Direction | Turn of the rig in degrees, clockwise |
|---|---|
| TopLeft | 315 |
| Top | 0 |
| TopRight | 45 |
| Left | 270 |
| Right | 90 |
| BottomLeft | 225 |
| Bottom | 180 |
| BottomRight | 135 |

### Materials

| Material | Ambient | Diffuse | Emission | Specular | Exponent | Model | Tint | Whitening | Facing opacity | Edge opacity | Opacity exponent | Edge level | Edge strength | Edge exponent |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| LegacyMatte | 1 | 1 | 0 | 0 | 1 | Reflection | 0 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |
| LegacyPlastic | 1 | 1 | 0 | 0.973 | 31.3 | HalfVector | 0 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |
| LegacyMetal | 0.66 | 0.665 | 0 | 0 | 31.4 | HalfVector | 0.976 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |
| LegacyWireframe | 1 | 1 | 0 | 0 | 1 | Reflection | 0 | 0 | 0 | 0 | 1 | 0 | 0 | 1 |
| Matte | 1 | 1 | 0 | 0 | 1 | Reflection | 0 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |
| Plastic | 1 | 1 | 0 | 0.576 | 11.8 | Reflection | 0 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |
| Metal | 1 | 1 | 0 | 1.27 | 11.7 | Reflection | -0.32 | 0 | 1 | 1 | 1 | 1 | 0.976 | 4.05 |
| WarmMatte | 1 | 1 | 0 | 0.291 | 8 | Reflection | 0 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |
| TranslucentPowder | 1 | 1 | 0 | 0.297 | 10 | HalfVector | 0 | 0 | 0.7 | 0 | 1 | 1 | 0.96 | 2 |
| Powder | 1 | 1 | 0 | 0.296 | 10 | HalfVector | 0 | 0.5 | 1 | 1 | 1 | 1 | 0.965 | 2 |
| DarkEdge | 1 | 1 | 0 | 0.888 | 31.6 | Reflection | 0 | 0 | 1 | 1 | 1 | 0 | 1 | 2 |
| SoftEdge | 1 | 1 | 0 | 0.888 | 31.7 | Reflection | 0 | 0 | 1 | 0.18 | 9.3 | 1 | 0.89 | 3.97 |
| Clear | 0.98 | 0.98 | 0 | 0.562 | 19.3 | Reflection | 0 | 0 | 0.095 | 1 | 1 | 0 | 0.63 | 6.9 |
| Flat | 0 | 0 | 1 | 0.68 | 43 | Reflection | 0 | 0 | 1 | 1 | 1 | 0 | 0.87 | 3.65 |
| SoftMetal | 1 | 1 | 0 | 0.482 | 7.95 | Reflection | 0.498 | 0 | 1 | 1 | 1 | 0 | 0 | 1 |

### Bevels

The tilt of the surface in degrees at 60 places from the outer to the inner edge of the bevel: place i is at (i + 0.75) / 60 of its width. A positive tilt faces away from the shape, a negative one its middle.

| Bevel | Tilt |
|---|---|
| RelaxedInset | 83 78 75.5 72.5 70 68 65.5 63 60.5 59.5 57.5 56 53 52 50.5 49 47 45 44 42 40 38.5 37 35 34 32.5 31 29.5 28 26.5 -48 -50.5 -50.5 -50.5 -50.5 -50.5 -50 -49.5 -49 -48 -47 -46 -44.5 -42 -40 -38 -35 -32 -29 -26 -22.5 -19 -16.5 -14 -10.5 -8 -6 -4 -2 0 |
| Circle | 81 75.5 72 69 66 64.5 61.5 60.5 58.5 57 54.5 53 51.5 50 49 47 46 44 43 42 41 40 38 37 35.5 34.5 33 32 31 30 29 28 27 26 24.5 23 22 21.5 20.5 19.5 18.5 17.5 16.5 16 15 13.5 12 11.5 11 10 9 8 7 6 5 4 3 2 1 0 |
| Slope | 79 78 78 78 78 78 78 75 70 63.5 56 48 39 31 22.5 17 11 8 6 4.5 3 0.5 0 0 0 0 0 0 0 0 -2 -3.5 -5.5 -7.5 -9.5 -15.5 -20.5 -28 -36 -45 -53.5 -60.5 -68 -74 -77 -78 -78 -78 -78 -78 -78 -78 -70.5 -57 -45 -34.5 -25.5 -16 -7 -1 |
| Cross | 52.5 41 29.5 19 10 0.5 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 1 11 20 31.5 43 57 81.5 54 42 31 20 11 1 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 |
| Angle | 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 45 |
| SoftRound | 85 83 81 79.5 77 74.5 70 63 41 -14.5 -37 -49.5 -56 -59 -60.5 -61 -61 -60.5 -59.5 -58 -57 -56 -55 -53.5 -52 -50.5 -49 -47 -46 -44 -42 -41 -39 -37.5 -36 -34 -32 -31 -29 -28 -26.5 -25 -23 -21 -20 -18.5 -17 -15 -14.5 -12.5 -11 -10 -8 -7.5 -6 -5 -3.5 -3 -2 -0.5 |
| Convex | 48 34 18.5 12.5 6 1 2.5 5 7.5 10 12 13.5 15 17 18.5 21 22 24 26 27 29 30 31.5 33 34 35.5 36.5 38 39 40 41.5 42.5 43.5 44.5 45 46 47 48 49 50 51 52 53 54 55.5 57 58 59.5 61 62 65 67 71 83 57 39 24.5 14.5 8 1 |
| CoolSlant | 76 71.5 69 68 67 67 66 65.5 65.5 65.5 65 65 65 65 65 64 61 58 55.5 52 48.5 45 41 37 33 29 25.5 21 17 13 10 6.5 3.5 2 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 |
| Divot | 81 77 74 72.5 70.5 68.5 67 65 63 62 60 58 56 53 50 47 45 43 41 39 37 35 33 31 29 27 24.5 22 20 17.5 15 12 -29.5 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 72.5 33 26.5 19 12 10 7 3.5 1 |
| Riblet | 80 74 70.5 68 65 62.5 61 60 59 57.5 56 54.5 53.5 53 52 51 50 49 48 47 46 45 45 44 43.5 42 41 39.5 37 34.5 31.5 28 25 21 17 14.5 11 8 6 4 3 1.5 1 0 0 0 0 0 0 0 0 0 6 20 54 59.5 32 15 8.5 2 |
| HardEdge | 80 79 79 79 79 79 79 79 79 77 46 25.5 13.5 7 3 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 0 -2 -14 -39 -64 -51.5 -44 -39 -34 -30.5 -27 -24.5 -22 -19.5 -17 -15 -13 -11.5 -9 -8 -6 -4.5 -3 -2 -0.5 |
| ArtDeco | 71.5 63 57 53 48 44 41 37 33.5 31 27 24 21 18 15.5 12 9 6.5 3 48 77 71 67 64 60 57.5 56 53 51 49 46.5 44.5 43 41 39 37 35.5 34 32 31 29 27.5 26 24 22.5 21 19.5 18 16 15 14 12 11 9 7.5 6 4.5 3 2 0 |

<!-- light-and-material:end -->
