# Reference frames of animations and transitions

`PresetFrameTests` and `TransitionFrameTests` compare what PowerSharp draws with frames of videos that PowerPoint exported (TR-ANI-008, S20.28). This page says how the frames are made, how they are compared, and what came out.

## How the frames are made

Windows, PowerPoint and the .NET SDK are needed. Decks, videos and pictures do not go into git.

1. `corpus/animation/frames/New-FrameDecks.ps1 $app <folder> <deck>` makes a deck through the object model of PowerPoint and exports it as a video with 30 frames per second and 640 by 360 pixels. The decks are `frames-presets`, with a slide for each preset of FR-ANI-177, and `frames-transitions-1` to `-4`, with a slide for each number of `PpEntryEffect`. Every effect and transition takes 1.2 seconds.
2. `dotnet run tools/VideoFrames/VideoFrames.cs -- diff <video>` prints how much each frame differs from the one before. The first frames of the slides are read from that and written to a text file, one number on each line.
3. `dotnet run tools/VideoFrames/VideoFrames.cs -- sheet <video> <starts.txt> 9,18,27 <sheet.png>` takes three frames of each slide, 320 by 180 pixels, and puts them into one picture.
4. The deck and the picture go into the corpus (`corpus add`), and their hashes into `corpus/animation/frames/manifest.json`, which also has the version of PowerPoint, the date, the author and the license. `ReferenceFrameManifestTests` checks it.

The clock of an exported video is not exact: each frame shows 33 ms of the show, not 33⅓. An effect stands still in its frame 0. A transition is one frame ahead: its frame 0 already shows 33 ms. The wipe shows this best, because its front moves evenly, and every other kind has the same shift. `firstFrameMilliseconds` of the manifest has it, so the frames 9, 18 and 27 show 25%, 50% and 74% of an effect, and 28%, 52% and 77% of a transition.

The frames in the corpus are from PowerPoint 16.0 build 20625, 32-bit, from an Office Home & Business 2019 retail installation, made on 2026-12-23.

## How they are compared

A frame is drawn with the managed rasterizer at 320 by 180 pixels, and SSIM is computed from both pictures (`Ssim.Compute`: luma, windows of 11 by 11 pixels, the mean of all windows). 1 is equal. The slides of the transitions have twelve boxes with sharp edges, which makes the measure hard on purpose: a picture that is only shifted by three pixels gets about 0.85.

The start of a slide in the video is known to a frame, and the front of a fast cover moves half a pixel in a millisecond. So where a score is below the limit, the best score of the moments within one frame, 33 ms, counts. A picture that is black in PowerPoint is compared by its darkness, because its structure is only the noise of the video.

The limit is 0.90 for presets and for kinds that `TransitionComposer.GetFidelity` calls `Exact`, and 0.75 for `Approximate` kinds. Where a kind cannot reach it, the test has a lower limit or none, with the reason, and the kind is in the table below. The limits are steps with a meaning and not the scores that came out. Control tests show that a wrong direction, a moment that is 0.12 seconds late and a wrong slide fall below them.

Set `POWERSHARP_FRAME_SCORES` to a file name to get all scores as tab-separated text.

## Transitions

The lowest and the mean score of all directions and moments of a kind, the mean score of a plain fade in its place, the limit of the test, and the reason where the limit is not the usual one.

| Kind | Lowest | Mean | Plain fade | Limit | Why no higher limit |
|---|---|---|---|---|---|
| Cut | 1.00 | 1.00 | 0.58 | 0.90 |  |
| Circle | 0.99 | 0.99 | 0.83 | 0.90 |  |
| Wedge | 0.99 | 0.99 | 0.80 | 0.90 |  |
| Split | 0.99 | 0.99 | 0.87 | 0.90 |  |
| Diamond | 0.99 | 0.99 | 0.86 | 0.90 |  |
| Wipe | 0.99 | 0.99 | 0.89 | 0.90 |  |
| Strips | 0.99 | 0.99 | 0.91 | 0.90 |  |
| WheelReverse | 0.99 | 0.99 | 0.74 | 0.90 |  |
| Push | 0.98 | 0.99 | 0.55 | 0.90 |  |
| Plus | 0.99 | 0.99 | 0.77 | 0.90 |  |
| Fade | 0.96 | 0.99 | 0.78 | 0.90 |  |
| Wheel | 0.98 | 0.99 | 0.72 | 0.90 |  |
| Zoom | 0.96 | 0.98 | 0.77 | 0.90 |  |
| Newsflash | 0.97 | 0.98 | 0.54 | 0.90 |  |
| Pull | 0.91 | 0.97 | 0.72 | 0.90 |  |
| Flash | 0.94 | 0.96 | 0.72 | 0.75 |  |
| Comb | 0.91 | 0.96 | 0.73 | 0.90 |  |
| Cover | 0.92 | 0.96 | 0.69 | 0.90 |  |
| Ripple | 0.78 | 0.89 | 0.78 | 0.75 |  |
| PeelOff | 0.69 | 0.88 | 0.82 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Pan | 0.77 | 0.86 | 0.67 | 0.75 |  |
| Reveal | 0.76 | 0.86 | 0.62 | 0.75 |  |
| PageCurlDouble | 0.72 | 0.86 | 0.79 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Origami | 0.75 | 0.84 | 0.66 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Orbit | 0.75 | 0.81 | 0.57 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Conveyor | 0.75 | 0.81 | 0.67 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| PageCurlSingle | 0.53 | 0.80 | 0.82 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Airplane | 0.72 | 0.80 | 0.64 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Window | 0.59 | 0.80 | 0.77 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Drape | 0.56 | 0.80 | 0.77 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Flythrough | 0.69 | 0.78 | 0.68 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Ferris | 0.56 | 0.78 | 0.66 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Flip | 0.74 | 0.78 | 0.53 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Rotate | 0.67 | 0.78 | 0.57 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Prestige | 0.33 | 0.76 | 0.83 | none | the form of the bent or broken page and its light are drawn from the public description |
| Doors | 0.56 | 0.76 | 0.62 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Blinds | 0.53 | 0.72 | 0.65 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Random | 0.59 | 0.72 | 0.77 | none | PowerPoint chooses the kind at random |
| FallOver | 0.56 | 0.70 | 0.68 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Crush | 0.51 | 0.69 | 0.57 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Curtains | 0.64 | 0.68 | 0.59 | 0.50 | the form of the bent or broken page and its light are drawn from the public description |
| Wind | 0.46 | 0.68 | 0.68 | none | the form of the bent or broken page and its light are drawn from the public description |
| Gallery | 0.58 | 0.68 | 0.43 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Cube | 0.35 | 0.67 | 0.44 | 0.50 | pieces turn in space, and the distance of the eye is an approximation; one frame of the direction down, where the video is ahead, does not count |
| Warp | 0.54 | 0.67 | 0.54 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Switch | 0.51 | 0.66 | 0.51 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Box | 0.60 | 0.66 | 0.36 | 0.50 | pieces turn in space, and the distance of the eye is an approximation |
| Checker | 0.38 | 0.65 | 0.63 | none | each square starts to turn at its own moment, by a rule that is not known |
| RandomBar | 0.22 | 0.58 | 0.74 | none | PowerPoint chooses pieces or their moments at random |
| Glitter | 0.15 | 0.51 | 0.50 | none | PowerPoint chooses pieces or their moments at random |
| Fracture | 0.39 | 0.51 | 0.62 | none | PowerPoint chooses pieces or their moments at random |
| Honeycomb | 0.09 | 0.34 | 0.16 | none | does not match: the pieces, their ways and their number are only known from the public description |
| Dissolve | 0.18 | 0.27 | 0.44 | none | PowerPoint chooses pieces or their moments at random |
| Shred | 0.01 | 0.08 | 0.10 | none | does not match: the pieces, their ways and their number are only known from the public description |
| Vortex | 0.01 | 0.06 | 0.04 | none | does not match: the pieces, their ways and their number are only known from the public description |

A limit of 0.75 allows edges that are off by a few of the 320 pixels. At 0.50 the pieces are the same ones in about the same places; the picture of a wrong slide stays below that (0.34 in the control test). Kinds without a limit do not match PowerPoint picture by picture. The kinds that a plain fade would be nearer to PowerPoint than ours by this measure are: Dissolve, Fracture, PageCurlSingle, Prestige, Random, RandomBar, Shred, Wind. SSIM punishes a sharp edge in a wrong place more than a blurred one. They are drawn all the same, because a fade would hide which transition it is; for Shred, only the idea is the same.

Morph is not in the table. Its frames depend on the shapes, and values that were read from videos are in `MorphGeometryTests` and `MorphTextTests`.

## Presets

| Presets | Lowest | Limit | Why no higher limit |
|---|---|---|---|
| the other 60 | 0.95 | 0.90 | |
| Random Bars, both directions | 0.74 | none | PowerPoint chooses the bars at random; that their share is right is tested in `AnimatedFilterTests` |
| Zoom from the screen, in and out | 0.75 | 0.70 | the font of the tests has wider letters than Arial, and they are enlarged up to fourfold |
| Turn Down | 0.78 | 0.70 | the frame 18 of the video is out of order: the shape is farther there than in the frame 21; the mirrored Turn Up runs evenly |