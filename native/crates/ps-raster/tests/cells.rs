//! Fixed-point edges, cells and signed coverage against values worked out by hand (T26.05.03, FR-RAS-041, FR-RAS-044).
#![allow(
    clippy::expect_used,
    clippy::indexing_slicing,
    clippy::panic,
    clippy::unwrap_used,
    reason = "a helper of a test fails the test"
)]

use ps_geom::path::Edge;
use ps_raster::cells::{Cell, CellBuffer, add_edge};
use ps_raster::edges::{FixedEdge, PixelBox, clip};
use ps_raster::fixed::to_fixed;
use ps_raster::sweep::{Run, sweep_row};
use ps_raster::{
    ACCOUNTING_THRESHOLD_BYTES, Budget, BudgetError, Buffer, Cancel, FillOptions, FillRule,
    PathCoverage, RasterError,
};

const BOX: PixelBox = PixelBox {
    left: 0,
    top: 0,
    right: 8,
    bottom: 4,
};

fn budget() -> Budget {
    Budget::new(1 << 30)
}

fn fixed(x0: i32, y0: i32, x1: i32, y1: i32) -> FixedEdge {
    FixedEdge { x0, y0, x1, y1 }
}

/// The cells of edges in a box.
fn cells(edges: &[FixedEdge], bounds: PixelBox) -> CellBuffer {
    let budget = budget();
    let mut cells = CellBuffer::new();
    cells.reset(Some(bounds), &budget).unwrap();
    for edge in edges {
        add_edge(*edge, &mut cells, &budget).unwrap();
    }
    cells
}

/// (column, cover, area) of the cells of a row.
fn row(cells: &CellBuffer, row: i32) -> Vec<(i32, i32, i32)> {
    cells
        .row(row)
        .map(
            |Cell {
                 column,
                 cover,
                 area,
             }| (column, cover, area),
        )
        .collect()
}

fn clipped(points: &[[f32; 2]], bounds: PixelBox) -> Vec<FixedEdge> {
    let next = points.iter().cycle().skip(1);
    let edges: Vec<Edge> = points
        .iter()
        .zip(next)
        .map(|(&from, &to)| Edge { from, to })
        .collect();
    let mut output = Buffer::new();
    clip(&edges, &bounds, &mut output, &budget()).unwrap();
    output.to_vec()
}

#[test]
fn coordinates_round_half_to_even_and_saturate() {
    let units = [0.5, 1.5, 2.5, -0.5, -1.5, -2.5, 0.75, -0.25, 1.0];
    let expected = [0, 2, 2, 0, -2, -2, 1, 0, 1];
    assert_eq!(units.map(|unit| to_fixed(unit / 256.0)), expected);
    assert_eq!(to_fixed(8_388_608.0), i32::MAX);
    assert_eq!(to_fixed(8_388_607.996_093_75), i32::MAX);
    assert_eq!(to_fixed(-8_388_608.0), i32::MIN);
    assert_eq!(
        [1e30, -1e30, f64::NAN].map(to_fixed),
        [i32::MAX, i32::MIN, 0]
    );
}

#[test]
fn a_vertical_edge_has_its_height_and_twice_its_x_at_every_offset() {
    for offset in 0..256 {
        let x = 3 * 256 + offset;
        let down = cells(&[fixed(x, 0, x, 256)], BOX);
        let up = cells(&[fixed(x, 256, x, 0)], BOX);

        assert_eq!(row(&down, 0), [(3, 256, 512 * offset)]);
        assert_eq!(row(&up, 0), [(3, -256, -512 * offset)]);
        // The pixels right of the edge are full; that of the edge is full from the edge on.
        let mut runs = Vec::new();
        sweep_row::<()>(&down, 0, |run| {
            runs.push((run.x, run.length, run.signed_coverage()));
            Ok(())
        })
        .unwrap();
        let expected = [(3, 1, 512 * (256 - offset)), (4, 4, 131_072)];
        assert_eq!(runs, expected);
    }
}

#[test]
fn a_slanted_edge_in_one_cell_has_the_area_of_its_trapezoid() {
    for offset in 0..=192 {
        // From (offset, 16) to (offset + 64, 80), a height of 64.
        let edge = fixed(256 + offset, 16, 256 + offset + 64, 80);

        assert_eq!(
            row(&cells(&[edge], BOX), 0),
            [(1, 64, 64 * (2 * offset + 64))]
        );
    }
}

#[test]
fn an_edge_across_many_cells_is_split_at_their_sides() {
    // Four columns in one row: a height of 64 and the sides 0 and 256 in each.
    let falling = cells(&[fixed(0, 0, 1024, 256)], BOX);
    assert_eq!(row(&falling, 0), [0, 1, 2, 3].map(|x| (x, 64, 64 * 256)));
    let rising = cells(&[fixed(1024, 256, 0, 0)], BOX);
    assert_eq!(row(&rising, 0), [0, 1, 2, 3].map(|x| (x, -64, -64 * 256)));

    // Thirds: the heights at the sides are 85.33 and 170.67, rounded to 85 and 171.
    let expected = [(0, 85, 85 * 256), (1, 86, 86 * 256), (2, 85, 85 * 256)];
    assert_eq!(row(&cells(&[fixed(0, 0, 768, 256)], BOX), 0), expected);
    assert_eq!(row(&cells(&[fixed(768, 0, 0, 256)], BOX), 0), expected);

    // A tie rounds up: the height 0.5 at the middle belongs to the first cell.
    let flat = cells(&[fixed(0, 0, 512, 1)], BOX);
    assert_eq!(row(&flat, 0), [(0, 1, 256)]);

    // Three rows: x is 0, 170.67, 341.33 and 512 at their sides, rounded to 171 and 341.
    let steep = cells(&[fixed(0, 0, 512, 768)], BOX);
    assert_eq!(row(&steep, 0), [(0, 256, 256 * 171)]);
    // The side of the column is at the height 384, in the middle of the row.
    let middle = [(0, 128, 128 * (171 + 256)), (1, 128, 128 * 85)];
    assert_eq!(row(&steep, 1), middle);
    assert_eq!(row(&steep, 2), [(1, 256, 256 * (85 + 256))]);
}

#[test]
fn cells_at_the_same_place_are_summed_in_the_order_of_the_columns() {
    let edges = [
        fixed(1300, 0, 1300, 128),
        fixed(10, 0, 10, 256),
        fixed(600, 256, 600, 0),
        fixed(1300, 128, 1300, 256),
        fixed(20, 0, 20, 256),
    ];
    let expected = [(0, 512, 256 * 60), (2, -256, -512 * 88), (5, 256, 512 * 20)];
    assert_eq!(row(&cells(&edges, BOX), 0), expected);
}

#[test]
fn an_edge_outside_the_box_counts_only_on_the_left() {
    let left = cells(&[fixed(-1000, 0, -300, 256)], BOX);
    assert_eq!(row(&left, 0), [(0, 256, 0)]);
    let right = cells(
        &[fixed(8 * 256, 0, 9 * 256, 256), fixed(5000, 256, 5000, 0)],
        BOX,
    );
    assert_eq!(row(&right, 0), []);
    let above = cells(
        &[fixed(100, -512, 100, 0), fixed(100, 1024, 100, 2048)],
        BOX,
    );
    assert!((0..4).all(|y| row(&above, y).is_empty()));

    // It passes the left side at half its height.
    let across = cells(&[fixed(-256, 0, 256, 256)], BOX);
    assert_eq!(row(&across, 0), [(0, 256, 128 * 256)]);
    let back = cells(&[fixed(256, 0, -256, 256)], BOX);
    assert_eq!(row(&back, 0), [(0, 256, 128 * 256)]);
    // It passes the right side at half its height.
    let out = cells(&[fixed(7 * 256, 0, 9 * 256, 256)], BOX);
    assert_eq!(row(&out, 0), [(7, 128, 128 * 256)]);
    let into = cells(&[fixed(9 * 256, 0, 7 * 256, 256)], BOX);
    assert_eq!(row(&into, 0), [(7, 128, 128 * 256)]);
}

#[test]
fn clipping_moves_the_left_part_to_the_side_and_drops_the_others() {
    let bounds = PixelBox {
        left: 2,
        top: 1,
        right: 6,
        bottom: 3,
    };
    // A square around the box: only its left side is left, cut to the rows, and it goes up.
    let square = [[0.0, 0.0], [9.0, 0.0], [9.0, 9.0], [0.0, 9.0]];
    assert_eq!(clipped(&square, bounds), [fixed(512, 768, 512, 256)]);
    // The first edge passes the left side at the height 2; the other sides are right of the box.
    let triangle = [[0.0, 0.0], [4.0, 4.0], [0.0, 4.0]];
    let expected = [
        fixed(512, 256, 512, 512),
        fixed(512, 512, 768, 768),
        fixed(512, 768, 512, 256),
    ];
    assert_eq!(clipped(&triangle, bounds), expected);
}

#[test]
fn a_path_beside_the_box_or_without_area_has_no_edges() {
    let square = |x: f32, y: f32| [[x, y], [x + 1.0, y], [x + 1.0, y + 1.0], [x, y + 1.0]];
    for (x, y) in [(-1.0, 1.0), (8.0, 1.0), (1.0, -1.0), (1.0, 4.0)] {
        assert_eq!(clipped(&square(x, y), BOX), []);
    }
    assert_eq!(clipped(&square(1.0, 1.0), BOX).len(), 2);
    assert_eq!(clipped(&[[1.0, 1.0]], BOX), []);
    // On the line y = x / 3 and one step of an f32 beside it.
    let line = [[0.0, 0.0], [6.0, 2.0], [1.5, 0.5]];
    assert_eq!(clipped(&line, BOX), []);
    let sliver = [[0.0, 0.0], [6.0, 2.0], [1.5, 0.5_f32.next_up()]];
    assert!(!clipped(&sliver, BOX).is_empty());
}

#[test]
fn coordinates_far_beyond_the_fixed_point_range_do_not_overflow() {
    let huge = [[-1e9, -1e9], [1e9, -1e9], [0.0, 1e9]];
    let edges = clipped(&huge, BOX);
    assert!(edges.iter().all(|edge| (0..=2048).contains(&edge.x0)));

    // The whole range in both directions: x = y, through the corner of the pixel (0, 0).
    let diagonal = cells(&[fixed(i32::MIN, i32::MIN, i32::MAX, i32::MAX)], BOX);
    assert_eq!(row(&diagonal, 0), [(0, 256, 256 * 256)]);
    assert_eq!(row(&diagonal, 3), [(0, 256, 0), (3, 256, 256 * 256)][1..]);
}

#[test]
fn an_edge_of_a_million_rows_is_exact() {
    const ROWS: i32 = 1_000_000;
    let bounds = PixelBox {
        right: 9,
        bottom: ROWS,
        ..BOX
    };
    // x grows from 0 to 8 pixels, which is the left side of the last column.
    let tall = cells(&[fixed(0, 0, 2048, ROWS * 256)], bounds);

    let mut total = 0_i64;
    for y in 0..ROWS {
        let covers: i32 = tall.row(y).map(|cell| cell.cover).sum();
        assert_eq!(covers, 256);
        total += tall
            .row(y)
            .map(|cell| i64::from(cell.column) * 512 * i64::from(cell.cover) + i64::from(cell.area))
            .sum::<i64>();
    }
    // The area left of the edge is half of 2048 x 256,000,000 units; the sum counts it twice. Each of the 1,000,001 rounded
    // positions is off by at most half a unit.
    let exact = 2048_i64 * 256_000_000;
    assert!((total - exact).abs() <= 256 * 1_000_001, "{total}");
}

#[test]
fn pixels_after_the_last_cell_keep_its_cover() {
    let cells = cells(&[fixed(256, 0, 256, 256)], BOX);
    let mut runs = Vec::new();
    sweep_row::<()>(&cells, 0, |run| {
        runs.push(run);
        Ok(())
    })
    .unwrap();
    let expected = |x, length| Run {
        x,
        length,
        cover: 256,
        area: 0,
    };
    assert_eq!(runs, [expected(1, 1), expected(2, 6)]);
}

fn square() -> [Edge; 4] {
    let corners = [[1.0, 1.0], [5.0, 1.0], [5.0, 3.0], [1.0, 3.0]];
    [0, 1, 2, 3].map(|i| Edge {
        from: corners[i],
        to: corners[(i + 1) % 4],
    })
}

const OPTIONS: FillOptions = FillOptions {
    clip: BOX,
    rule: FillRule::NonZero,
    antialias: true,
};

#[test]
fn the_buffers_are_paid_for_kept_and_given_back() {
    let budget = budget();
    let mut coverage = PathCoverage::new();
    let mut used = Vec::new();
    for _ in 0..3 {
        coverage.begin();
        for edge in square() {
            coverage.add_edge(edge, &budget).unwrap();
        }
        let mut rows = Vec::new();
        coverage
            .spans(&OPTIONS, &budget, Cancel::NEVER, |row, spans| {
                rows.push((row, spans.to_vec()));
                Ok(())
            })
            .unwrap();
        assert_eq!(rows.len(), 2);
        used.push(budget.used());
    }
    assert!(used[0] > ACCOUNTING_THRESHOLD_BYTES);
    assert_eq!(used, [used[0]; 3]);
    coverage.release(&budget);
    assert_eq!(budget.used(), 0);

    let tight = Budget::new(used[0] / 2);
    coverage.begin();
    let result = square()
        .into_iter()
        .try_for_each(|edge| coverage.add_edge(edge, &tight))
        .map_err(RasterError::from)
        .and_then(|()| coverage.spans(&OPTIONS, &tight, Cancel::NEVER, |_, _| Ok(())));
    assert!(matches!(
        result,
        Err(RasterError::Budget(BudgetError::Limit { .. }))
    ));
}

#[test]
fn a_cancelled_path_ends_before_its_first_row() {
    let flag = core::sync::atomic::AtomicI32::new(1);
    let budget = budget();
    let mut coverage = PathCoverage::new();
    for edge in square() {
        coverage.add_edge(edge, &budget).unwrap();
    }
    let result = coverage.spans(&OPTIONS, &budget, Cancel::new(&flag), |_, _| {
        panic!("no row is drawn")
    });
    assert_eq!(result, Err(RasterError::Cancelled));
}
