//! `LAYERS`, `EFFECTS` and `MASKS` (docs/formats/psdl.md section 5.9).

use crate::alloc::Memory;
use crate::error::Error;
use crate::features::FeatureSet;
use crate::header::{LAYER_RECORD_1_0, Layout, SectionKind};
use crate::model::{CompositeOperator, Effect, EffectKind, Layer, Mask, MaskKind};
use crate::paths::Tiling;
use crate::reader::Reader;

pub(crate) fn read_masks(
    layout: &Layout<'_>,
    memory: &mut Memory,
    features: &mut FeatureSet,
) -> Result<Vec<Mask>, Error> {
    const BACKDROP: &str = "a component of the mask backdrop is not in [0, 1]";
    let section = layout.section(SectionKind::Masks);
    let sub_lists = layout.count(SectionKind::SubLists);
    let mut masks = memory.vec(section.count, &section)?;
    for record in section.iter() {
        let record = record?;
        let kind = record.member(0)?;
        let has_table = record.flag(1)?;
        record.zero(2, 2, "a reserved field is not 0")?;
        record.zero(24, 8, "a reserved field is not 0")?;
        let backdrop = if kind == MaskKind::Alpha {
            record.zero(8, 16, "the backdrop of an alpha mask is not 0")?;
            [0.0; 4]
        } else {
            [
                record.unit(8, BACKDROP)?,
                record.unit(12, BACKDROP)?,
                record.unit(16, BACKDROP)?,
                record.unit(20, BACKDROP)?,
            ]
        };
        let table = if has_table {
            record.slice(32, 256)?.first_chunk::<256>().copied()
        } else {
            record.zero(32, 256, "the transfer table of a mask without one is not 0")?;
            None
        };
        features.add_mask(kind);
        masks.push(Mask {
            kind,
            sub_list: record.index(4, sub_lists)?,
            backdrop,
            table,
        });
    }
    Ok(masks)
}

pub(crate) fn read_effects(
    layout: &Layout<'_>,
    memory: &mut Memory,
    features: &mut FeatureSet,
) -> Result<Vec<Effect>, Error> {
    let section = layout.section(SectionKind::Effects);
    let paints = layout.count(SectionKind::Paints);
    let mut effects = memory.vec(section.count, &section)?;
    for record in section.iter() {
        let effect = read_effect(&record?, paints)?;
        features.add_effect(effect.kind());
        if let Effect::FillOverlay { blend, .. } = effect {
            features.add_blend(blend);
        }
        effects.push(effect);
    }
    Ok(effects)
}

fn read_effect(record: &Reader<'_>, paints: u32) -> Result<Effect, Error> {
    const UNUSED: &str = "a field that the effect does not use is not 0";
    const COLOR: &str = "the effect color is not finite or its alpha is not in [0, 1]";
    const LENGTH: &str = "an effect radius or distance is not a finite number of at least 0";
    const ANGLE: &str = "an effect angle is not finite";
    const SCALE: &str = "an effect scale is not a finite number other than 0";
    const UNIT: &str = "an effect opacity or position is not in [0, 1]";
    let unused_from = |at: usize| record.zero(at, 56_usize.saturating_sub(at), UNUSED);

    let kind = record.member(0)?;
    if !matches!(kind, EffectKind::OuterShadow | EffectKind::Reflection) {
        record.zero(1, 1, UNUSED)?;
    }
    if !matches!(
        kind,
        EffectKind::OuterShadow | EffectKind::Reflection | EffectKind::Blur
    ) {
        record.zero(2, 1, UNUSED)?;
    }
    if kind != EffectKind::FillOverlay {
        record.zero(3, 5, UNUSED)?;
    }
    Ok(match kind {
        EffectKind::OuterShadow => {
            unused_from(52)?;
            Effect::OuterShadow {
                color: record.effect_color(8, COLOR)?,
                blur_radius: record.non_negative(24, LENGTH)?,
                distance: record.non_negative(28, LENGTH)?,
                direction: record.f32(32, ANGLE)?,
                scale: [record.non_zero(36, SCALE)?, record.non_zero(40, SCALE)?],
                skew: record.point(44, ANGLE)?,
                alignment: record.member(1)?,
                rotate_with_shape: record.flag(2)?,
            }
        }
        EffectKind::InnerShadow => {
            unused_from(36)?;
            Effect::InnerShadow {
                color: record.effect_color(8, COLOR)?,
                blur_radius: record.non_negative(24, LENGTH)?,
                distance: record.non_negative(28, LENGTH)?,
                direction: record.f32(32, ANGLE)?,
            }
        }
        EffectKind::Glow => {
            unused_from(28)?;
            Effect::Glow {
                color: record.effect_color(8, COLOR)?,
                radius: record.non_negative(24, LENGTH)?,
            }
        }
        EffectKind::SoftEdge => {
            unused_from(12)?;
            Effect::SoftEdge {
                radius: record.non_negative(8, LENGTH)?,
            }
        }
        EffectKind::Reflection => Effect::Reflection {
            blur_radius: record.non_negative(8, LENGTH)?,
            opacity: [record.unit(12, UNIT)?, record.unit(16, UNIT)?],
            position: [record.unit(20, UNIT)?, record.unit(24, UNIT)?],
            distance: record.non_negative(28, LENGTH)?,
            direction: record.f32(32, ANGLE)?,
            fade_direction: record.f32(36, ANGLE)?,
            scale: [record.non_zero(40, SCALE)?, record.non_zero(44, SCALE)?],
            skew: record.point(48, ANGLE)?,
            alignment: record.member(1)?,
            rotate_with_shape: record.flag(2)?,
        },
        EffectKind::Blur => {
            unused_from(12)?;
            Effect::Blur {
                radius: record.non_negative(8, LENGTH)?,
                grow: record.flag(2)?,
            }
        }
        EffectKind::FillOverlay => {
            unused_from(8)?;
            Effect::FillOverlay {
                paint: record.index(4, paints)?,
                blend: record.member(3)?,
            }
        }
    })
}

pub(crate) fn read_layers(
    layout: &Layout<'_>,
    memory: &mut Memory,
    features: &mut FeatureSet,
) -> Result<Vec<Layer>, Error> {
    let section = layout.section(SectionKind::Layers);
    let mut tiling = Tiling::new(layout.section(SectionKind::Effects));
    let mut layers = memory.vec(section.count, &section)?;
    for record in section.iter() {
        let record = record?;
        let bounds = if record.flag(6)? {
            Some(record.sized_rect(
                24,
                "the layer bounds are not finite or have a negative size",
            )?)
        } else {
            record.zero(24, 16, "the bounds of a layer without them are not 0")?;
            None
        };
        record.zero(7, 1, "a reserved field is not 0")?;
        let layer = Layer {
            opacity: record.unit(0, "the layer opacity is not in [0, 1]")?,
            blend: record.member(4)?,
            isolated: record.flag(5)?,
            clip_path: record.optional_index(8, layout.count(SectionKind::Paths))?,
            mask: record.optional_index(12, layout.count(SectionKind::Masks))?,
            effects: tiling.next(&record, 16)?,
            bounds,
            composite: if section.stride > LAYER_RECORD_1_0 {
                read_operator(&record, layout.minor)?
            } else {
                CompositeOperator::SourceOver
            },
        };
        features.add_blend(layer.blend);
        features.add_operator(layer.composite);
        layers.push(layer);
    }
    tiling.finish()?;
    Ok(layers)
}

/// The fields that minor version 1 appended to a record.
fn read_operator(record: &Reader<'_>, minor: u16) -> Result<CompositeOperator, Error> {
    const AT: usize = 40;
    let operator = record.member(AT)?;
    if operator != CompositeOperator::SourceOver && minor == 0 {
        return Err(record.malformed(AT, "a file of minor version 0 has no composite operators"));
    }
    record.zero(AT + 1, 3, "a reserved field is not 0")?;
    Ok(operator)
}
