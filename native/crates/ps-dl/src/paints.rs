//! `PAINTS` and `GRADIENT_STOPS` (docs/formats/psdl.md section 5.6).

use crate::alloc::Memory;
use crate::error::Error;
use crate::features::FeatureSet;
use crate::header::{Layout, Section, SectionKind};
use crate::model::{
    AlphaInterpolation, ExtendMode, Gradient, GradientSpace, GradientStop, IDENTITY, Paint,
    PaintKind, PaintSource, Tile,
};
use crate::paths::Tiling;
use crate::reader::Reader;
use crate::sublists::{Graph, Node};

const REF: usize = 16;
const G0: usize = 48;
const G2: usize = 56;
const G4: usize = 64;
const G6: usize = 72;
const UNUSED: &str = "a field that the paint kind does not use is not 0";

pub(crate) fn read(
    layout: &Layout<'_>,
    memory: &mut Memory,
    graph: &mut Graph,
    features: &mut FeatureSet,
) -> Result<(Vec<Paint>, Vec<GradientStop>), Error> {
    let section = layout.section(SectionKind::Paints);
    let stop_section = layout.section(SectionKind::GradientStops);
    let mut stops = memory.vec(stop_section.count, &stop_section)?;
    for record in stop_section.iter() {
        let record = record?;
        stops.push(GradientStop {
            offset: record.unit(0, "a gradient stop offset is not in [0, 1]")?,
            color: record.color(4, "a gradient stop color is not finite")?,
        });
    }

    let mut tiling = Tiling::new(stop_section);
    let mut paints = memory.vec(section.count, &section)?;
    for (record, index) in section.iter().zip(0_u32..) {
        let record = record?;
        let kind = record.member(0)?;
        if kind == PaintKind::SweepGradient && layout.minor == 0 {
            return Err(record.malformed(0, "a file of minor version 0 has no sweep gradients"));
        }
        let paint = read_paint(&record, kind, layout, &mut tiling, &stops, &stop_section)?;
        let target = match paint.source {
            PaintSource::Pattern { tile, .. } => Some(match tile {
                Tile::SubList(list) => Node::SubList(list),
                Tile::Image(image) => Node::Image(image),
            }),
            PaintSource::Image { image, .. } => Some(Node::Image(image)),
            _ => None,
        };
        if let Some(target) = target {
            graph.add(Node::Paint(index), target, memory, &record)?;
        }
        features.add_paint(kind);
        paints.push(paint);
    }
    tiling.finish()?;
    Ok((paints, stops))
}

fn read_paint(
    record: &Reader<'_>,
    kind: PaintKind,
    layout: &Layout<'_>,
    tiling: &mut Tiling<'_>,
    stops: &[GradientStop],
    stop_section: &Section<'_>,
) -> Result<Paint, Error> {
    record.zero(7, 1, "a reserved field is not 0")?;
    record.zero(20, 4, "a reserved field is not 0")?;
    let transform = if kind == PaintKind::Solid {
        record.zero(24, 24, UNUSED)?;
        IDENTITY
    } else {
        record.matrix(24, "the paint transform is not finite")?
    };
    let gradient = match kind {
        PaintKind::LinearGradient
        | PaintKind::RadialGradient
        | PaintKind::RectGradient
        | PaintKind::ShapeGradient
        | PaintKind::SweepGradient => read_gradient(record, kind, tiling, stops, stop_section)?,
        PaintKind::Solid | PaintKind::Pattern | PaintKind::Image => {
            record.zero(8, 8, UNUSED)?;
            Gradient {
                stops: Default::default(),
                extend: ExtendMode::Pad,
                space: GradientSpace::Srgb,
                alpha: AlphaInterpolation::Premultiplied,
            }
        }
    };

    let source = match kind {
        PaintKind::Solid => {
            record.zero(1, 6, UNUSED)?;
            record.zero(REF, 4, UNUSED)?;
            record.zero(G4, 16, UNUSED)?;
            PaintSource::Solid(record.color(G0, "the paint color is not finite")?)
        }
        PaintKind::LinearGradient => {
            record.zero(REF, 4, UNUSED)?;
            record.zero(G4, 16, UNUSED)?;
            PaintSource::Linear {
                start: record.point(G0, "the gradient start is not finite")?,
                end: record.point(G2, "the gradient end is not finite")?,
                gradient,
            }
        }
        PaintKind::RadialGradient => {
            const RADIUS: &str = "a gradient radius is not a finite number of at least 0";
            record.zero(REF, 4, UNUSED)?;
            record.zero(G6, 8, UNUSED)?;
            PaintSource::Radial {
                focal_center: record.point(G0, "the focal center is not finite")?,
                center: record.point(G2, "the gradient center is not finite")?,
                focal_radius: record.non_negative(G4, RADIUS)?,
                radius: record.non_negative(68, RADIUS)?,
                gradient,
            }
        }
        PaintKind::RectGradient => {
            record.zero(REF, 4, UNUSED)?;
            PaintSource::Rect {
                focus: record.sized_rect(G0, FOCUS)?,
                bounds: record.sized_rect(G4, "the gradient bounds are not a finite rect")?,
                gradient,
            }
        }
        PaintKind::ShapeGradient => {
            record.zero(G4, 16, UNUSED)?;
            PaintSource::Shape {
                boundary: record.index(REF, layout.count(SectionKind::Paths))?,
                focus: record.sized_rect(G0, FOCUS)?,
                gradient,
            }
        }
        PaintKind::SweepGradient => {
            const ANGLE: &str = "a sweep angle is not finite";
            record.zero(REF, 4, UNUSED)?;
            record.zero(G4, 16, UNUSED)?;
            PaintSource::Sweep {
                center: record.point(G0, "the gradient center is not finite")?,
                start_angle: record.f32(G2, ANGLE)?,
                end_angle: record.f32(60, ANGLE)?,
                gradient,
            }
        }
        PaintKind::Pattern => {
            record.zero(1, 5, UNUSED)?;
            record.zero(G4, 16, UNUSED)?;
            let tile = if record.member_up_to(6, 1, "the value is not a known tile source")? == 0 {
                Tile::SubList(record.index(REF, layout.count(SectionKind::SubLists))?)
            } else {
                Tile::Image(record.index(REF, layout.count(SectionKind::Images))?)
            };
            PaintSource::Pattern {
                tile,
                rect: record.positive_rect(G0, "the tile rect is not finite or is empty")?,
            }
        }
        PaintKind::Image => {
            const SCALE: &str = "an image paint scale is not a finite number greater than 0";
            record.zero(1, 3, UNUSED)?;
            record.zero(6, 1, UNUSED)?;
            record.zero(G2, 24, UNUSED)?;
            PaintSource::Image {
                image: record.index(REF, layout.count(SectionKind::Images))?,
                tile_mode: record.member(4)?,
                alignment: record.member(5)?,
                scale: [record.positive(G0, SCALE)?, record.positive(52, SCALE)?],
            }
        }
    };
    Ok(Paint { transform, source })
}

const FOCUS: &str = "the focus rect is not finite or has a negative size";

fn read_gradient(
    record: &Reader<'_>,
    kind: PaintKind,
    tiling: &mut Tiling<'_>,
    stops: &[GradientStop],
    stop_section: &Section<'_>,
) -> Result<Gradient, Error> {
    let extend = if matches!(
        kind,
        PaintKind::LinearGradient | PaintKind::RadialGradient | PaintKind::SweepGradient
    ) {
        record.member(1)?
    } else {
        record.zero(1, 1, UNUSED)?;
        ExtendMode::Pad
    };
    let space = record.member(2)?;
    let alpha = record.member(3)?;
    record.zero(4, 3, UNUSED)?;
    if record.u32(12)? == 0 {
        return Err(record.malformed(12, "a gradient has no stops"));
    }
    let range = tiling.next(record, 8)?;
    let mut previous = 0.0;
    for (stop, index) in range.of(stops).iter().zip(range.first..) {
        if stop.offset < previous {
            return Err(stop_section
                .record(index)?
                .malformed(0, "the gradient stop offsets decrease"));
        }
        previous = stop.offset;
    }
    Ok(Gradient {
        stops: range,
        extend,
        space,
        alpha,
    })
}
