// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Draws the walls and the floor of a 3D chart (T17.15.05, RR-CHR-170, RR-CHR-171): boxes when they have a thickness, and flat otherwise.</summary>
internal static class WallsAndFloor
{
    /// <summary>Gets the boxes of the back wall, the side wall and the floor. They are outside of the axes.</summary>
    internal static SceneCell[] GetCells(ChartSpace space)
    {
        ArgumentNullException.ThrowIfNull(space);
        (double width, double height, double depth) = (space.Box.Width, space.Box.Height, space.Box.Depth);
        (double floor, double side, double back) = space.Thickness;
        // Each goes on behind the ones that stand in front of it.
        (double left, double right) = space.SideX > 0 ? (0, width + side) : (-side, width);
        return
        [
            space.BackZ > 0 ? new SceneCell(left, right, 0, height, depth, depth + back) : new SceneCell(left, right, 0, height, -back, 0),
            space.SideX > 0 ? new SceneCell(width, width + side, 0, height, 0, depth) : new SceneCell(-side, 0, 0, height, 0, depth),
            new SceneCell(left, right, -floor, 0, space.BackZ > 0 ? 0 : -back, space.BackZ > 0 ? depth + back : depth),
        ];
    }

    /// <summary>Draws the walls and the floor.</summary>
    internal static void Draw(ChartScene scene, ChartSpace space)
    {
        ArgumentNullException.ThrowIfNull(scene);
        ArgumentNullException.ThrowIfNull(space);
        if (scene.Input.Space is not { } input)
        {
            return;
        }

        SceneCell[] cells = GetCells(space);

        // The floor is where the bars start, which is at the side of a chart with horizontal ones.
        bool isLying = space.IsHorizontal;
        ChartWallInput[] walls = [input.BackWall, isLying ? input.Floor : input.SideWall, isLying ? input.SideWall : input.Floor];
        var painter = new SolidPainter(scene, space.Projection, new FaceShading(space.Projection, space.HasRowsAtEnds ? SceneLightKind.Surface : SceneLightKind.Solids, scene.Parameters.Geometry));
        foreach (int i in FaceOrdering.GetOrder(cells, space.Projection))
        {
            if (walls[i].Style.IsEmpty || (i == 2 && !space.HasFloor))
            {
                continue;
            }

            SceneCell cell = cells[i];
            if (walls[i].Thickness > 0)
            {
                painter.Draw(BarSolids.CreateBox(cell), walls[i].Style, walls[i].Pictures);
                continue;
            }

            // A flat wall is seen from both sides.
            ScenePoint[] corners = i switch
            {
                0 => [new(cell.X1, cell.Y1, cell.Z1), new(cell.X2, cell.Y1, cell.Z1), new(cell.X2, cell.Y2, cell.Z1), new(cell.X1, cell.Y2, cell.Z1)],
                1 => [new(cell.X1, cell.Y1, cell.Z1), new(cell.X1, cell.Y1, cell.Z2), new(cell.X1, cell.Y2, cell.Z2), new(cell.X1, cell.Y2, cell.Z1)],
                _ => [new(cell.X1, cell.Y1, cell.Z1), new(cell.X2, cell.Y1, cell.Z1), new(cell.X2, cell.Y1, cell.Z2), new(cell.X1, cell.Y1, cell.Z2)],
            };
            if (BarSolids.GetNormal(corners) is { } normal)
            {
                normal = space.Projection.IsFacing(corners[0], normal) ? normal : normal * -1;
                painter.Draw(new SceneSolid([new SolidFace([.. corners], normal, SolidSide.Front)], IsRound: false), walls[i].Style, walls[i].Pictures);
            }
        }
    }
}
