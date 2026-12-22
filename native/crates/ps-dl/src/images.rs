//! `IMAGES` and `IMAGE_EFFECTS` (docs/formats/psdl.md section 5.7).
//!
//! The managed side decodes, crops and filters images, so an effect chain is validated and only its presence is kept.

use crate::alloc::Memory;
use crate::error::Error;
use crate::header::{Layout, Section, SectionKind};
use crate::model::{BlendMode, Image, VectorContent};
use crate::paths::Tiling;
use crate::reader::{NONE, Reader, first_non_zero};
use crate::sublists::{Graph, Node};

const MAX_NESTED_CHAINS: u8 = 16;
const HUE_UNITS_PER_TURN: u32 = 21_600_000;
const VECTOR_FORMATS: core::ops::RangeInclusive<u8> = 6..=8;
const MAX_FORMAT: u8 = 9;
const PROFILED_RGB: u8 = 4;

pub(crate) fn read(
    layout: &Layout<'_>,
    memory: &mut Memory,
    graph: &mut Graph,
) -> Result<Vec<Image>, Error> {
    let section = layout.section(SectionKind::Images);
    let effects = layout.section(SectionKind::ImageEffects);
    let mut chains = Chains {
        section: effects,
        tiling: Tiling::new(effects),
        paints: layout.count(SectionKind::Paints),
        graph,
        memory,
    };
    let mut images = chains.memory.vec(section.count, &section)?;
    for (record, index) in section.iter().zip(0_u32..) {
        let record = record?;
        let image = read_image(&record, layout.count(SectionKind::SubLists))?;
        chains.read(&record, 40, 0, index)?;
        if let Some(vector) = image.vector {
            chains.graph.add(
                Node::Image(index),
                Node::SubList(vector.sub_list),
                chains.memory,
                &record,
            )?;
        }
        images.push(image);
    }
    chains.tiling.finish()?;
    check_handles(&images, &section, memory)?;
    Ok(images)
}

fn read_image(record: &Reader<'_>, sub_lists: u32) -> Result<Image, Error> {
    const VECTOR_ONLY: &str = "a field that a raster image does not use is not 0";
    const RASTER_ONLY: &str = "a field that a vector image does not use is not 0";
    const DPI: &str = "the image resolution is not a finite number of at least 0";
    const SIZE: &str = "the vector image size is not a finite number greater than 0";

    let format = record.member_up_to(0, MAX_FORMAT, "the value is not a known ImageFormat")?;
    let color_space =
        record.member_up_to(1, PROFILED_RGB, "the value is not a known ImageColorSpace")?;
    let is_vector = record.flag(2)?;
    let has_icc = record.flag(3)?;
    let width = record.int31(8)?;
    let height = record.int31(12)?;
    let dpi = [record.non_negative(16, DPI)?, record.non_negative(20, DPI)?];
    let crop = record.positive_rect(24, "the crop rect is not finite or is empty")?;
    record.zero(60, 4, "a reserved field is not 0")?;
    if first_non_zero(record.slice(64, 32)?).is_none() {
        return Err(record.malformed(64, "the source blob ID is all 0"));
    }
    if !has_icc {
        record.zero(96, 32, "the ICC profile of an image without one is not 0")?;
    } else if first_non_zero(record.slice(96, 32)?).is_none() {
        return Err(record.malformed(96, "the ICC profile blob ID is all 0"));
    }
    if VECTOR_FORMATS.contains(&format) != is_vector {
        return Err(record.malformed(2, "is_vector does not agree with the image format"));
    }

    let vector = if is_vector {
        record.zero(1, 1, RASTER_ONLY)?;
        record.zero(3, 1, RASTER_ONLY)?;
        record.zero(16, 8, RASTER_ONLY)?;
        Some(VectorContent {
            sub_list: record.index(48, sub_lists)?,
            size: [record.positive(52, SIZE)?, record.positive(56, SIZE)?],
        })
    } else {
        if record.u32(48)? != NONE {
            return Err(record.malformed(48, "a raster image names a sub-list"));
        }
        record.zero(52, 8, VECTOR_ONLY)?;
        if width == 0 || height == 0 {
            return Err(record.malformed(8, "a raster image has no pixels"));
        }
        if color_space == PROFILED_RGB && !has_icc {
            return Err(record.malformed(1, "an image in ProfiledRgb has no ICC profile"));
        }
        None
    };
    Ok(Image {
        handle: record.u32(4)?,
        width,
        height,
        dpi,
        crop,
        vector,
        has_effects: record.u32(44)? != 0,
    })
}

fn check_handles(
    images: &[Image],
    section: &Section<'_>,
    memory: &mut Memory,
) -> Result<(), Error> {
    let mut handles = memory.vec(section.count, section)?;
    handles.extend(images.iter().map(|image| image.handle).zip(0_u32..));
    handles.sort_unstable();
    let mut previous = None;
    for (handle, index) in handles {
        if previous == Some(handle) {
            return Err(section
                .record(index)?
                .malformed(4, "an earlier image has the same handle"));
        }
        previous = Some(handle);
    }
    Ok(())
}

/// The reader of the effect chains, which are laid out depth first.
struct Chains<'a, 'b> {
    section: Section<'a>,
    tiling: Tiling<'a>,
    paints: u32,
    graph: &'b mut Graph,
    memory: &'b mut Memory,
}

impl Chains<'_, '_> {
    /// Reads the chain whose range is at `at` of `owner`, then the nested chains of its effects. The recursion is at most
    /// [`MAX_NESTED_CHAINS`] deep.
    fn read(&mut self, owner: &Reader<'_>, at: usize, level: u8, image: u32) -> Result<(), Error> {
        let range = self.tiling.next(owner, at)?;
        for index in range.first..range.first.saturating_add(range.count) {
            let record = self.section.record(index)?;
            let kind = record.member_up_to(0, 16, "the value is not a known ImageEffectKind")?;
            check_effect(&record, kind)?;
            match kind {
                4 if level >= MAX_NESTED_CHAINS => {
                    return Err(record.malformed(0, "the effect chains are nested too deep"));
                }
                4 => self.read(&record, 4, level.saturating_add(1), image)?,
                12 => {
                    let paint = record.index(4, self.paints)?;
                    self.graph
                        .add(Node::Image(image), Node::Paint(paint), self.memory, &record)?;
                }
                _ => {}
            }
        }
        Ok(())
    }
}

/// Checks the fields of an image effect other than its references.
fn check_effect(record: &Reader<'_>, kind: u8) -> Result<(), Error> {
    const UNUSED: &str = "a field that the image effect does not use is not 0";
    const RANGE: &str = "a parameter of the image effect is outside its range";
    const P0: usize = 12;
    const P1: usize = 16;
    const P4: usize = 28;
    let unused_from = |at: usize| record.zero(at, 44_usize.saturating_sub(at), UNUSED);

    record.zero(2, 1, "a reserved field is not 0")?;
    record.zero(44, 4, "a reserved field is not 0")?;
    if kind != 12 {
        record.zero(3, 1, UNUSED)?;
    }
    if kind != 4 {
        record.zero(8, 4, UNUSED)?;
    }
    let flag = if matches!(kind, 3 | 8 | 9) {
        record.flag(1)?
    } else {
        record.zero(1, 1, UNUSED)?;
        false
    };
    if !matches!(kind, 4 | 12 | 14 | 16) {
        record.zero(4, 4, UNUSED)?;
    }
    if matches!(kind, 14 | 16) && record.u32(4)? >= HUE_UNITS_PER_TURN {
        return Err(record.malformed(4, "the hue is a full turn or more"));
    }

    match kind {
        // AlphaBiLevel, AlphaReplace, BiLevel
        0 | 6 | 7 => {
            record.unit(P0, RANGE)?;
            unused_from(P1)
        }
        // AlphaInverse with a color, ColorReplace
        3 | 10 if flag || kind == 10 => {
            record.effect_color(P0, RANGE)?;
            unused_from(P4)
        }
        // AlphaModulateFixed, BlurImage
        5 | 8 => {
            record.non_negative(P0, RANGE)?;
            unused_from(P1)
        }
        // ColorChange, Duotone
        9 | 11 => {
            record.effect_color(P0, RANGE)?;
            record.effect_color(P4, RANGE)?;
            Ok(())
        }
        // FillOverlayImage
        12 => {
            record.member::<BlendMode>(3)?;
            unused_from(P0)
        }
        // Hsl, Luminance
        14 | 15 => {
            record.signed_unit(P0, RANGE)?;
            record.signed_unit(P1, RANGE)?;
            unused_from(20)
        }
        // Tint
        16 => {
            record.signed_unit(P0, RANGE)?;
            unused_from(P1)
        }
        // AlphaCeiling, AlphaFloor, AlphaInverse without a color, AlphaModulate, Grayscale
        _ => unused_from(P0),
    }
}
