/**
 * GPU version of _raster and _finish in tools/pet-forge/muc_rig.py, which stays the source for the shipped skins: change both together.
 * Texture row 0 is the top of the picture in every pass.
 */
export const MAX_CAPSULES = 56;

const HEAD = `#version 300 es
precision highp float;
precision highp int;
out vec4 outColor;
`;

export const VERTEX = `#version 300 es
void main() { gl_Position = vec4(gl_VertexID == 1 ? 3.0 : -1.0, gl_VertexID == 2 ? 3.0 : -1.0, 0.0, 1.0); }`;

/** Colour and coverage of the bare character, one ray per pixel. */
export const RASTER = `${HEAD}
#define CAPSULES ${MAX_CAPSULES}
#define TAU 6.28318530718
const int FUR = 0, SOCK = 1, SHIN = 2, BALL = 3, NOTCH = 4, ACC = 5;
uniform vec4 uA[CAPSULES];      // start, radius
uniform vec4 uB[CAPSULES];      // end, radius
uniform vec2 uK[CAPSULES];      // blend distance, material
uniform int uCount;
uniform vec3 uX, uY, uZ;        // camera axes in character space
uniform vec3 uOrigin, uPivot;
uniform vec2 uPivot2D;
uniform vec3 uGrid;             // picture centre x, ground line y, size of one pixel
uniform vec3 uLo, uHi;
uniform vec3 uHeadPos, uChest, uPelvis;
uniform mat3 uHead;
uniform vec3 uFur, uFur2, uPatch, uEyeTop, uEyeBottom, uNose, uLine, uAcc;
uniform bool uDark, uSlit, uBelly, uPatches, uMoon;
uniform int uEyes;              // 0 open, 1 closed, 2 happy, 3 dizzy
uniform float uOpen, uMouth;

int near[CAPSULES];
int nearCount = 0;

float capsule(vec3 q, int i, out float h) {
  vec4 a = uA[i], b = uB[i];
  vec3 ba = b.xyz - a.xyz, pa = q - a.xyz;
  h = clamp(dot(pa, ba) / (dot(ba, ba) + 1e-9), 0.0, 1.0);
  return length(pa - h * ba) - mix(a.w, b.w, h);
}

float field(vec3 q) {
  float d = 9.0, h;
  for (int n = 0; n < nearCount; n++) {
    int i = near[n];
    vec2 km = uK[i];
    if (int(km.y) == NOTCH) { d = max(d, uA[i].w - length(q - uA[i].xyz)); continue; }
    float e = capsule(q, i, h);
    float w = clamp(0.5 + 0.5 * (d - e) / km.x, 0.0, 1.0);
    d += (e - d) * w - km.x * w * (1.0 - w);
  }
  return d;
}

int materialAt(vec3 q) {
  float best = 9.0, h;
  int m = FUR;
  for (int n = 0; n < nearCount; n++) {
    int i = near[n], mat = int(uK[i].y);
    if (mat == NOTCH) continue;
    float e = capsule(q, i, h);
    if (e < best) { best = e; m = mat == SHIN ? (h > 0.5 ? SOCK : FUR) : mat; }
  }
  return m;
}

bool ellipse(vec2 p, vec2 r) { p /= r; return dot(p, p) < 1.0; }

void face(inout vec3 col, vec3 f) {
  if (f.z <= 0.08) return;
  float x = f.x, y = f.y;
  vec3 mark = uDark ? uEyeBottom : uLine;       // closed eyes must read on the fur
  for (float s = -1.0; s < 2.0; s += 2.0) {
    float ex = x - s * 0.128, ey = y + 0.005;
    if (uEyes == 0 && uOpen > 0.3) {
      float c = cos(0.16 * s), d = sin(0.16 * s);
      vec2 e = vec2(ex * c + ey * d, -ex * d + ey * c);
      if (ellipse(e, vec2(0.080, 0.090 * uOpen))) {
        col = mix(uEyeBottom, uEyeTop, clamp((e.y + 0.09) / 0.18, 0.0, 1.0));
        if (ellipse(e, uSlit ? vec2(0.034, 0.074 * uOpen) : vec2(0.056, 0.066 * uOpen))) col = vec3(7.0, 9.0, 12.0);
        if (length(e + vec2(0.026, -0.036 * uOpen)) < 0.020 * uOpen) col = vec3(255.0);
      }
    } else if (uEyes == 3) {
      float r = length(vec2(ex, ey));
      if (r < 0.082 && mod(r / 0.026 - atan(ey, ex * s) / TAU, 1.0) < 0.42) col = mark;
    } else {
      float up = uEyes == 2 ? 1.0 : -1.0, v = ey + 0.035 * up;
      if (abs(length(vec2(ex, v)) - 0.066) < 0.013 && v * up > 0.012) col = mark;
    }
  }
  if (uMouth > 0.05) {
    if (ellipse(vec2(x, y + 0.150), vec2(0.050, 0.052 * uMouth))) {
      col = vec3(128.0, 24.0, 40.0);
      if (length(vec2(x, y + 0.150 + 0.035 * uMouth)) < 0.030) col = vec3(240.0, 128.0, 134.0);
    }
  } else if (y < -0.118) {
    if (abs(length(vec2(abs(x) - 0.026, y + 0.118)) - 0.026) < 0.0055) col = uLine;
  }
  if (ellipse(vec2(x, y + 0.095), vec2(0.025, 0.017))) col = uNose;
}

void main() {
  outColor = vec4(0.0);
  vec2 g = vec2(gl_FragCoord.x - uGrid.x, uGrid.y - gl_FragCoord.y) * uGrid.z;
  vec3 o = uOrigin + g.x * uX + g.y * uY + 1.7 * uZ, d = -uZ;
  vec3 safe = mix(d, vec3(1e-6), lessThan(abs(d), vec3(1e-6)));
  vec3 t1 = (uLo - o) / safe, t2 = (uHi - o) / safe, lo = min(t1, t2), hi = max(t1, t2);
  float t = max(max(lo.x, max(lo.y, lo.z)), 0.0), far = min(hi.x, min(hi.y, hi.z));
  if (t >= far) return;

  // A shape further from the ray than its blend distance cannot change what the ray hits
  vec2 s = g - uPivot2D;
  float gap = 9.0;
  for (int i = 0; i < uCount; i++) {
    vec3 a3 = uA[i].xyz - uPivot, b3 = uB[i].xyz - uPivot;
    vec2 a = vec2(dot(uX, a3), dot(uY, a3)), e = vec2(dot(uX, b3), dot(uY, b3)) - a;
    float side = length(s - a - clamp(dot(s - a, e) / (dot(e, e) + 1e-9), 0.0, 1.0) * e) - max(uA[i].w, uB[i].w);
    gap = min(gap, side);
    if (side < uK[i].x + 0.03) near[nearCount++] = i;
  }
  if (gap >= 0.03) return;

  bool hit = false;
  for (int i = 0; i < 48; i++) {
    float e = field(o + t * d);
    t += e * 0.95;
    if (e < 0.003) { hit = true; break; }
    if (t >= far) break;
  }
  if (!hit) return;

  vec3 q = o + t * d;
  int mat = materialAt(q);
  vec2 h = vec2(0.004, 0.0);
  vec3 n = normalize(vec3(field(q + h.xyy) - field(q - h.xyy), field(q + h.yxy) - field(q - h.yxy), field(q + h.yyx) - field(q - h.yyx)));
  vec3 nc = vec3(dot(n, uX), dot(n, uY), dot(n, uZ));
  float rim = pow(clamp(1.0 - nc.z, 0.0, 1.0), 3.0), top = clamp(dot(nc, vec3(-0.43, 0.77, 0.47)), 0.0, 1.0), lit = clamp(dot(nc, vec3(-0.3, 0.8, 0.52)), 0.0, 1.0);
  float soft = 0.76 + 0.26 * lit - rim * 0.36;  // light fur: shaded, with a darker edge
  vec3 col = uDark ? uFur + rim * vec3(36.0, 50.0, 70.0) + top * top * top * vec3(24.0, 27.0, 35.0) : uFur * soft;
  vec3 f = (q - uHeadPos) * uHead;
  float fr = length(f);
  bool fur = mat == FUR;
  if (uBelly && fur && ((q.y - uChest.y < -0.02 && abs(q.x) < 0.13 && n.y < 0.25 && fr > 0.30)
      || (f.y < -0.03 && f.z > 0.10 && ellipse(vec2(f.x, f.y + 0.13), vec2(0.19, 0.11))))) mat = SOCK;
  if (uPatches && fur && (length(f - vec3(-0.15, 0.06, 0.17)) < 0.15 || length(q - uPelvis - vec3(0.10, 0.16, -0.02)) < 0.17
      || (f.x > 0.20 && fr < 0.45 && fr > 0.27))) col = uPatch * soft;
  if (mat == SOCK) col = uFur2 * soft;
  if (mat == ACC) col = uAcc * soft;
  if (mat == BALL) {
    vec3 w = q - uA[0].xyz;
    col = abs(w.y) < 0.014 || length(vec2(w.x, w.y + 0.03)) < 0.026 ? vec3(250.0, 214.0, 130.0) : vec3(120.0, 40.0, 26.0) + lit * vec3(104.0, 52.0, 38.0);
  }
  vec3 u = q - uChest;
  if (uMoon && fur && u.z > 0.08 && length(vec2(u.x, u.y + 0.02)) < 0.070 && length(vec2(u.x - 0.030, u.y - 0.022)) > 0.062 && n.z > 0.45
      && !(fr < 0.33 && f.y > -0.22)) col = vec3(240.0, 241.0, 238.0);
  if ((mat == FUR || mat == SOCK) && fr < 0.46 && dot(n, uHead[2]) > 0.05) face(col, f);
  outColor = vec4(floor(clamp(col, 0.0, 255.0)) / 255.0, 1.0);
}`;

/** The passes below work on the finished cell; uShift moves the raster onto the baseline. Channel r = working value, g = closed silhouette. */
const MASK = `${HEAD}
precision highp sampler2D;
uniform sampler2D uSource;
uniform ivec2 uShift;
uniform int uUnit;              // pixels per frame pixel
float at(ivec2 p) {
  ivec2 size = textureSize(uSource, 0);
  return any(lessThan(p, ivec2(0))) || any(greaterThanEqual(p, size)) ? 0.0 : texelFetch(uSource, p, 0).CHANNEL;
}
`;
const morph = (channel: string, start: string, op: string): string => `${MASK.replace('CHANNEL', channel)}
void main() {
  ivec2 p = ivec2(gl_FragCoord.xy) - uShift;
  int r = 3 * uUnit / 2;
  float v = ${start};
  for (int y = -r; y <= r; y++) {
    int w = int(round(float(r) * sqrt(1.0 - float(y * y) / float(r * r))));
    for (int x = -w; x <= w; x++) v = ${op}(v, at(p + ivec2(x, y)));
  }
  outColor = vec4(v, v, 0.0, 1.0);
}`;
export const DILATE = morph('a', '0.0', 'max');
export const ERODE = morph('r', '1.0', 'min');

/** Distance to the silhouette within this row, then (BORDER) across rows: the white sticker border before it is softened. */
export const DISTANCE_X = `${MASK.replace('CHANNEL', 'g')}
void main() {
  ivec2 p = ivec2(gl_FragCoord.xy);
  int best = 255;
  for (int x = -3 * uUnit - 1; x <= 3 * uUnit + 1; x++) if (at(p + ivec2(x, 0)) > 0.5) best = min(best, abs(x));
  outColor = vec4(float(best) / 255.0, at(p), 0.0, 1.0);
}`;
export const BORDER = `${MASK.replace('CHANNEL', 'r')}
void main() {
  ivec2 p = ivec2(gl_FragCoord.xy);
  float best = 255.0;
  for (int y = -3 * uUnit - 1; y <= 3 * uUnit + 1; y++) {
    ivec2 c = p + ivec2(0, y);
    if (c.y >= 0 && c.y < textureSize(uSource, 0).y) best = min(best, length(vec2(at(c) * 255.0, float(y))));
  }
  outColor = vec4(clamp(3.0 * float(uUnit) - best + 0.5, 0.0, 1.0), texelFetch(uSource, p, 0).g, 0.0, 1.0);
}`;

const BLUR = `
float blur(ivec2 p, ivec2 axis) {
  float sigma = 0.4 * float(uUnit), sum = 0.0, total = 0.0;
  int r = int(ceil(3.6 * sigma));
  for (int i = -r; i <= r; i++) {
    float w = exp(-0.5 * float(i * i) / (sigma * sigma));
    sum += w * at(p + i * axis);
    total += w;
  }
  return sum / total;
}`;
export const BLUR_X = `${MASK.replace('CHANNEL', 'r')}${BLUR}
void main() {
  ivec2 p = ivec2(gl_FragCoord.xy);
  outColor = vec4(blur(p, ivec2(1, 0)), texelFetch(uSource, p, 0).g, 0.0, 1.0);
}`;

/** Character over border over ground shadow, averaged from 2 x 2 pixels to one. */
export const COMPOSITE = `${MASK.replace('CHANNEL', 'r')}${BLUR}
uniform sampler2D uRaster;
uniform vec3 uFur;
uniform vec4 uShadow;           // centre, half width, half height; no shadow when the height is 0
float cdf(float x) { float a = abs(x), t = 1.0 / (1.0 + 0.33267 * a);
  float p = 0.3989423 * exp(-0.5 * a * a) * t * (0.4361836 + t * (-0.1201676 + t * 0.937298));
  return x > 0.0 ? 1.0 - p : p; }
float shadow(vec2 p) {
  if (uShadow.w == 0.0) return 0.0;
  float sigma = 3.2 * float(uUnit), sum = 0.0;
  for (float y = -uShadow.w; y <= uShadow.w; y += 1.0) {
    float half_ = uShadow.z * sqrt(1.0 - y * y / (uShadow.w * uShadow.w)) + 0.5, dy = p.y - uShadow.y - y, dx = p.x - uShadow.x;
    sum += exp(-0.5 * dy * dy / (sigma * sigma)) * (cdf((dx + half_) / sigma) - cdf((dx - half_) / sigma));
  }
  return 0.16 * sum / (sigma * 2.5066283);
}
void main() {
  ivec2 base = ivec2(gl_FragCoord.xy) * 2;
  vec4 sum = vec4(0.0);
  float sh = shadow(vec2(base) + 1.0);
  for (int i = 0; i < 4; i++) {
    ivec2 p = base + ivec2(i & 1, i >> 1), q = p - uShift;
    float body = texelFetch(uSource, p, 0).g > 0.5 ? 1.0 : 0.0, border = max(blur(p, ivec2(0, 1)), body);
    vec4 r = any(lessThan(q, ivec2(0))) || any(greaterThanEqual(q, textureSize(uRaster, 0))) ? vec4(0.0) : texelFetch(uRaster, q, 0);
    vec3 col = r.a > 0.5 ? r.rgb : uFur * 0.8;  // hairline slits between limbs would fill with white border
    sum += vec4(vec3(border - body) + col * body + vec3(15.0, 23.0, 42.0) / 255.0 * sh * (1.0 - border), border + sh * (1.0 - border));
  }
  sum /= 4.0;
  outColor = sum.a * 255.0 < 15.5 ? vec4(0.0) : vec4(sum.rgb / sum.a, sum.a);
}`;
