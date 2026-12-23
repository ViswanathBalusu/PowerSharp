//! The blend functions that mix the channels (spec 25 section 6.8, T26.09.02), as the managed `NonSeparableBlend`: `f32` in
//! the same order of operations.

use ps_dl::BlendMode;

/// Straight red, green and blue.
pub type Color = [f32; 3];

fn luminosity([red, green, blue]: Color) -> f32 {
    ((0.3 * red) + (0.59 * green)) + (0.11 * blue)
}

fn largest([red, green, blue]: Color) -> f32 {
    let most = if red > green { red } else { green };
    if blue > most { blue } else { most }
}

fn smallest([red, green, blue]: Color) -> f32 {
    let least = if red < green { red } else { green };
    if blue < least { blue } else { least }
}

fn saturation(color: Color) -> f32 {
    largest(color) - smallest(color)
}

/// Moves a color with channels outside [0, 1] toward its luminosity.
fn clip(color: Color) -> Color {
    let light = luminosity(color);
    let (least, most) = (smallest(color), largest(color));
    let mut result = color;
    if least < 0.0 {
        let divisor = light - least;
        result = if divisor > 0.0 {
            result.map(|channel| light + (((channel - light) * light) / divisor))
        } else {
            [light; 3]
        };
    }
    if most > 1.0 {
        let divisor = most - light;
        let room = 1.0 - light;
        result = if divisor > 0.0 {
            result.map(|channel| light + (((channel - light) * room) / divisor))
        } else {
            [light; 3]
        };
    }
    result
}

fn with_luminosity(color: Color, light: f32) -> Color {
    let difference = light - luminosity(color);
    clip(color.map(|channel| channel + difference))
}

#[allow(
    clippy::float_cmp,
    reason = "the largest and the smallest channel are found by their value"
)]
fn with_saturation(color: Color, saturation: f32) -> Color {
    let (most, least) = (largest(color), smallest(color));
    if most <= least || most.is_nan() || least.is_nan() {
        return [0.0; 3];
    }
    let range = most - least;
    color.map(|channel| {
        if channel == most {
            saturation
        } else if channel == least {
            0.0
        } else {
            ((channel - least) * saturation) / range
        }
    })
}

/// The result of one of the four modes, each channel in [0, 1]; `None` for a mode of one channel.
#[must_use]
pub fn evaluate(mode: BlendMode, backdrop: Color, source: Color) -> Option<Color> {
    let result = match mode {
        BlendMode::Hue => with_luminosity(
            with_saturation(source, saturation(backdrop)),
            luminosity(backdrop),
        ),
        BlendMode::Saturation => with_luminosity(
            with_saturation(backdrop, saturation(source)),
            luminosity(backdrop),
        ),
        BlendMode::Color => with_luminosity(source, luminosity(backdrop)),
        BlendMode::Luminosity => with_luminosity(backdrop, luminosity(source)),
        _ => return None,
    };
    Some(result.map(|channel| {
        if channel > 0.0 {
            if channel < 1.0 { channel } else { 1.0 }
        } else {
            0.0
        }
    }))
}
