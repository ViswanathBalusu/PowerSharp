import { isAbort } from './problem';

export interface BlobUrls {
  create(blob: Blob): string;
  revoke(url: string): void;
}

const browserUrls: BlobUrls = { create: (blob) => URL.createObjectURL(blob), revoke: (url) => URL.revokeObjectURL(url) };

/**
 * One place for a picture on the page. It fetches with the token in the header and shows the bytes through a blob: address, which it revokes when another picture takes its
 * place (FR-AGT-414). The old picture stays until the new one is there.
 */
export class BlobImage {
  private path: string | null = null;
  private url: string | null = null;
  private loading: AbortController | null = null;

  constructor(
    private readonly load: (path: string, signal: AbortSignal) => Promise<Blob>,
    private readonly shown: (url: string | null) => void,
    private readonly failed: (error: unknown) => void,
    private readonly urls: BlobUrls = browserUrls,
  ) {}

  /** Shows the picture of an address. Asking for the same address again does nothing. */
  show(path: string | null): void {
    if (path === this.path) return;
    this.path = path;
    this.loading?.abort();
    this.loading = null;
    if (path === null) {
      this.replace(null);
      return;
    }
    const loading = new AbortController();
    this.loading = loading;
    this.load(path, loading.signal).then(
      (blob) => {
        if (this.loading === loading) this.replace(this.urls.create(blob));
      },
      (error: unknown) => {
        if (this.loading !== loading || isAbort(error)) return;
        this.path = null; // The next request for the same picture tries again.
        this.failed(error);
      },
    );
  }

  dispose(): void {
    this.show(null);
  }

  private replace(url: string | null): void {
    const old = this.url;
    this.url = url;
    this.shown(url);
    if (old !== null) this.urls.revoke(old);
  }
}

/** Gives a file to the person. The address is a blob: one and lives just long enough for the browser to take it. */
export function saveFile(blob: Blob, name: string): void {
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = name;
  document.body.append(link);
  link.click();
  link.remove();
  setTimeout(() => URL.revokeObjectURL(url), 60_000);
}
