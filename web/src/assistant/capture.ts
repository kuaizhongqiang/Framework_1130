// Canvas screenshot for the assistant, with the documented degradation chain
// (design/assistant.md §8): shell capture -> captureStream -> toDataURL -> image_unavailable.
// Never writes to disk; the data URL lives in memory for one request only.

import { AssistantError } from './client';
import type { Shot } from './executor';

export interface CaptureOptions {
  maxEdge?: number;
  quality?: number;
  maxBytes?: number;
}

const DEFAULTS = { maxEdge: 1280, quality: 0.7, maxBytes: 300 * 1024 };

type ShellCapture = (() => Promise<string>) | undefined;

interface ShellHook {
  capture?: ShellCapture;
}

const MAX_WAIT_MS = 1200;

function shellCapture(): ShellCapture {
  const hook = (globalThis as unknown as { __frameworkShell?: ShellHook }).__frameworkShell;
  return hook && typeof hook.capture === 'function' ? hook.capture : undefined;
}

function bytesOfDataUrl(dataUrl: string): number {
  const comma = dataUrl.indexOf(',');
  return comma < 0 ? 0 : Math.floor((dataUrl.length - comma - 1) * 0.75);
}

function scaleToJpeg(source: HTMLCanvasElement | HTMLVideoElement, options: Required<CaptureOptions>): string {
  const width = source instanceof HTMLVideoElement ? source.videoWidth : source.width;
  const height = source instanceof HTMLVideoElement ? source.videoHeight : source.height;
  if (!width || !height) throw new AssistantError('assistant.image_unavailable', 'canvas has no drawable size');

  const scale = Math.min(1, options.maxEdge / Math.max(width, height));
  const target = document.createElement('canvas');
  target.width = Math.max(1, Math.round(width * scale));
  target.height = Math.max(1, Math.round(height * scale));
  const context = target.getContext('2d');
  if (!context) throw new AssistantError('assistant.image_unavailable', 'no 2d context');
  context.drawImage(source, 0, 0, target.width, target.height);
  return target.toDataURL('image/jpeg', options.quality);
}

async function fromCaptureStream(canvas: HTMLCanvasElement, options: Required<CaptureOptions>): Promise<string> {
  const stream = canvas.captureStream?.();
  if (!stream) throw new AssistantError('assistant.image_unavailable', 'captureStream is unavailable');
  try {
    const video = document.createElement('video');
    video.muted = true;
    video.playsInline = true;
    video.srcObject = stream;
    await video.play();

    await new Promise<void>((resolve) => {
      let settled = false;
      const finish = () => {
        if (settled) return;
        settled = true;
        resolve();
      };
      const withFrame = video as HTMLVideoElement & {
        requestVideoFrameCallback?: (callback: () => void) => number;
      };
      if (typeof withFrame.requestVideoFrameCallback === 'function') {
        withFrame.requestVideoFrameCallback(finish);
      }
      setTimeout(finish, MAX_WAIT_MS);
    });

    return scaleToJpeg(video, options);
  } finally {
    stream.getTracks().forEach((track) => track.stop());
  }
}

/** Platform severity of the failure for the panel: code + short message, never a stack. */
export async function captureCanvas(canvas: HTMLCanvasElement, options: CaptureOptions = {}): Promise<Shot> {
  const opts: Required<CaptureOptions> = { ...DEFAULTS, ...options };
  const attempts: Array<() => Promise<string>> = [];

  const shell = shellCapture();
  if (shell) attempts.push(shell);
  attempts.push(() => fromCaptureStream(canvas, opts));
  attempts.push(async () => {
    const raw = canvas.toDataURL('image/jpeg', opts.quality);
    // A WebGL canvas without preserveDrawingBuffer returns an empty (or tiny) image.
    if (raw.length < 1024) throw new AssistantError('assistant.image_unavailable', 'canvas is likely not preserved');
    return raw;
  });

  let last: unknown = null;
  for (const attempt of attempts) {
    try {
      const dataUrl = await attempt();
      const bytes = bytesOfDataUrl(dataUrl);
      if (bytes === 0) throw new AssistantError('assistant.image_unavailable', 'empty image');
      if (bytes > opts.maxBytes) {
        const smaller = canvas.width && canvas.height ? scaleToJpeg(canvas, { ...opts, quality: 0.55, maxEdge: 960 }) : dataUrl;
        const smallerBytes = bytesOfDataUrl(smaller);
        if (smallerBytes > opts.maxBytes) {
          throw new AssistantError('assistant.image_too_large', `image is ${smallerBytes} bytes`);
        }
        return { dataUrl: smaller, mimeType: 'image/jpeg', bytes: smallerBytes, width: canvas.width, height: canvas.height };
      }
      return { dataUrl, mimeType: 'image/jpeg', bytes, width: canvas.width, height: canvas.height };
    } catch (error) {
      last = error;
    }
  }

  if (last instanceof AssistantError) throw last;
  throw new AssistantError('assistant.image_unavailable', 'no capture path succeeded');
}
