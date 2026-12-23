# Transitions and animation timing: measured values for later work

Notes of S20.28 and S20.29, 2026-12-23. PowerPoint 16.0 build 20625, 32-bit, from an Office Home & Business 2019 retail installation. How the frames were made is in [animation-reference-frames.md](../testing/animation-reference-frames.md), which also has the score of each kind.

## When our frames fit best

Each frame of PowerPoint's video was compared with ours at its own moment and at moments up to 0.18 of the duration earlier and later, in steps of 0.02. A cell has the SSIM at the moment itself, the best SSIM, and how much later (+) or earlier (-) our best frame is, as a part of the duration. A small gain means that the timing is right and the shape differs. Cover, Pull and Comb are left out, because their fast fronts need finer steps, and Reveal, whose timing through black was corrected afterwards.

| Transition | near 0.275 | near 0.5225 | near 0.77 |
|---|---|---|---|
| Blinds (Horizontal) | 0.66 to 0.72, +0.02 | 0.53 to 0.59, -0.04 | 0.96 to 0.98, -0.12 |
| Blinds (Vertical) | 0.68 to 0.73, +0.02 | 0.55 to 0.62, -0.04 | 0.97 to 0.97, -0.10 |
| Checker (Horizontal) | 0.73 to 0.80, -0.18 | 0.40 to 0.42, +0.12 | 0.88 to 0.93, +0.10 |
| Checker (Vertical) | 0.76 to 0.78, -0.18 | 0.37 to 0.40, -0.04 | 0.77 to 0.89, +0.16 |
| Ripple (Center) | 0.98 to 0.98, +0.02 | 0.89 to 0.93, -0.04 | 0.82 to 0.94, -0.12 |
| Ripple (RightUp) | 0.97 to 0.97, +0.02 | 0.87 to 0.93, -0.04 | 0.84 to 0.93, -0.12 |
| Ripple (LeftUp) | 0.95 to 0.96, +0.02 | 0.91 to 0.94, -0.04 | 0.78 to 0.96, -0.12 |
| Ripple (LeftDown) | 0.97 to 0.97, +0.02 | 0.88 to 0.92, -0.04 | 0.79 to 0.93, -0.12 |
| Ripple (RightDown) | 0.96 to 0.96, +0.02 | 0.87 to 0.93, -0.04 | 0.82 to 0.93, -0.12 |
| Gallery (Left) | 0.65 to 0.69, -0.04 | 0.79 to 0.79, +0.00 | 0.60 to 0.62, +0.02 |
| Gallery (Right) | 0.58 to 0.62, -0.02 | 0.81 to 0.81, +0.00 | 0.64 to 0.67, +0.02 |
| Conveyor (Left) | 0.85 to 0.85, -0.02 | 0.77 to 0.77, +0.00 | 0.81 to 0.81, +0.00 |
| Conveyor (Right) | 0.75 to 0.75, -0.02 | 0.80 to 0.80, +0.00 | 0.85 to 0.85, +0.02 |
| Doors (Vertical) | 0.71 to 0.74, +0.04 | 0.69 to 0.81, -0.02 | 0.99 to 0.99, +0.00 |
| Doors (Horizontal) | 0.56 to 0.59, +0.02 | 0.61 to 0.64, -0.02 | 1.00 to 1.00, +0.00 |
| Window (Vertical) | 0.75 to 0.77, +0.06 | 0.76 to 0.87, -0.06 | 0.98 to 0.98, +0.00 |
| Window (Horizontal) | 0.59 to 0.61, +0.04 | 0.74 to 0.77, -0.06 | 0.97 to 0.98, +0.08 |
| Warp (In) | 0.78 to 0.81, +0.08 | 0.66 to 0.79, -0.02 | 0.66 to 0.87, -0.04 |
| Warp (Out) | 0.55 to 0.68, +0.04 | 0.53 to 0.63, +0.02 | 0.82 to 0.88, -0.06 |
| Flythrough (In, Bounce = False) | 0.79 to 0.81, +0.12 | 0.78 to 0.90, -0.06 | 0.69 to 0.97, -0.06 |
| Flythrough (Out, Bounce = False) | 0.69 to 0.98, +0.06 | 0.78 to 0.89, +0.08 | 0.80 to 0.87, -0.10 |
| Flythrough (In, Bounce = True) | 0.80 to 0.86, +0.08 | 0.73 to 0.88, -0.16 | 0.92 to 0.95, -0.02 |
| Flythrough (Out, Bounce = True) | 0.79 to 0.93, +0.02 | 0.87 to 0.93, +0.02 | 0.77 to 0.97, +0.14 |
| Ferris (Left) | 0.66 to 0.73, +0.18 | 0.97 to 0.98, -0.02 | 0.76 to 0.81, -0.18 |
| Ferris (Right) | 0.79 to 0.84, +0.18 | 0.95 to 0.97, -0.02 | 0.56 to 0.69, -0.16 |
| Switch (Left) | 0.55 to 0.60, -0.02 | 0.78 to 0.79, -0.02 | 0.66 to 0.67, -0.02 |
| Switch (Right) | 0.56 to 0.60, -0.02 | 0.80 to 0.80, -0.04 | 0.62 to 0.68, -0.02 |
| Switch (Right) | 0.51 to 0.55, -0.02 | 0.81 to 0.82, -0.02 | 0.68 to 0.71, +0.02 |
| Switch (Right) | 0.56 to 0.60, -0.02 | 0.80 to 0.80, -0.04 | 0.62 to 0.68, -0.02 |
| Flip (Left) | 0.74 to 0.74, +0.00 | 0.78 to 0.78, +0.00 | 0.82 to 0.89, -0.04 |
| Flip (Right) | 0.78 to 0.78, +0.00 | 0.77 to 0.77, +0.00 | 0.75 to 0.88, -0.04 |
| Flip (Right) | 0.75 to 0.75, +0.00 | 0.82 to 0.82, +0.00 | 0.81 to 0.94, -0.04 |
| Flip (Right) | 0.78 to 0.78, +0.00 | 0.77 to 0.77, +0.00 | 0.75 to 0.88, -0.04 |
| Cube (Left) | 0.74 to 0.81, +0.02 | 0.58 to 0.58, +0.00 | 0.81 to 0.81, +0.00 |
| Cube (Up) | 0.64 to 0.72, +0.02 | 0.59 to 0.59, +0.00 | 0.82 to 0.82, +0.00 |
| Cube (Right) | 0.74 to 0.78, +0.02 | 0.57 to 0.57, +0.00 | 0.82 to 0.82, +0.00 |
| Cube (Down) | 0.34 to 0.67, +0.12 | 0.60 to 0.60, +0.00 | 0.82 to 0.82, +0.00 |
| Rotate (Left) | 0.83 to 0.87, +0.02 | 0.70 to 0.70, +0.00 | 0.86 to 0.86, +0.00 |
| Rotate (Up) | 0.73 to 0.79, +0.02 | 0.67 to 0.67, +0.00 | 0.86 to 0.86, +0.00 |
| Rotate (Right) | 0.84 to 0.85, +0.02 | 0.70 to 0.70, +0.00 | 0.88 to 0.88, +0.00 |
| Rotate (Down) | 0.73 to 0.79, +0.02 | 0.67 to 0.67, +0.00 | 0.85 to 0.85, +0.00 |
| Box (Left) | 0.67 to 0.67, +0.00 | 0.64 to 0.64, +0.00 | 0.62 to 0.67, -0.02 |
| Box (Up) | 0.67 to 0.67, +0.00 | 0.61 to 0.62, +0.02 | 0.73 to 0.74, +0.02 |
| Box (Right) | 0.71 to 0.71, +0.00 | 0.62 to 0.62, +0.00 | 0.62 to 0.64, -0.02 |
| Box (Down) | 0.68 to 0.68, +0.00 | 0.61 to 0.62, +0.02 | 0.74 to 0.74, +0.02 |
| Orbit (Left) | 0.81 to 0.81, +0.00 | 0.79 to 0.79, +0.00 | 0.80 to 0.80, +0.00 |
| Orbit (Up) | 0.81 to 0.81, +0.00 | 0.75 to 0.75, +0.00 | 0.85 to 0.85, +0.00 |
| Orbit (Right) | 0.85 to 0.85, +0.00 | 0.79 to 0.79, +0.00 | 0.82 to 0.82, +0.00 |
| Orbit (Down) | 0.81 to 0.81, +0.00 | 0.75 to 0.75, +0.00 | 0.85 to 0.85, +0.00 |
| Pan (Left) | 0.90 to 0.90, +0.00 | 0.88 to 0.88, +0.00 | 0.77 to 0.98, +0.04 |
| Pan (Up) | 0.92 to 0.92, +0.00 | 0.88 to 0.88, +0.00 | 0.82 to 0.96, +0.04 |
| Pan (Right) | 0.89 to 0.89, +0.00 | 0.88 to 0.88, +0.00 | 0.77 to 0.97, +0.04 |
| Pan (Down) | 0.92 to 0.92, +0.00 | 0.88 to 0.88, +0.00 | 0.82 to 0.96, +0.04 |
| FallOver (InvertX = False, InvertY = False) | 0.86 to 0.91, +0.16 | 0.68 to 0.80, +0.06 | 0.70 to 0.79, +0.04 |
| FallOver (InvertX = True, InvertY = False) | 0.81 to 0.86, +0.16 | 0.56 to 0.67, +0.06 | 0.57 to 0.68, +0.10 |
| Drape (InvertX = False, InvertY = False) | 0.99 to 1.00, -0.18 | 0.56 to 0.77, +0.18 | 0.71 to 0.73, -0.12 |
| Drape (InvertX = True, InvertY = False) | 0.98 to 0.99, -0.18 | 0.70 to 0.85, +0.18 | 0.83 to 0.83, -0.06 |
| Curtains (InvertX = False, InvertY = False) | 0.64 to 0.64, +0.00 | 0.64 to 0.64, -0.16 | 0.77 to 0.79, -0.02 |
| Wind (InvertX = True, InvertY = False) | 0.46 to 0.48, +0.04 | 0.49 to 0.63, +0.18 | 0.98 to 0.98, +0.02 |
| Wind (InvertX = False, InvertY = False) | 0.61 to 0.61, +0.04 | 0.58 to 0.63, +0.16 | 0.97 to 0.98, +0.02 |
| Prestige (InvertX = False, InvertY = False) | 0.99 to 0.99, -0.18 | 0.33 to 0.63, -0.16 | 0.96 to 0.97, +0.02 |
| Crush (InvertX = False, InvertY = False) | 0.51 to 0.53, +0.16 | 0.77 to 0.78, +0.18 | 0.78 to 0.83, +0.18 |
| PeelOff (InvertX = False, InvertY = False) | 0.97 to 0.97, -0.02 | 0.76 to 0.87, -0.08 | 0.95 to 0.95, +0.00 |
| PeelOff (InvertX = True, InvertY = False) | 0.94 to 0.94, -0.04 | 0.69 to 0.75, -0.08 | 0.96 to 0.96, +0.06 |
| PageCurlSingle (InvertX = False, InvertY = False) | 0.88 to 0.90, -0.18 | 0.72 to 0.74, +0.02 | 0.97 to 0.97, +0.04 |
| PageCurlSingle (InvertX = True, InvertY = False) | 0.76 to 0.86, -0.18 | 0.53 to 0.56, +0.18 | 0.97 to 0.97, +0.04 |
| PageCurlDouble (InvertX = False, InvertY = False) | 0.87 to 0.94, +0.08 | 0.85 to 0.87, +0.02 | 0.90 to 0.95, +0.04 |
| PageCurlDouble (InvertX = True, InvertY = False) | 0.72 to 0.84, +0.08 | 0.83 to 0.84, +0.06 | 0.96 to 0.98, +0.06 |
| Airplane (InvertX = True, InvertY = False) | 0.78 to 0.79, -0.02 | 0.86 to 0.86, -0.02 | 0.81 to 0.87, +0.18 |
| Airplane (InvertX = False, InvertY = False) | 0.73 to 0.74, +0.18 | 0.83 to 0.83, +0.04 | 0.80 to 0.87, +0.18 |
| Origami (InvertX = True, InvertY = False) | 0.81 to 0.81, -0.10 | 0.79 to 0.80, +0.04 | 0.97 to 0.97, -0.04 |
| Origami (InvertX = False, InvertY = False) | 0.75 to 0.75, -0.10 | 0.75 to 0.78, +0.18 | 0.96 to 0.96, +0.02 |

What this says:

- Pan: our last quarter is 0.04 late; at the best moment the score is 0.96 to 0.98 instead of 0.77 to 0.82.
- Ripple: our wave is 0.12 too far near the end, and 0.04 in the middle.
- Page Curl Double: ours is 0.08 late at the start, and up to 0.06 later on.
- Flythrough and Warp: the best moments go both ways, so the curve has another form and not only another start.
- Cube, Box, Rotate and Orbit: the moments are right, apart from Cube down below, so what differs is the shape of the picture; the cause was not measured.

## Two frames of the videos that are out of order

- Motion path Turn Down, frame 18: the shape has moved (0.247, 0.100) of the slide, and only (0.234, 0.078) in frame 21. The mirrored Turn Up runs evenly.
- Cube down, frame 9: the best fit is 0.12 later; for the three other directions it is 0.02.

## Memory of reading and writing a timing

The slide of the budgets has 200 effects. In a profile before the deck got its present effects, the tree of the timing had 13,617 elements, 10,974 attributes and 387,781 characters:

| Step | Bytes |
|---|---|
| Load in all | 11,263,488 |
| One copy of the tree | 1,486,032 |
| Reading the model from the tree | 2,046,792 |
| Making the tree from the model and merging it with what was read | 13,609,704 |
| Telling a changed timing from one in another form, which makes the tree a second time | 29,237,080 with the step above |
| Taking out namespace declarations | 5,011,488, before it was rewritten without LINQ |
| Save after a change | 46,776,144 |

The next step for NFR-ANI-002 is to find out during the merge whether anything changed, which saves the second tree. The budget itself needs a writer that works on the stream.