// Starts the agent server with the scripted model on loopback, for the end-to-end tests. Both run only as long as the tests, on free ports, with data in a new folder.
import { spawn, type ChildProcess } from 'node:child_process';
import { existsSync } from 'node:fs';
import { mkdtemp, rm } from 'node:fs/promises';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { startScriptedModel } from './scriptedModel.ts';

const at = (path: string) => fileURLToPath(new URL(path, import.meta.url));

export interface RunningServer {
  /** The address of the app, such as http://127.0.0.1:5310. */
  origin: string;
  /** The key of loopback mode, and empty when people sign in elsewhere. It is new for each start and goes into no log. */
  token: string;
  stop(): Promise<void>;
}

/** The program to test: the published one in the workflow, and the last build otherwise. */
function serverPath(): string {
  const path = process.env['AGENT_SERVER_DLL'] ?? at('../../../agent-server/bin/Release/net10.0/PowerSharp.AgentServer.dll');
  if (!existsSync(path)) throw new Error('The agent server is not built. Build apps/agent-server in Release, or set AGENT_SERVER_DLL to its PowerSharp.AgentServer.dll.');
  return path;
}

export async function startAgentServer(options: { port?: number; settings?: Record<string, string> } = {}): Promise<RunningServer> {
  const model = await startScriptedModel();
  const data = await mkdtemp(join(tmpdir(), 'powersharp-e2e-'));
  let server: ChildProcess | null = null;

  const stop = async (): Promise<void> => {
    if (server !== null && server.exitCode === null && server.signalCode === null) {
      const running = server;
      const ended = new Promise((resolve) => running.once('exit', resolve));
      running.kill('SIGTERM');
      const timer = setTimeout(() => running.kill('SIGKILL'), 10_000);
      await ended;
      clearTimeout(timer);
    }
    await model.close();
    await rm(data, { recursive: true, force: true });
  };

  // Settings of the caller's environment must not reach the server, such as the address and the key of a real model.
  const environment = Object.fromEntries(Object.entries(process.env).filter(([name]) => !name.toUpperCase().startsWith('POWERSHARP_')));
  const isLoopback = options.settings?.['Authentication__Mode'] !== 'bearer';
  const settings = {
    Model__Address: model.url,
    Model__Name: 'scripted',
    Model__Key: 'not-a-key',
    // Tests run at the same time and share the one person of loopback mode.
    Limits__WorkspacesPerPrincipal: '500',
    Limits__RunsPerPrincipal: '50',
    Limits__StreamsPerPrincipal: '200',
    Limits__RequestsPerMinute: '100000',
    ...options.settings,
  };
  try {
    server = spawn('dotnet', [serverPath(), '--urls', `http://127.0.0.1:${options.port ?? 0}`, '--data', data, '--web', at('../../dist')], {
      env: { ...environment, ...Object.fromEntries(Object.entries(settings).map(([name, value]) => [`POWERSHARP_AGENT_SERVER_${name}`, value])) },
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    const output = await new Promise<string>((resolve, reject) => {
      let text = '';
      const take = (piece: Buffer) => {
        text += piece.toString('utf8');
        if (isLoopback ? /#token=\S+\s/.test(text) : /^Open http\S+\s/m.test(text)) resolve(text);
      };
      const redacted = () => text.replace(/#token=\S+/g, '#token=…');
      server!.stdout!.on('data', take);
      server!.stderr!.on('data', take);
      server!.once('error', reject);
      server!.once('exit', (code) => reject(new Error(`The agent server ended with code ${code}:\n${redacted()}`)));
      setTimeout(() => reject(new Error(`The agent server did not start within a minute:\n${redacted()}`)), 60_000).unref();
    });
    if (!isLoopback) return { origin: `http://127.0.0.1:${options.port}`, token: '', stop };
    const [, origin, token] = /(http:\/\/\S+?)\/#token=(\S+)/.exec(output)!;
    return { origin: origin!, token: token!, stop };
  } catch (error) {
    await stop();
    throw error;
  }
}
