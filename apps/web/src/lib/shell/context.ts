import { createContext } from 'svelte';
import type { ApiClient } from '../api/client';
import type { Config } from '../api/types';

/** What every part of the page may use: the client of the signed-in person and the settings of the server. */
export interface AppContext {
  api: ApiClient;
  config: Config;
}

export const [getApp, setApp] = createContext<AppContext>();
