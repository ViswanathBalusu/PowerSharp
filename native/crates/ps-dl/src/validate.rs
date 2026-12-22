//! The command streams (docs/formats/psdl.md section 6): every payload, the scope balance and the references that the
//! commands of a sub-list add to the graph.

use crate::alloc::Memory;
use crate::commands::{Command, Opcode, read_command};
use crate::error::{Error, Place, Stream};
use crate::header::{Layout, Section, SectionKind};
use crate::model::{DisplayList, Effect, StreamRange};
use crate::reader::Reader;
use crate::sublists::{Graph, Node};

struct Scope {
    opener: Opcode,
    index: u32,
    offset: u64,
}

/// Checks every stream and records the opcodes in the feature set.
pub(crate) fn streams(
    layout: &Layout<'_>,
    list: &mut DisplayList,
    memory: &mut Memory,
    graph: &mut Graph,
) -> Result<(), Error> {
    let layers = layout.section(SectionKind::Layers);
    let mut checker = Checker {
        commands: layout.section(SectionKind::Commands),
        layers_used: memory.filled(layers.count, false, &layers)?,
        scopes: Vec::new(),
        memory,
        graph,
        minor: layout.minor,
    };
    let page = list.page.stream;
    checker.check(list, page, Stream::Page)?;
    for index in 0..list.counts.sub_lists {
        let stream = usize::try_from(index)
            .ok()
            .and_then(|index| list.sub_lists.get(index).copied());
        if let Some(stream) = stream {
            checker.check(list, stream, Stream::SubList(index))?;
        }
    }
    Ok(())
}

struct Checker<'a, 'b> {
    commands: Section<'a>,
    layers_used: Vec<bool>,
    scopes: Vec<Scope>,
    memory: &'b mut Memory,
    graph: &'b mut Graph,
    minor: u16,
}

impl Checker<'_, '_> {
    fn check(
        &mut self,
        list: &mut DisplayList,
        range: StreamRange,
        stream: Stream,
    ) -> Result<(), Error> {
        self.scopes.clear();
        let mut rest = range.bytes.of(self.commands.records);
        let mut offset = self.commands.record_offset(range.bytes.first);
        let mut index = 0_u32;
        while !rest.is_empty() {
            let reader = Reader::new(rest, offset, self.minor, Place::Command(stream, index));
            if index == range.commands {
                return Err(
                    reader.malformed(0, "bytes remain after the last command of the stream")
                );
            }
            let (command, length) = read_command(&reader, &list.counts)?;
            list.features.add_opcode(command.opcode());
            self.balance(command.opcode(), index, &reader)?;
            self.refer(list, &command, stream, &reader)?;
            rest = rest.get(length..).unwrap_or_default();
            offset = reader.position(length);
            index = index.saturating_add(1);
        }
        if index != range.commands {
            return Err(
                Reader::new(rest, offset, self.minor, Place::Command(stream, index))
                    .malformed(0, "the stream has fewer commands than it declares"),
            );
        }
        match self.scopes.last() {
            Some(scope) => Err(Reader::new(
                &[],
                scope.offset,
                self.minor,
                Place::Command(stream, scope.index),
            )
            .malformed(0, "the command opens a scope that the stream leaves open")),
            None => Ok(()),
        }
    }

    fn balance(&mut self, opcode: Opcode, index: u32, reader: &Reader<'_>) -> Result<(), Error> {
        let opener = match opcode {
            Opcode::PushTransform
            | Opcode::PushClip
            | Opcode::PushClipGlyphs
            | Opcode::PushLayer
            | Opcode::BeginTag
            | Opcode::BeginArtifact
            | Opcode::BeginElement => {
                let scope = Scope {
                    // PopClip closes both kinds of clip.
                    opener: if opcode == Opcode::PushClipGlyphs {
                        Opcode::PushClip
                    } else {
                        opcode
                    },
                    index,
                    offset: reader.position(0),
                };
                return self.memory.push(
                    &mut self.scopes,
                    scope,
                    reader.place(),
                    reader.position(0),
                );
            }
            Opcode::PopTransform => Opcode::PushTransform,
            Opcode::PopClip => Opcode::PushClip,
            Opcode::PopLayer => Opcode::PushLayer,
            Opcode::EndTag => Opcode::BeginTag,
            Opcode::EndArtifact => Opcode::BeginArtifact,
            Opcode::EndElement => Opcode::BeginElement,
            Opcode::FillPath
            | Opcode::StrokePath
            | Opcode::DrawImage
            | Opcode::DrawGlyphRun
            | Opcode::DrawList
            | Opcode::Link => return Ok(()),
        };
        match self.scopes.pop() {
            Some(scope) if scope.opener == opener => Ok(()),
            Some(_) => Err(reader.malformed(
                0,
                "the command does not close the kind of scope that is open",
            )),
            None => Err(reader.malformed(0, "the command closes a scope, but no scope is open")),
        }
    }

    fn refer(
        &mut self,
        list: &DisplayList,
        command: &Command,
        stream: Stream,
        reader: &Reader<'_>,
    ) -> Result<(), Error> {
        let mut targets = [None, None];
        match *command {
            Command::PushLayer(layer) => return self.refer_layer(list, layer, stream, reader),
            Command::FillPath { paint, .. } | Command::StrokePath { paint, .. } => {
                targets = [Some(Node::Paint(paint)), None];
            }
            Command::DrawImage { image, .. } => targets = [Some(Node::Image(image)), None],
            Command::DrawGlyphRun { fill, stroke, .. } => {
                targets = [
                    fill.map(Node::Paint),
                    stroke.map(|(_, paint)| Node::Paint(paint)),
                ];
            }
            Command::DrawList { sub_list, .. } => targets = [Some(Node::SubList(sub_list)), None],
            _ => {}
        }
        if let Stream::SubList(from) = stream {
            for target in targets.into_iter().flatten() {
                self.graph
                    .add(Node::SubList(from), target, self.memory, reader)?;
            }
        }
        Ok(())
    }

    /// A layer record is named by one command only, so the effect stacks are walked once.
    fn refer_layer(
        &mut self,
        list: &DisplayList,
        layer: u32,
        stream: Stream,
        reader: &Reader<'_>,
    ) -> Result<(), Error> {
        let Ok(at) = usize::try_from(layer) else {
            return Ok(());
        };
        if let Some(used) = self.layers_used.get_mut(at) {
            if *used {
                return Err(reader.malformed(1, "an earlier PushLayer names the same layer"));
            }
            *used = true;
        }
        let (Stream::SubList(from), Some(layer)) = (stream, list.layers.get(at)) else {
            return Ok(());
        };
        let from = Node::SubList(from);
        let mask = layer
            .mask
            .and_then(|mask| list.masks.get(usize::try_from(mask).ok()?));
        if let Some(mask) = mask {
            self.graph
                .add(from, Node::SubList(mask.sub_list), self.memory, reader)?;
        }
        for effect in layer.effects.of(&list.effects) {
            if let Effect::FillOverlay { paint, .. } = effect {
                self.graph
                    .add(from, Node::Paint(*paint), self.memory, reader)?;
            }
        }
        Ok(())
    }
}
