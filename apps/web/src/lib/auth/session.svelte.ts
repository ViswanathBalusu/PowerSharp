import { ApiClient, ApiError, type FetchFunction } from '../api/client';
import { toApiError } from '../api/problem';
import type { Config } from '../api/types';
import { t } from '../i18n/t';
import { forgetLoopbackToken, hasToken, takeLoopbackToken } from './loopback';
import { isReturn, OidcSignIn } from './oidc';
import { serverSignInSettings } from './signInSettings';
import { TokenStore } from './tokenStore';

export type SessionState =
  | { name: 'starting' }
  /** `canSignIn`: a provider is known, so a button leads there. Without one, the person needs the address that the server printed. */
  | { name: 'signedOut'; canSignIn: boolean; isBearer: boolean; error: ApiError | null }
  | { name: 'failed'; error: ApiError }
  | { name: 'signedIn'; config: Config };

/** Signs a person in, in the way that the server wants (FR-AGT-413), and has the client that everything else uses. */
export class Session {
  state = $state.raw<SessionState>({ name: 'starting' });

  readonly tokens = new TokenStore((token) => this.oidc?.refresh(token) ?? Promise.resolve(null), () => this.ended());
  readonly api: ApiClient;
  private oidc: OidcSignIn | null = null;
  private isLoopback = false;

  constructor(
    private readonly win: Window & typeof globalThis,
    fetch: FetchFunction = (input, init) => win.fetch(input, init),
    private readonly settings = serverSignInSettings(fetch),
  ) {
    this.api = new ApiClient(this.tokens, fetch);
    this.fetch = fetch;
    // The server has started again and the person pasted its new address into this tab.
    win.addEventListener('hashchange', () => {
      if (hasToken(win.location.hash)) void this.start();
    });
  }

  private readonly fetch: FetchFunction;

  async start(): Promise<void> {
    this.state = { name: 'starting' };
    try {
      const token = takeLoopbackToken(this.win);
      if (token !== null) {
        this.isLoopback = true;
        this.tokens.set({ accessToken: token, refreshToken: null, expiresAt: null });
        await this.enter();
        return;
      }
      const settings = await this.settings();
      if (settings.mode !== 'bearer') {
        this.state = { name: 'signedOut', canSignIn: false, isBearer: settings.mode === 'unknown', error: null };
        return;
      }
      this.oidc = new OidcSignIn(settings.oidc, this.win, this.fetch);
      if (isReturn(this.win.location.search)) {
        this.tokens.set(await this.oidc.complete());
        await this.enter();
      } else {
        // After a reload the provider still knows the person, and nobody has to press a button.
        await this.oidc.start(this.win.location.hash);
      }
    } catch (error) {
      this.fail(toApiError(error));
    }
  }

  async signIn(): Promise<void> {
    try {
      await this.oidc?.start(this.win.location.hash);
    } catch (error) {
      this.fail(toApiError(error));
    }
  }

  signOut(): void {
    this.tokens.clear();
    this.ended(null);
  }

  private async enter(): Promise<void> {
    this.state = { name: 'signedIn', config: await this.api.config() };
  }

  private fail(error: ApiError): void {
    if (error.status === 401 || error.code === 'SIGN-IN') this.ended(error);
    else this.state = { name: 'failed', error };
  }

  private ended(error: ApiError | null = new ApiError(t('signIn.ended'), { status: 401 })): void {
    if (this.isLoopback) forgetLoopbackToken(this.win);
    this.state = { name: 'signedOut', canSignIn: this.oidc !== null, isBearer: this.oidc !== null, error };
  }
}
