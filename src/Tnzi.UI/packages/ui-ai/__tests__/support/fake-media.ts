/**
 * A fake microphone for the recording engine: `getUserMedia`, `MediaRecorder`
 * and a Web Audio analyser whose level a test sets. happy-dom has none of them.
 *
 * `installFakeMedia()` stubs the globals (undo with `vi.unstubAllGlobals()`)
 * and returns the handles a test drives.
 */
import { vi } from 'vitest';

export class FakeMediaRecorder {
  static instances: FakeMediaRecorder[] = [];
  static isTypeSupported = (type: string): boolean => type.startsWith('audio/webm');

  state: 'inactive' | 'recording' = 'inactive';
  readonly mimeType: string;
  ondataavailable: ((event: { data: Blob }) => void) | null = null;
  onstop: (() => void) | null = null;
  onerror: (() => void) | null = null;
  /** The bytes the next stop hands over; empty for "recorded nothing". */
  payload = 'fake-audio';

  constructor(_stream: unknown, options?: { mimeType?: string }) {
    this.mimeType = options?.mimeType ?? 'audio/webm';
    FakeMediaRecorder.instances.push(this);
  }

  start(): void {
    this.state = 'recording';
  }

  stop(): void {
    if (this.state === 'inactive') return;
    this.state = 'inactive';
    if (this.payload) this.ondataavailable?.({ data: new Blob([this.payload], { type: this.mimeType }) });
    this.onstop?.();
  }
}

export interface FakeMedia {
  readonly track: { stop: ReturnType<typeof vi.fn> };
  readonly getUserMedia: ReturnType<typeof vi.fn>;
  /** The level the analyser reports, as a constant amplitude (0 = digital silence, 0.1 = -20 dBFS). */
  amplitude: number;
  /** Freeze the audio clock: the analyser has nothing new (a stalled stream). */
  stalled: boolean;
  /** The state every audio context reports (`suspended`: the browser has not let it run). */
  contextState: 'running' | 'suspended' | 'closed';
  /** Audio contexts made so far, and how many were closed. */
  contextsOpened: number;
  contextsClosed: number;
  readonly recorders: FakeMediaRecorder[];
  latestRecorder(): FakeMediaRecorder;
}

export function installFakeMedia(options: { refuse?: string } = {}): FakeMedia {
  FakeMediaRecorder.instances = [];
  const track = { stop: vi.fn() };
  const stream = { getTracks: () => [track] };
  const getUserMedia = vi.fn(async () => {
    if (options.refuse) throw Object.assign(new Error('refused'), { name: options.refuse });
    return stream;
  });

  const media: FakeMedia = {
    track,
    getUserMedia,
    amplitude: 0,
    stalled: false,
    contextState: 'running',
    contextsOpened: 0,
    contextsClosed: 0,
    recorders: FakeMediaRecorder.instances,
    latestRecorder: () => FakeMediaRecorder.instances[FakeMediaRecorder.instances.length - 1]!,
  };

  class FakeAudioContext {
    private time = 0;
    constructor() {
      media.contextsOpened += 1;
    }
    get state(): string {
      return media.contextState;
    }
    get currentTime(): number {
      if (!media.stalled && media.contextState === 'running') this.time += 0.05;
      return this.time;
    }
    createMediaStreamSource() {
      return { connect: () => undefined };
    }
    createAnalyser() {
      return {
        fftSize: 2048,
        getFloatTimeDomainData: (buffer: Float32Array) => {
          for (let i = 0; i < buffer.length; i += 1) buffer[i] = i % 2 === 0 ? media.amplitude : -media.amplitude;
        },
      };
    }
    resume() {
      return Promise.resolve();
    }
    close() {
      media.contextsClosed += 1;
      return Promise.resolve();
    }
  }

  vi.stubGlobal('MediaRecorder', FakeMediaRecorder);
  vi.stubGlobal('AudioContext', FakeAudioContext);
  vi.stubGlobal('navigator', {
    ...globalThis.navigator,
    userAgent: globalThis.navigator.userAgent,
    platform: 'Win32',
    mediaDevices: { getUserMedia },
  });
  return media;
}
