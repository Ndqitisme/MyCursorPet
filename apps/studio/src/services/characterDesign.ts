/**
 * What a user can change on the project's own characters.
 * PRESETS mirrors STYLES in tools/pet-forge/muc_rig.py, which stays the source for the shipped skins: change both together.
 */
export const PRESET_IDS = ['muc', 'com', 'que', 'khoai', 'dau'] as const;
export type PresetId = (typeof PRESET_IDS)[number];

export const EARS = ['cat', 'lop', 'tall', 'round', 'drop'] as const;
export const TAILS = ['slim', 'long', 'bushy', 'puff'] as const;
export const MUZZLES = ['flat', 'short', 'medium', 'long'] as const;
export const PUPILS = ['slit', 'round'] as const;
export const SOCKS = ['none', 'one', 'front', 'all'] as const;
export const ACCESSORIES = ['none', 'scarf', 'collar', 'bow'] as const;
export const MARKS = ['belly', 'patches', 'moon', 'tailTip', 'notch'] as const;
export const COLOR_SLOTS = ['fur', 'fur2', 'patch', 'eyeTop', 'eyeBottom', 'nose', 'line', 'acc'] as const;

export type Mark = (typeof MARKS)[number];
export type ColorSlot = (typeof COLOR_SLOTS)[number];

export interface CharacterDesign {
  ears: (typeof EARS)[number];
  tail: (typeof TAILS)[number];
  muzzle: (typeof MUZZLES)[number];
  pupil: (typeof PUPILS)[number];
  socks: (typeof SOCKS)[number];
  accessory: (typeof ACCESSORIES)[number];
  marks: Record<Mark, boolean>;
  /** #rrggbb */
  colors: Record<ColorSlot, string>;
}

const marks = (...on: Mark[]): Record<Mark, boolean> => Object.fromEntries(MARKS.map((m) => [m, on.includes(m)])) as Record<Mark, boolean>;

export const PRESETS: Record<PresetId, CharacterDesign> = {
  muc: {
    ears: 'cat', tail: 'long', muzzle: 'flat', pupil: 'slit', socks: 'one', accessory: 'none', marks: marks('moon', 'notch'),
    colors: { fur: '#101116', fur2: '#f6f6f6', patch: '#4a4f5c', eyeTop: '#129286', eyeBottom: '#80f2d0', nose: '#ec8a8a', line: '#687080', acc: '#c83c32' },
  },
  com: {
    ears: 'tall', tail: 'puff', muzzle: 'flat', pupil: 'round', socks: 'front', accessory: 'scarf', marks: marks('belly'),
    colors: { fur: '#c4804a', fur2: '#fae8cc', patch: '#8a5230', eyeTop: '#3a2216', eyeBottom: '#784a2c', nose: '#ea9298', line: '#5c341e', acc: '#5c7a46' },
  },
  que: {
    ears: 'tall', tail: 'bushy', muzzle: 'medium', pupil: 'slit', socks: 'none', accessory: 'none', marks: marks('belly', 'tailTip'),
    colors: { fur: '#a83e30', fur2: '#fcecd6', patch: '#6e241c', eyeTop: '#966014', eyeBottom: '#face60', nose: '#2e1a1c', line: '#521c18', acc: '#2f6f73' },
  },
  khoai: {
    ears: 'round', tail: 'puff', muzzle: 'short', pupil: 'round', socks: 'none', accessory: 'bow', marks: marks('belly'),
    colors: { fur: '#7a6296', fur2: '#e2d2ee', patch: '#574273', eyeTop: '#281c38', eyeBottom: '#604c80', nose: '#382646', line: '#3a2a4e', acc: '#f4b03e' },
  },
  dau: {
    ears: 'drop', tail: 'slim', muzzle: 'long', pupil: 'round', socks: 'none', accessory: 'collar', marks: marks('patches'),
    colors: { fur: '#e2ceac', fur2: '#fff8ea', patch: '#704e36', eyeTop: '#3c281a', eyeBottom: '#805634', nose: '#3a2a26', line: '#705238', acc: '#3a7ca8' },
  },
};

/** Marks that need a body part the design may not have. */
export function markAvailable(design: CharacterDesign, mark: Mark): boolean {
  if (mark === 'tailTip') return design.tail !== 'puff';
  if (mark === 'notch') return design.ears === 'cat' || design.ears === 'tall';
  return true;
}

export function colorUsed({ marks: m, accessory }: CharacterDesign, slot: ColorSlot): boolean {
  if (slot === 'patch') return m.patches;
  if (slot === 'acc') return accessory !== 'none';
  return true;
}

export function toRgb(hex: string): [number, number, number] {
  const n = parseInt(hex.slice(1), 16);
  return [n >> 16, (n >> 8) & 255, n & 255];
}

/** Error text that stands for a browser without WebGL2. */
export const NO_WEBGL2 = 'webgl2-unavailable';

/** Dark fur is lit by its rim instead of being shaded. */
export function isDark(hex: string): boolean {
  const [r, g, b] = toRgb(hex);
  return r + g + b < 200;
}

/** Colour sets chosen by eye; random designs pick a whole set so that fur, eyes and accessory match. */
const PALETTES: readonly (readonly string[])[] = [
  // fur, fur2, patch, eyeTop, eyeBottom, nose, line, acc
  ['#1b1d2a', '#e8ecf6', '#4b5170', '#2c5fa8', '#9fd4ff', '#d98a96', '#7a83a0', '#e0a93a'],
  ['#8d949e', '#f4f5f7', '#5b626d', '#3f7a3a', '#c5e08a', '#d98a8a', '#474d57', '#c8503f'],
  ['#e39a4c', '#fff1da', '#b5652a', '#4d6b1f', '#c8dc6a', '#c96f5e', '#7a441c', '#2f7f86'],
  ['#f1ebe0', '#ffffff', '#c98a52', '#2d6fa3', '#a5dcf5', '#e39a98', '#8a7660', '#c2473d'],
  ['#6b4a36', '#ecd9c0', '#452c1e', '#8a5a14', '#f0c060', '#2e1c16', '#3a2418', '#d9803a'],
  ['#e8b9b4', '#fff4f0', '#c4807c', '#5a2f3c', '#a86478', '#b85a62', '#84484c', '#6d8f6a'],
  ['#7f9c86', '#eef4e6', '#557060', '#2a3a26', '#6e8a4c', '#3c4a3a', '#374a3c', '#e2b04a'],
  ['#6d87a8', '#e9f0f7', '#475d7c', '#1f2c44', '#5876a4', '#2c3a50', '#30415a', '#f0b9a0'],
  ['#d8c25e', '#fff8da', '#a08430', '#3a3014', '#8a7430', '#5c4418', '#6b5620', '#4d6fa0'],
  ['#4a4a52', '#dcdce2', '#2c2c33', '#a86a10', '#f6cf62', '#c98a8a', '#1e1e24', '#3f9a8c'],
  ['#c98f7a', '#f9e6da', '#8f5544', '#3e2a24', '#8c5e4c', '#5a322a', '#5e352a', '#4a6d8c'],
  ['#b7a7cf', '#f6f0fc', '#8672a6', '#3a2a5c', '#8468b8', '#8c5a86', '#54427a', '#e58a7c'],
];

const pick = <T>(list: readonly T[]): T => list[Math.floor(Math.random() * list.length)]!;

export function randomDesign(): CharacterDesign {
  const palette = pick(PALETTES);
  const chance = (p: number): boolean => Math.random() < p;
  const design: CharacterDesign = {
    ears: pick(EARS), tail: pick(TAILS), muzzle: pick(MUZZLES), pupil: pick(PUPILS), socks: pick(SOCKS), accessory: pick(ACCESSORIES),
    marks: { belly: chance(0.5), patches: chance(0.35), moon: false, tailTip: chance(0.4), notch: chance(0.15) },
    colors: Object.fromEntries(COLOR_SLOTS.map((slot, i) => [slot, palette[i]!])) as Record<ColorSlot, string>,
  };
  // The chest moon is white, so it only shows on dark fur without a light belly
  design.marks.moon = isDark(design.colors.fur) && !design.marks.belly && chance(0.6);
  for (const m of MARKS) design.marks[m] &&= markAvailable(design, m);
  return design;
}
