# Connector routes measured in PowerPoint

`measured.json` holds what PowerPoint wrote for 1,722 connectors: preset, frame, rotation, flips, adjust values and connection sites. The tests of the connector engine (S09.11, TR-SHP-006) compare their
own results with it. The decks themselves are not kept.

- Tool: PowerPoint 16.0 build 20625 (Office Home & Business 2019), driven through its object model without a window, 2026-12-21.
- Author: PowerSharp team. License: MIT.

| Set | Cases | What |
|---|---|---|
| `sides`, `gaps` | 480 | Two upright rectangles, every pair of sides, 25 places of the second one and 5 small gaps |
| `curved` | 64 | The same with curved connectors, at 4 places |
| `turned` | 24 | The first rectangle turned by 20 to 200 degrees |
| `free` | 136 | One free end, 40 of them the start |
| `rects`, `inline` | 510 | Random rectangles and sides; `inline` has both ends on the same side with one shape in the way |
| `shapes` | 240 | Nine kinds of shapes, a part of them turned |
| `reroute`, `random` | 256 | The command Reroute Connectors, on rectangles and on random shapes, for straight, bent and curved connectors |
| `moved` | 12 | The second shape moved after the connector was glued, for half of them after its bend was moved to 25 % |

## Make it again

`New-ConnectorCases.ps1 cases.json` makes the cases with a fixed seed, `Measure-Connectors.ps1 $app cases.json <folder>` makes the deck with a `PowerPoint.Application` object, and
`Read-Connectors.ps1 cases.json connectors.pptx measured.json` reads the result. `Measure-Follow.ps1` and `Read-Follow.ps1` do the same for the changes of a glued shape that `ConnectorUpdaterTests` lists.

## What the measurements say

- Lines that pass a shape are 18 points away from its frame, and lines between two shapes are in the middle of the gap. The frames are those without the rotation of the shapes.
- A site that points at 45 degrees between two axes counts as the next axis clockwise.
- Reroute takes the two sites with the least straight distance, for all three kinds of connectors. PowerPoint refuses the command when an end is free.
- A shape that moves, grows or turns resets the bends of its connectors; a group that is moved, turned or resized with the connector and both shapes inside does not, and neither does grouping or ungrouping.
- A site that moves because an adjust value of its shape was set through the object model leaves the end of the connector behind. PowerSharp lets the end follow.
- PowerPoint writes rotations of 0, 90, 180 and 270 degrees; PowerSharp writes 0 and 90 with other flips, which is the same picture (FR-SHP-187).
