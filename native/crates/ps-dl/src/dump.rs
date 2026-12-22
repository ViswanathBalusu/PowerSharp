//! The canonical text of a decoded list, for golden tests and diagnosis (T26.02.05).
//!
//! One line per section, table entry and command. A float is its bit pattern in 8 hexadecimal digits, so equal dumps mean
//! equal values on every platform; indices and counts are decimal, and a range is `first+count`.

use core::fmt::{self, Formatter, Write};

use crate::commands::{Command, Commands, Opcode};
use crate::model::{
    CompositeOperator, DisplayList, Effect, GlyphOutline, Gradient, Image, Layer, Mask, Paint,
    PaintSource, Path, Range, Tile,
};

/// The dump of a list, written by `Display`.
#[derive(Debug, Clone, Copy)]
pub struct Dump<'a>(pub &'a DisplayList);

/// Floats as bit patterns.
struct Hex<'a>(&'a [f32]);

impl fmt::Display for Hex<'_> {
    fn fmt(&self, f: &mut Formatter<'_>) -> fmt::Result {
        for (index, value) in self.0.iter().enumerate() {
            let space = if index == 0 { "" } else { " " };
            write!(f, "{space}{:08x}", value.to_bits())?;
        }
        Ok(())
    }
}

/// An index that may be absent.
struct Optional(Option<u32>);

impl fmt::Display for Optional {
    fn fmt(&self, f: &mut Formatter<'_>) -> fmt::Result {
        match self.0 {
            Some(index) => write!(f, "{index}"),
            None => f.write_char('-'),
        }
    }
}

impl fmt::Display for Range {
    fn fmt(&self, f: &mut Formatter<'_>) -> fmt::Result {
        write!(f, "{}+{}", self.first, self.count)
    }
}

impl fmt::Display for Dump<'_> {
    fn fmt(&self, f: &mut Formatter<'_>) -> fmt::Result {
        let list = self.0;
        writeln!(f, "psdl 1.{}", list.minor)?;
        for section in list.sections.iter().flatten() {
            let (name, count, stride) = (section.kind.name(), section.count, section.stride);
            writeln!(f, "section {name} {count} x {stride}")?;
        }

        let page = &list.page;
        let size = Hex(&[page.width, page.height]).to_string();
        write!(f, "page {:?} {} size {size}", page.kind, page.index)?;
        if let Some(background) = &page.background {
            write!(f, " background {}", Hex(background))?;
        }
        writeln!(f)?;

        table(f, "path", &list.paths, |f, path| write_path(f, list, path))?;
        table(f, "stroke", &list.strokes, |f, stroke| {
            write!(
                f,
                "width {} miter {} {:?} {:?} caps-on-dashes {}",
                Hex(&[stroke.width]),
                Hex(&[stroke.miter_limit]),
                stroke.cap,
                stroke.join,
                stroke.caps_on_dashes
            )?;
            if stroke.dashes.count != 0 {
                let dashes = Hex(stroke.dashes.of(&list.dashes));
                write!(f, " dashes {dashes} offset {}", Hex(&[stroke.dash_offset]))?;
            }
            Ok(())
        })?;
        table(f, "paint", &list.paints, |f, paint| {
            write_paint(f, list, paint)
        })?;
        table(f, "image", &list.images, write_image)?;
        table(f, "outline", &list.outlines, |f, outline| match outline {
            GlyphOutline::Embedded(path) => write_path(f, list, path),
            GlyphOutline::Requested => f.write_str("requested"),
        })?;
        table(f, "run", &list.glyph_runs, |f, run| {
            let numbers = [run.em_size, run.bold_width, run.oblique_angle];
            write!(
                f,
                "{:?} {} glyphs {}",
                run.orientation,
                Hex(&numbers),
                run.glyphs
            )
        })?;
        table(f, "glyph", &list.glyphs, |f, glyph| {
            let transform = Hex(&glyph.transform);
            write!(f, "outline {} {:?} {transform}", glyph.outline, glyph.form)
        })?;
        table(f, "layer", &list.layers, write_layer)?;
        table(f, "effect", &list.effects, write_effect)?;
        table(f, "mask", &list.masks, write_mask)?;
        let counts = &list.counts;
        for (name, count) in [
            ("links", counts.links),
            ("tags", counts.tags),
            ("elements", counts.elements),
        ] {
            if count != 0 {
                writeln!(f, "{name} {count}")?;
            }
        }

        writeln!(f, "page commands {}", page.stream.commands)?;
        write_commands(f, list.page_commands())?;
        for (stream, index) in list.sub_lists.iter().zip(0_u32..) {
            writeln!(f, "sub-list {index} commands {}", stream.commands)?;
            if let Some(commands) = list.sub_list_commands(index) {
                write_commands(f, commands)?;
            }
        }
        Ok(())
    }
}

fn table<T>(
    f: &mut Formatter<'_>,
    name: &str,
    entries: &[T],
    write_entry: impl Fn(&mut Formatter<'_>, &T) -> fmt::Result,
) -> fmt::Result {
    if entries.is_empty() {
        return Ok(());
    }
    writeln!(f, "{name}s {}", entries.len())?;
    for (index, entry) in entries.iter().enumerate() {
        write!(f, "{name} {index} ")?;
        write_entry(f, entry)?;
        writeln!(f)?;
    }
    Ok(())
}

fn write_path(f: &mut Formatter<'_>, list: &DisplayList, path: &Path) -> fmt::Result {
    write!(f, "verbs {} ", path.verbs)?;
    for verb in path.verbs.of(&list.verbs) {
        write!(f, "{}", verb.value())?;
    }
    write!(f, " points {}", path.points)?;
    for point in path.points.of(&list.points) {
        write!(f, " {}", Hex(point))?;
    }
    Ok(())
}

fn write_paint(f: &mut Formatter<'_>, list: &DisplayList, paint: &Paint) -> fmt::Result {
    write!(f, "{:?} ", paint.kind())?;
    let gradient = match &paint.source {
        PaintSource::Solid(color) => return write!(f, "{}", Hex(color)),
        PaintSource::Linear {
            start,
            end,
            gradient,
        } => {
            write!(f, "start {} end {}", Hex(start), Hex(end))?;
            Some(gradient)
        }
        PaintSource::Radial {
            focal_center,
            focal_radius,
            center,
            radius,
            gradient,
        } => {
            let (focal, outer) = (Hex(focal_center), Hex(center));
            let radii = [
                Hex(&[*focal_radius]).to_string(),
                Hex(&[*radius]).to_string(),
            ];
            let [focal_radius, radius] = radii;
            write!(
                f,
                "focal {focal} r {focal_radius} center {outer} r {radius}"
            )?;
            Some(gradient)
        }
        PaintSource::Rect {
            focus,
            bounds,
            gradient,
        } => {
            write!(f, "focus {} bounds {}", Hex(focus), Hex(bounds))?;
            Some(gradient)
        }
        PaintSource::Shape {
            boundary,
            focus,
            gradient,
        } => {
            write!(f, "boundary {boundary} focus {}", Hex(focus))?;
            Some(gradient)
        }
        PaintSource::Sweep {
            center,
            start_angle,
            end_angle,
            gradient,
        } => {
            let angles = [*start_angle, *end_angle];
            write!(f, "center {} angles {}", Hex(center), Hex(&angles))?;
            Some(gradient)
        }
        PaintSource::Pattern { tile, rect } => {
            match tile {
                Tile::SubList(list) => write!(f, "sub-list {list}")?,
                Tile::Image(image) => write!(f, "image {image}")?,
            }
            write!(f, " rect {}", Hex(rect))?;
            None
        }
        PaintSource::Image {
            image,
            tile_mode,
            alignment,
            scale,
        } => {
            write!(
                f,
                "image {image} {tile_mode:?} {alignment:?} scale {}",
                Hex(scale)
            )?;
            None
        }
    };
    write!(f, " transform {}", Hex(&paint.transform))?;
    match gradient {
        Some(gradient) => write_gradient(f, list, gradient),
        None => Ok(()),
    }
}

fn write_gradient(f: &mut Formatter<'_>, list: &DisplayList, gradient: &Gradient) -> fmt::Result {
    let Gradient {
        stops,
        extend,
        space,
        alpha,
    } = gradient;
    write!(f, " {extend:?} {space:?} {alpha:?} stops {stops}")?;
    for stop in stops.of(&list.stops) {
        write!(f, " ({} {})", Hex(&[stop.offset]), Hex(&stop.color))?;
    }
    Ok(())
}

fn write_image(f: &mut Formatter<'_>, image: &Image) -> fmt::Result {
    write!(
        f,
        "handle {} size {}x{} dpi {} crop {} effects {}",
        image.handle,
        image.width,
        image.height,
        Hex(&image.dpi),
        Hex(&image.crop),
        image.has_effects
    )?;
    match &image.vector {
        Some(vector) => write!(f, " vector {} size {}", vector.sub_list, Hex(&vector.size)),
        None => Ok(()),
    }
}

fn write_layer(f: &mut Formatter<'_>, layer: &Layer) -> fmt::Result {
    write!(
        f,
        "opacity {} {:?} isolated {} clip {} mask {} effects {}",
        Hex(&[layer.opacity]),
        layer.blend,
        layer.isolated,
        Optional(layer.clip_path),
        Optional(layer.mask),
        layer.effects
    )?;
    if let Some(bounds) = &layer.bounds {
        write!(f, " bounds {}", Hex(bounds))?;
    }
    if layer.composite != CompositeOperator::SourceOver {
        write!(f, " composite {:?}", layer.composite)?;
    }
    Ok(())
}

fn write_effect(f: &mut Formatter<'_>, effect: &Effect) -> fmt::Result {
    write!(f, "{:?} ", effect.kind())?;
    match *effect {
        Effect::OuterShadow {
            color: [red, green, blue, alpha],
            blur_radius,
            distance,
            direction,
            scale: [scale_x, scale_y],
            skew: [skew_x, skew_y],
            alignment,
            rotate_with_shape,
        } => {
            let numbers = [
                red,
                green,
                blue,
                alpha,
                blur_radius,
                distance,
                direction,
                scale_x,
                scale_y,
                skew_x,
                skew_y,
            ];
            write!(
                f,
                "{} {alignment:?} rotate {rotate_with_shape}",
                Hex(&numbers)
            )
        }
        Effect::InnerShadow {
            color: [red, green, blue, alpha],
            blur_radius,
            distance,
            direction,
        } => {
            let numbers = [red, green, blue, alpha, blur_radius, distance, direction];
            write!(f, "{}", Hex(&numbers))
        }
        Effect::Glow {
            color: [red, green, blue, alpha],
            radius,
        } => write!(f, "{}", Hex(&[red, green, blue, alpha, radius])),
        Effect::SoftEdge { radius } => write!(f, "{}", Hex(&[radius])),
        Effect::Reflection {
            blur_radius,
            opacity: [start_opacity, end_opacity],
            position: [start_position, end_position],
            distance,
            direction,
            fade_direction,
            scale: [scale_x, scale_y],
            skew: [skew_x, skew_y],
            alignment,
            rotate_with_shape,
        } => {
            let numbers = [
                blur_radius,
                start_opacity,
                end_opacity,
                start_position,
                end_position,
                distance,
                direction,
                fade_direction,
                scale_x,
                scale_y,
                skew_x,
                skew_y,
            ];
            write!(
                f,
                "{} {alignment:?} rotate {rotate_with_shape}",
                Hex(&numbers)
            )
        }
        Effect::Blur { radius, grow } => write!(f, "{} grow {grow}", Hex(&[radius])),
        Effect::FillOverlay { paint, blend } => write!(f, "paint {paint} {blend:?}"),
    }
}

fn write_mask(f: &mut Formatter<'_>, mask: &Mask) -> fmt::Result {
    let backdrop = Hex(&mask.backdrop);
    write!(
        f,
        "{:?} sub-list {} backdrop {backdrop}",
        mask.kind, mask.sub_list
    )?;
    if let Some(table) = &mask.table {
        f.write_str(" table ")?;
        for value in table {
            write!(f, "{value:02x}")?;
        }
    }
    Ok(())
}

fn write_commands(f: &mut Formatter<'_>, commands: Commands<'_>) -> fmt::Result {
    let mut depth = 0_usize;
    for command in commands {
        let opcode = command.opcode();
        if matches!(
            opcode,
            Opcode::PopTransform
                | Opcode::PopClip
                | Opcode::PopLayer
                | Opcode::EndTag
                | Opcode::EndArtifact
                | Opcode::EndElement
        ) {
            depth = depth.saturating_sub(1);
        }
        write!(f, "  {:1$}{2}", "", depth.saturating_mul(2), opcode.name())?;
        if write_operands(f, &command)? {
            depth = depth.saturating_add(1);
        }
        writeln!(f)?;
    }
    Ok(())
}

/// Writes the payload and returns whether the command opens a scope.
fn write_operands(f: &mut Formatter<'_>, command: &Command) -> Result<bool, fmt::Error> {
    match command {
        Command::PushTransform(matrix) => write!(f, " {}", Hex(matrix))?,
        Command::PushClip {
            path,
            rule,
            antialias,
        } => write!(f, " path {path} {rule:?} antialias {antialias}")?,
        Command::PushClipGlyphs(index)
        | Command::PushLayer(index)
        | Command::BeginTag(index)
        | Command::BeginElement(index) => write!(f, " {index}")?,
        Command::BeginArtifact(kind) => write!(f, " {kind:?}")?,
        _ => {
            match command {
                Command::FillPath { path, paint, rule } => {
                    write!(f, " path {path} paint {paint} {rule:?}")?;
                }
                Command::StrokePath {
                    path,
                    stroke,
                    paint,
                } => write!(f, " path {path} stroke {stroke} paint {paint}")?,
                Command::DrawImage {
                    image,
                    transform,
                    source,
                    opacity,
                    interpolation,
                } => {
                    let (transform, source) = (Hex(transform), Hex(source));
                    write!(f, " image {image} {transform} source {source}")?;
                    write!(f, " opacity {} {interpolation:?}", Hex(&[*opacity]))?;
                }
                Command::DrawGlyphRun { run, fill, stroke } => {
                    let style = Optional(stroke.map(|(style, _)| style));
                    let paint = Optional(stroke.map(|(_, paint)| paint));
                    let fill = Optional(*fill);
                    write!(f, " run {run} fill {fill} stroke {style} paint {paint}")?;
                }
                Command::DrawList {
                    sub_list,
                    transform,
                } => write!(f, " sub-list {sub_list} {}", Hex(transform))?,
                Command::Link { region, link } => write!(f, " path {region} link {link}")?,
                _ => {}
            }
            return Ok(false);
        }
    }
    Ok(true)
}
