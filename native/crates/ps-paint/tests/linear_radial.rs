//! Linear and radial gradients (T26.07.02, FR-RAS-132, FR-RAS-133): `gradient-t.txt` has 10,000 points of each gradient of the
//! conformance scenes as the managed rasterizer colors them, once with stops that tell the parameter and once with its own.
#![allow(clippy::disallowed_methods, clippy::disallowed_types)]
// A malformed fixture line is a test failure.
#![allow(clippy::unwrap_used, clippy::indexing_slicing)]

mod support;

use ps_paint::extend::Extend;
use ps_paint::linear::LinearGradient;
use ps_paint::radial::{Circle, Radial};
use ps_paint::space::PaintSpace;
use ps_raster::simd::Kernels;
use ps_raster::{Budget, Shader};
use support::{cases, extend, fixture, floats, matrix, ruler, shade, stops, table};

const SIDE: u32 = 100;

/// One color, or nothing.
struct Constant([u8; 4]);

impl Shader for Constant {
    fn shade(&self, _: &Kernels, _: i32, _: i32, pixels: &mut [[u8; 4]]) {
        pixels.fill(self.0);
    }
}

#[test]
fn every_gradient_of_the_scenes_is_bit_exact() {
    let budget = Budget::new(1 << 24);
    let text = fixture("gradient-t.txt");
    let (mut linear, mut radial) = (0, 0);
    for (fields, expected) in cases(&text, "gradient.") {
        let space = PaintSpace::new(&matrix(&fields[5..11]), &matrix(&fields[11..17])).unwrap();
        let mode = extend(fields[1]);
        let mut actual = Vec::new();
        for (stops, alpha) in [(ruler(), "Premultiplied"), (stops(fields[4]), fields[3])] {
            let color_space = if actual.is_empty() { "Srgb" } else { fields[2] };
            let table = table(stops, color_space, alpha, &budget);
            actual.push(match fields[17] {
                "linear" => {
                    linear += 1;
                    let [x0, y0, x1, y1] = floats(&fields[18..]).try_into().unwrap();
                    let gradient = LinearGradient::new([x0, y0], [x1, y1], mode).unwrap();
                    shade(&gradient.shader(space, &table), SIDE)
                }
                "radial" => {
                    radial += 1;
                    let [x0, y0, r0, x1, y1, r1] = floats(&fields[18..]).try_into().unwrap();
                    let circle = |x, y, radius| Circle {
                        center: [x, y],
                        radius,
                    };
                    match Radial::new(circle(x0, y0, r0), circle(x1, y1, r1), mode) {
                        Radial::Gradient(gradient) => shade(&gradient.shader(space, &table), SIDE),
                        Radial::LastColor => shade(&Constant(table.at(1023)), SIDE),
                        Radial::Nothing => shade(&Constant([0; 4]), SIDE),
                    }
                }
                _ => continue,
            });
            table.release(&budget);
        }
        if !actual.is_empty() {
            assert_eq!(actual.join(" "), expected, "{}", fields[0]);
        }
    }
    assert!(linear >= 20 && radial >= 20, "{linear} {radial}");
}

#[test]
fn a_line_without_length_is_no_gradient() {
    assert!(LinearGradient::new([3.0, 4.0], [3.0, 4.0], Extend::Pad).is_none());
}

#[test]
fn circles_that_are_the_same_are_no_gradient() {
    let circle = |radius| Circle {
        center: [3.0, 4.0],
        radius,
    };

    let point = Radial::new(circle(0.0), circle(0.0), Extend::Pad);
    let area = Radial::new(circle(2.0), circle(2.0), Extend::Pad);

    assert!(matches!(point, Radial::LastColor));
    assert!(matches!(area, Radial::Nothing));
}

#[test]
fn a_parameter_outside_is_mapped_by_the_mode() {
    for (t, pad, repeat, reflect) in [
        (0.25, 0.25, 0.25, 0.25),
        (1.25, 1.0, 0.25, 0.75),
        (-0.25, 0.0, 0.75, 0.25),
        (2.25, 1.0, 0.25, 0.25),
    ] {
        assert_eq!(Extend::Pad.map(t).clamp(0.0, 1.0), pad, "{t}");
        assert_eq!(Extend::Repeat.map(t), repeat, "{t}");
        assert_eq!(Extend::Reflect.map(t), reflect, "{t}");
    }
}
