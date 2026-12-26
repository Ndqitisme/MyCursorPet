/** Keeps drawing and pixel readback off the page's thread. */
import { CharacterRenderer } from './characterRenderer';
import type { DrawReply, DrawRequest } from './characterSkin';

let renderer: CharacterRenderer | null = null;

self.onmessage = ({ data: { id, design, clip, view, index, unit, yaw } }: MessageEvent<DrawRequest>): void => {
  let reply: DrawReply;
  try {
    renderer ??= new CharacterRenderer();
    const frames = index === null ? renderer.clip(design, clip, view) : [renderer.frame(design, clip, view, index, unit, yaw)];
    reply = { id, frames };
  } catch (err) {
    reply = { id, error: err instanceof Error ? err.message : String(err) };
  }
  self.postMessage(reply, { transfer: 'frames' in reply ? reply.frames.map((f) => f.image.data.buffer) : [] });
};
