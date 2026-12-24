import type { ApiClient } from '../api/client';
import { isAbort } from '../api/problem';
import type { Ref, ShapeNode, SlideContents } from '../api/types';

/** The element with a ref, at any depth of groups. */
export function findShape(shapes: readonly ShapeNode[], ref: Ref): ShapeNode | null {
  for (const shape of shapes) {
    if (shape.ref === ref) return shape;
    if (ref.startsWith(`${shape.ref}/`)) return findShape(shape.children ?? [], ref);
  }
  return null;
}

/** What is on the slide of the canvas, as the server describes it. It says for which version of the deck it is true, and the edits that start from it name that version. */
export class SlideReader {
  current = $state.raw<{ slide: Ref; contents: SlideContents } | null>(null);
  private request: AbortController | null = null;

  constructor(
    private readonly workspace: string,
    private readonly api: Pick<ApiClient, 'contents'>,
    private readonly failed: (error: unknown) => void,
  ) {}

  /** Reads a slide. What is here of the same slide stays until then. */
  read(slide: Ref | null): void {
    this.request?.abort();
    if (this.current?.slide !== slide) this.current = null;
    if (slide === null) return;
    const request = new AbortController();
    this.request = request;
    this.api.contents(this.workspace, slide, request.signal).then(
      (contents) => {
        if (!request.signal.aborted) this.current = { slide, contents };
      },
      (error: unknown) => {
        if (!isAbort(error)) this.failed(error);
      },
    );
  }

  get version(): number {
    return this.current?.contents.version ?? 0;
  }

  get notes(): string {
    return this.current?.contents.deck.slides[0]?.notes ?? '';
  }

  shape(ref: Ref): ShapeNode | null {
    return findShape(this.current?.contents.deck.slides[0]?.shapes ?? [], ref);
  }
}
