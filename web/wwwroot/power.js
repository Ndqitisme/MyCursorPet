// The light effects of the Heroes: `HlslSource` of src/Powers.cs in the browser's shading language, on WebGL 2.
// Differences are only what the language asks for: ramp is HLSL's smoothstep, which may run downwards, and sq is pow(x, 2).
const vertex = `#version 300 es
layout(location = 0) in vec4 iAb;
layout(location = 1) in vec4 iColor;
layout(location = 2) in vec4 iShape;
uniform vec4 view;
out vec2 p;
flat out vec4 color;
flat out vec4 ab;
flat out vec4 shape;
void main() {
    vec2 a = iAb.xy, b = iAb.zw, d = b - a;
    float l = length(d);
    d = l > 0.001 ? d / l : vec2(1.0, 0.0);
    int k = int(iShape.z + 0.5);
    bool isSeg = (k == 0 || k == 7 || k == 15 || k == 17);
    float r = isSeg ? max(iShape.x, iShape.y) : iShape.x;
    float pad = (k == 0 || k == 7) ? r * 4.4 + 4.0 : (k == 15 || k == 17) ? r * 3.8 + 6.0 : r * 1.95 + 4.0;
    vec2 c = vec2((gl_VertexID & 1) != 0 ? 1.0 : -1.0, (gl_VertexID & 2) != 0 ? 1.0 : -1.0);
    p = (c.x > 0.0 ? b : a) + d * (c.x * pad) + vec2(-d.y, d.x) * (c.y * pad);
    gl_Position = vec4((p.x - view.x) / view.z * 2.0 - 1.0, 1.0 - (p.y - view.y) / view.w * 2.0, 0.0, 1.0);
    color = iColor; ab = iAb; shape = iShape;
}`;

const fragment = `#version 300 es
precision highp float;
in vec2 p;
flat in vec4 color;
flat in vec4 ab;
flat in vec4 shape;
out vec4 light;
float saturate(float v) { return clamp(v, 0.0, 1.0); }
vec3 saturate(vec3 v) { return clamp(v, 0.0, 1.0); }
float sq(float v) { return v * v; }
float ramp(float from, float to, float v) { float t = saturate((v - from) / (to - from)); return t * t * (3.0 - 2.0 * t); }
float ndot2(vec2 a, vec2 b) { return a.x * b.x - a.y * b.y; }
float sdEqTri(vec2 p, float r) {
    float k = 1.7320508;
    p.x = abs(p.x) - r;
    p.y = p.y + r / k;
    if (p.x + k * p.y > 0.0) p = vec2(p.x - k * p.y, -k * p.x - p.y) * 0.5;
    p.x -= clamp(p.x, -2.0 * r, 0.0);
    return -length(p) * sign(p.y);
}
// Rich jewel-toned deep-chroma optical glow hue: vibrant & luminous on dark, crisp colorful contrast cushion on white!
vec3 deepChroma(vec3 col) {
    float mx = max(col.r, max(col.g, col.b));
    float mn = min(col.r, min(col.g, col.b));
    vec3 sat = (mx - mn > 0.04) ? saturate((col - mn * 0.80) / max(mx - mn * 0.80, 0.12)) : col;
    return saturate(pow(max(sat, 0.002), vec3(1.32)) * 0.52 + vec3(0.012, 0.015, 0.036));
}
// Classic crisp 3-tier comic compositor (preserved for Bolt, Flame, Flake, Rock, Smoke, Ring, classic Crescent/Star)
vec4 compose3Tier(float d, float e, float r, vec2 q, vec3 col, vec3 interiorRgb, vec3 darkRim, float A, float rimScale, float rimOp, float auraStr, float auraDecay) {
    float rimW = clamp((1.55 * rimScale) / max(r, 1.0), 0.045 * rimScale, 0.23 * rimScale);
    float inA = saturate(0.5 - d / e);
    float rimA = saturate(0.5 - (d - rimW) / e) * rimOp;
    float dOut = max(0.0, d - rimW * 0.35);
    float quadGuard = 1.0 - ramp(1.38, 1.85, length(q));
    float auraFade = (1.0 - ramp(rimW + 0.10, rimW + 0.48, max(0.0, d))) * quadGuard;
    float auraA = auraStr * exp(-dOut * dOut * auraDecay) * auraFade;
    vec3 auraCol = saturate(col * 1.16);
    vec3 rgb12 = darkRim * rimA + (auraCol * auraA) * (1.0 - rimA);
    float  a12   = rimA + auraA * (1.0 - rimA);
    vec3 rgbF  = saturate(interiorRgb) * inA + rgb12 * (1.0 - inA);
    float  aF    = inA + a12 * (1.0 - inA);
    float  aIn   = saturate(A);
    float  fa    = saturate(aF * aIn);
    vec3 pm    = clamp(rgbF * aIn, 0.0, fa);
    return vec4(pm, fa);
}
// Crisp Cinema HDR bloom compositor: tight luminous optical halo -> vivid energy body -> white-hot core (ZERO blurry smudge, ZERO cartoon black ink!)
vec4 composeCinematic(float d, float e, vec2 q, vec3 col, vec3 bodyRgb, float hotK, float A, float haloW, float haloStr, float bodyOp) {
    float inA = saturate(0.5 - d / e) * bodyOp;
    float dPos = max(0.0, d);
    float quadGuard = 1.0 - ramp(1.32, 1.84, length(q));
    float tightGlow = exp(-sq(dPos / max(haloW * 0.32, 0.025)));
    float wideGlow  = exp(-sq(dPos / max(haloW, 0.08)));
    float haloA = saturate((tightGlow * 0.78 + wideGlow * 0.26) * haloStr) * quadGuard;
    vec3 deepCol = deepChroma(col);
    vec3 glowCol = mix(deepCol, saturate(col * 1.04), tightGlow * 0.56);
    vec3 innerCol = mix(saturate(bodyRgb), vec3(1.0, 0.99, 0.97), saturate(hotK));
    vec3 rgbF = innerCol * inA + (glowCol * haloA) * (1.0 - inA);
    float  aF   = inA + haloA * (1.0 - inA);
    float  aIn  = saturate(A);
    float  fa   = saturate(aF * aIn);
    return vec4(clamp(rgbF * aIn, 0.0, fa), fa);
}
// Pure volumetric optical light compositor (Anamorphic Lens Flares, God-Rays, EnergyRibbons, ShockWaves)
vec4 composeVolumetricLight(float coreI, float midI, float haloI, vec3 col, float A) {
    vec3 deepCol = deepChroma(col);
    float hA = saturate(haloI);
    float mA = saturate(midI);
    float cA = saturate(coreI);
    vec3 rgb = deepCol * hA;
    float  a   = hA;
    vec3 midCol = saturate(col * 1.20);
    rgb = midCol * mA + rgb * (1.0 - mA);
    a   = mA + a * (1.0 - mA);
    vec3 hotCol = mix(saturate(col * 1.12 + 0.38), vec3(1.0, 0.99, 0.96), 0.86);
    rgb = hotCol * cA + rgb * (1.0 - cA);
    a   = cA + a * (1.0 - cA);
    float aIn = saturate(A);
    float fa  = saturate(a * aIn);
    return vec4(clamp(rgb * aIn, 0.0, fa), fa);
}
vec4 shade() {
    vec2 a = ab.xy, b = ab.zw;
    float aa = max(0.5, length(fwidth(p)) * 0.7);
    float r = max(shape.x, 0.01);
    float A = saturate(color.a);
    vec3 col = saturate(color.rgb);
    vec3 defaultRim = col * 0.20 + vec3(0.025, 0.02, 0.06);
    int kind = int(shape.z + 0.5);

    if (kind == 0) {
        vec2 ba = b - a;
        float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float w = mix(shape.x, shape.y, t);
        float d = length(p - a - ba * t);
        float coreW = w * 1.18 + 0.35;
        float rimW = clamp(w * 0.60 + 1.15, 1.25, 2.5);
        float inA = saturate(0.5 - (d - coreW) / aa);
        float rimA = saturate(0.5 - (d - (coreW + rimW)) / aa) * 0.92;
        float fadeEdge = 1.0 - ramp(w * 2.3 + 1.5, w * 4.1 + 3.0, d);
        float auraA = 0.44 * exp(-d * d / (w * w * 5.2 + 2.4)) * fadeEdge * step(0.05, w);
        vec3 innerCol = mix(saturate(col * 1.16), vec3(1.0, 0.99, 0.95), 1.0 - ramp(0.0, w * 0.72 + 0.3, d));
        vec3 darkRim = col * 0.18 + vec3(0.02, 0.02, 0.08);
        vec3 auraCol = saturate(col * 1.15);
        vec3 rgb12 = darkRim * rimA + (auraCol * auraA) * (1.0 - rimA);
        float  a12   = rimA + auraA * (1.0 - rimA);
        vec3 rgbF  = innerCol * inA + rgb12 * (1.0 - inA);
        float  aF    = inA + a12 * (1.0 - inA);
        float  fa    = saturate(aF * A);
        return vec4(clamp(rgbF * A, 0.0, fa), fa);
    }
    if (kind == 7) {
        vec2 ba = b - a;
        float t = clamp(dot(p - a, ba) / max(dot(ba, ba), 1e-4), 0.0, 1.0);
        float al = saturate(clamp(0.5 - (length(p - a - ba * t) - mix(shape.x, shape.y, t) * 0.52) / aa, 0.0, 1.0) * A);
        return vec4(al, al, al, al);
    }
    if (kind == 15) {
        // EnergyRibbon: razor-silky glowing motion ribbon / hydro-jet / synthwave laser trail
        vec2 ba = b - a;
        float baDot = max(dot(ba, ba), 1e-4);
        float uLine = dot(p - a, ba) / baDot;
        float t = clamp(uLine, 0.0, 1.0);
        float w = max(mix(shape.x, shape.y, t), 0.25);
        float d = length(p - a - ba * t);
        float jointSoft = 0.62 + 0.38 * ramp(-0.28, 0.14, uLine);
        float edgeGuard = 1.0 - ramp(w * 2.1 + 2.0, w * 3.4 + 5.0, d);
        float shim = 0.90 + 0.10 * sin((t + shape.w) * 6.28318);
        float haloI = exp(-sq(d / (w * 1.68 + 1.3))) * 0.50 * jointSoft * edgeGuard;
        float midI  = (saturate(0.5 - (d - w * 1.06) / (aa * 1.15)) * 0.92 + exp(-sq(d / (w * 1.25 + 0.5))) * 0.34) * shim * edgeGuard;
        float coreI = saturate(0.5 - (d - w * 0.44) / (aa * 1.05)) * 0.96 * shim;
        return composeVolumetricLight(coreI, midI, haloI, col, A);
    }
    if (kind == 17) {
        // GodRay: sharp volumetric golden sunbeam / speed-lance / rainbow-splitting prismatic laser (turn > 1.5)
        vec2 ba = b - a;
        float baLen = max(length(ba), 1e-4);
        vec2 dir = ba / baLen;
        vec2 nrm = vec2(-dir.y, dir.x);
        float tRaw = dot(p - a, dir) / baLen;
        float t = clamp(tRaw, 0.0, 1.0);
        float sPerp = dot(p - a, nrm);
        float dPerp = abs(sPerp);
        float dEnd = max(0.0, max(-tRaw, tRaw - 1.0)) * baLen;
        float dEff = length(vec2(dPerp, dEnd));
        float w = max(mix(shape.x, shape.y, t), 0.32);
        float along = ramp(-0.02, 0.10, tRaw) * pow(saturate(1.0 - tRaw), 1.18);
        float edgeGuard = 1.0 - ramp(w * 1.9 + 2.0, w * 3.4 + 5.0, dEff);
        float coreI = exp(-sq(dEff / max(w * 0.40, 0.44))) * along * 0.98;
        float midI  = exp(-sq(dEff / max(w * 0.95, 0.85))) * along * 0.90;
        float haloI = exp(-sq(dEff / max(w * 1.65 + 1.2, 1.7))) * along * 0.48 * edgeGuard;
        vec3 rayCol = col;
        if (shape.w > 1.5) {
            float uDisp = clamp(sPerp / max(w * 1.08, 0.9), -1.0, 1.0);
            vec3 cCyan = vec3(0.05, 0.96, 1.00);
            vec3 cOrch = vec3(0.95, 0.24, 1.00);
            vec3 cGold = vec3(1.00, 0.88, 0.34);
            rayCol = (uDisp < 0.0) ? mix(col, cCyan, -uDisp) : mix(col, mix(cOrch, cGold, saturate(uDisp * 1.45 - 0.45)), uDisp);
        }
        return composeVolumetricLight(coreI, midI, haloI, rayCol, A);
    }

    vec2 q = vec2(p.x - a.x, a.y - p.y) / r;
    float e = max(aa / r, 0.008);
    float cs = cos(shape.w), sn = sin(shape.w);
    vec2 g = vec2(q.x * cs + q.y * sn, -q.x * sn + q.y * cs);

    if (kind == 1) {
        float sway = sin(q.y * 3.2 + shape.w) * 0.10 * saturate(q.y + 0.4);
        vec2 fq = vec2((q.x + sway) * (1.0 + max(0.0, q.y + 0.12) * 0.72), (q.y - 0.04) * (q.y > 0.0 ? 0.74 : 1.08));
        float d = length(fq) - 0.76;
        float coreK = 1.0 - ramp(0.06, 0.58, length(vec2(q.x * 1.15, q.y + 0.22)));
        vec3 interior = mix(saturate(col * 1.14), vec3(1.0, 0.97, 0.74), coreK);
        vec3 flameRim = col * 0.20 + vec3(0.07, 0.015, 0.015);
        return compose3Tier(d, e * 1.15, r, q, col, interior, flameRim, A, 0.95, 0.90, 0.34, 5.2);
    }
    if (kind == 2) {
        float an = (dot(g, g) > 1e-6) ? atan(g.y, g.x) : 0.0;
        float s6 = 1.04719755;
        an = abs(fract(an / s6 + 0.5) - 0.5) * s6;
        vec2 h = length(g) * vec2(cos(an), sin(an));
        float d = max(h.y - 0.095, h.x - 0.92);
        vec2 n1 = h - vec2(0.54, 0.0);
        d = min(d, max(abs(n1.y - n1.x) - 0.085, max(n1.x - 0.26, -n1.x)));
        d = min(d, length(g) - 0.23);
        float hubCore = 1.0 - ramp(0.08, 0.28, length(g));
        float armCore = ramp(0.02, -0.06, d) * 0.60;
        vec3 interior = mix(saturate(col * 1.15), vec3(1.0, 1.0, 1.0), max(hubCore * 0.92, armCore));
        vec3 iceRim = vec3(0.06, 0.16, 0.34);
        return compose3Tier(d, e, r, q, col, interior, iceRim, A, 1.0, 0.95, 0.30, 6.0);
    }
    if (kind == 3) {
        vec2 h = abs(g);
        float d = (sqrt(h.x) + sqrt(h.y) - 0.96) * 0.62;
        float coreK = 1.0 - ramp(-0.34, -0.04, d);
        if (shape.y < 0.0) {
            return composeCinematic(d, e * 1.12, q, col, saturate(col * 1.18), coreK * 0.96, A, 0.36, 0.72, 0.98);
        }
        vec3 interior = mix(saturate(col * 1.16), vec3(1.0, 0.99, 0.94), coreK);
        return compose3Tier(d, e * 1.1, r, q, col, interior, defaultRim, A, 1.0, 0.94, 0.34, 6.2);
    }
    if (kind == 4) {
        vec2 h = vec2(q.x, q.y / 0.52);
        float ringErr = abs(length(h) - 0.80);
        float d = (ringErr - 0.085) * 0.68;
        float ridge = 1.0 - ramp(0.0, 0.048, ringErr);
        vec3 interior = mix(saturate(col * 1.14), vec3(1.0, 0.99, 0.96), ridge * 0.72);
        return compose3Tier(d, e * 1.15, r, q, col, interior, defaultRim, A * 0.94, 0.95, 0.92, 0.26, 6.5);
    }
    if (kind == 5) {
        float d1 = length(g - vec2(0.24, 0.08)) - 0.56;
        float d2 = length(g + vec2(0.28, -0.06)) - 0.48;
        float d3 = length(g + vec2(0.02, 0.24)) - 0.50;
        float d = min(d1, min(d2, d3));
        vec3 hiCol = mix(saturate(col * 1.24), vec3(0.96, 0.95, 1.0), 0.30);
        vec3 loCol = saturate(col * 0.62 + vec3(0.03, 0.02, 0.06));
        vec3 interior = mix(loCol, hiCol, ramp(-0.42, 0.48, q.y + 0.10 * q.x));
        return compose3Tier(d, e * 1.45, r, q, col, interior, defaultRim, A, 0.85, 0.76, 0.20, 4.8);
    }
    if (kind == 6) {
        float d = max(max(abs(g.x), abs(g.y)), (abs(g.x) + abs(g.y)) * 0.72) - 0.76;
        float topLit = ramp(-0.12, 0.35, q.y - q.x * 0.35);
        float edgeBevel = ramp(-0.22, -0.04, d);
        vec3 baseCol = mix(col * 0.66, saturate(col * 1.22 + vec3(0.10, 0.07, 0.02)), topLit);
        vec3 interior = mix(baseCol, mix(baseCol, vec3(0.98, 0.90, 0.72), 0.36), edgeBevel * step(0.0, q.y));
        vec3 earthRim = vec3(0.14, 0.09, 0.06);
        return compose3Tier(d, e, r, q, col, interior, earthRim, A, 1.05, 0.96, 0.14, 7.5);
    }
    if (kind == 8) {
        float dOut = length(g) - 0.88;
        float dIn = length(g - vec2(0.32, 0.0)) - 0.84;
        float d = max(dOut, -dIn);
        float leadEdge = saturate(1.0 - abs(dOut + 0.06) / 0.14);
        vec3 interior = mix(saturate(col * 1.16), vec3(1.0, 1.0, 0.98), leadEdge * 0.80);
        return compose3Tier(d, e, r, q, col, interior, defaultRim, A, 0.95, 0.94, 0.32, 6.0);
    }
    if (kind == 9) {
        // Crisp Caustic Hydro-Gem / Sparkling Sea-Spray Droplet (tight jewel glow, zero black ink!)
        vec2 dq = vec2(g.x * (1.0 + max(0.0, g.y + 0.10) * 0.68), (g.y - 0.04) * (g.y > 0.0 ? 0.76 : 1.08));
        float d = length(dq) - 0.72;
        vec3 aquaBody = mix(saturate(col * 1.20), deepChroma(col) * 1.25 + vec3(0.02, 0.12, 0.34), ramp(-0.30, 0.52, g.y));
        float bounce = 1.0 - ramp(0.06, 0.42, length(g - vec2(0.12, -0.34)));
        float spec = 1.0 - ramp(0.04, 0.22, length(vec2((g.x + 0.22) * 1.25, g.y - 0.12)));
        vec3 body = mix(aquaBody, vec3(0.72, 0.98, 1.0), bounce * 0.64);
        return composeCinematic(d, e * 1.0, q, col, body, spec * 0.96, A, 0.34, 0.68, 0.98);
    }
    if (kind == 10) {
        // Sunlit Anime Sakura Petal w/ crisp cleft notch & golden backlit glow (zero cartoon black border!)
        vec2 pg = vec2(g.x, g.y * (1.0 + max(0.0, -g.x) * 0.46));
        vec2 vp = abs(pg.yx);
        float vb = 0.88;
        float dVes = ((vp.y - vb) * 0.58 > vp.x * vb) ? length(vp - vec2(0.0, vb)) : (length(vp - vec2(-0.58, 0.0)) - 1.06);
        float dNotch = length(g - vec2(0.92, 0.0)) - 0.22;
        float d = max(dVes, -dNotch);
        float tipGrad = ramp(-0.45, 0.78, g.x);
        float vein = (1.0 - ramp(0.014, 0.068, abs(g.y))) * step(abs(g.x), 0.66);
        vec3 baseCol = mix(deepChroma(col) * 1.18 + col * 0.48, saturate(col * 1.20 + vec3(0.14, 0.08, 0.10)), tipGrad);
        float hotK = max(vein * 0.68, ramp(0.36, 0.86, g.x) * 0.44);
        return composeCinematic(d, e * 1.02, q, col, baseCol, hotK, A, 0.30, 0.62, 0.98);
    }
    if (kind == 11) {
        // Refractive Glass-Crystal Facet Shard with sharp iridescent dispersion & specular glint!
        vec2 rp = abs(g);
        vec2 rb = vec2(0.46, 0.92);
        float rh = clamp(ndot2(rb - 2.0 * rp, rb) / dot(rb, rb), -1.0, 1.0);
        float d = length(rp - 0.5 * rb * vec2(1.0 - rh, 1.0 + rh)) * sign(rp.x * rb.y + rp.y * rb.x - rb.x * rb.y);
        vec3 irid = saturate(vec3(col.b * 0.8 + 0.2, col.g * 0.9 + 0.15, col.r * 0.8 + 0.25));
        vec3 fTL = mix(saturate(col * 1.15), vec3(1.0, 1.0, 1.0), 0.74);
        vec3 fTR = mix(saturate(col * 1.15), irid, 0.44);
        vec3 fBL = saturate(col * 1.14);
        vec3 fBR = deepChroma(col) * 1.25;
        vec3 facet = (g.y >= 0.0) ? ((g.x <= 0.0) ? fTL : fTR) : ((g.x <= 0.0) ? fBL : fBR);
        float ridge = max(1.0 - ramp(0.0, 0.052, abs(g.x)), 1.0 - ramp(0.0, 0.052, abs(g.y)));
        float crownGlint = 1.0 - ramp(0.04, 0.26, length(g - vec2(-0.10, 0.34)));
        return composeCinematic(d, e * 0.98, q, col, facet, max(ridge * 0.68, crownGlint * 0.90), A, 0.34, 0.70, 0.98);
    }
    if (kind == 12) {
        // Crisp Spider-Verse / Cyberpunk Chromatic-Split Neon Shockwave Arc (tight clean neon glow, zero muddy cloud!)
        float rad = length(g);
        float ang = (dot(g, g) > 1e-6) ? atan(g.y, g.x) : 0.0;
        float halfSpan = 1.14;
        float uAng = clamp(abs(ang) / halfSpan, 0.0, 1.0);
        float taper = pow(saturate(1.0 - uAng * uAng), 0.90);
        float ripple = sin(ang * 10.0) * 0.020 * taper;
        float dAng1 = max(0.0, abs(ang) - halfSpan) * max(rad, 0.35);
        float r1 = 0.85 + ripple, w1 = 0.068 * taper + 0.005;
        float d1r = abs(rad - r1) - w1;
        float d1 = (dAng1 > 0.0) ? length(vec2(max(d1r, 0.0), dAng1)) : d1r;
        float r2 = 0.67 - ripple * 0.7, w2 = 0.054 * taper + 0.004;
        float d2r = abs(rad - r2) - w2;
        float d2 = (dAng1 > 0.0) ? length(vec2(max(d2r, 0.0), dAng1)) : d2r;
        float u3 = clamp(abs(ang) / 0.86, 0.0, 1.0);
        float t3 = pow(saturate(1.0 - u3 * u3), 0.92);
        float dAng3 = max(0.0, abs(ang) - 0.86) * max(rad, 0.30);
        float d3r = abs(rad - 0.46) - (0.036 * t3 + 0.003);
        float d3 = (dAng3 > 0.0) ? length(vec2(max(d3r, 0.0), dAng3)) : d3r;
        vec3 compCol = (col.r > col.b) ? vec3(0.0, 0.95, 1.0) : vec3(1.0, 0.14, 0.58);
        float quadGuard = 1.0 - ramp(1.32, 1.84, length(q));
        float a1 = saturate(0.5 - d1 / (e * 1.02));
        float a2 = saturate(0.5 - d2 / (e * 1.02));
        float a3 = saturate(0.5 - d3 / (e * 1.02)) * 0.88;
        float h1 = exp(-sq(max(0.0, d1) / 0.13)) * 0.64 * quadGuard;
        float h2 = exp(-sq(max(0.0, d2) / 0.12)) * 0.56 * quadGuard;
        float h3 = exp(-sq(max(0.0, d3) / 0.10)) * 0.42 * quadGuard;
        vec3 glow1 = mix(deepChroma(col), saturate(col * 1.05), exp(-max(0.0, d1) * 14.0) * 0.60);
        vec3 glow2 = mix(deepChroma(compCol), saturate(compCol * 1.05), exp(-max(0.0, d2) * 14.0) * 0.60);
        vec3 rgb = glow2 * h2;
        float  aF  = h2;
        float  h13 = saturate(h1 + h3 * 0.7);
        rgb = glow1 * h13 + rgb * (1.0 - h13);
        aF  = h13 + aF * (1.0 - h13);
        vec3 c2 = mix(saturate(compCol * 1.20), vec3(1.0, 1.0, 1.0), ramp(0.0, -0.036, d2) * 0.84);
        rgb = c2 * a2 + rgb * (1.0 - a2);
        aF  = a2 + aF * (1.0 - a2);
        vec3 c3 = mix(saturate(col * 1.16), vec3(1.0, 0.99, 1.0), ramp(0.0, -0.026, d3) * 0.72);
        rgb = c3 * a3 + rgb * (1.0 - a3);
        aF  = a3 + aF * (1.0 - a3);
        vec3 c1 = mix(saturate(col * 1.22), vec3(1.0, 1.0, 1.0), ramp(0.0, -0.044, d1) * 0.94);
        rgb = c1 * a1 + rgb * (1.0 - a1);
        aF  = a1 + aF * (1.0 - a1);
        float fa = saturate(aF * A);
        return vec4(clamp(rgb * A, 0.0, fa), fa);
    }
    if (kind == 13) {
        // Razor-Crisp Doctor Strange / Arcane Sacred-Geometry Mandala Sigil!
        float rad = length(g);
        float ang = (dot(g, g) > 1e-6) ? atan(g.y, g.x) : 0.0;
        float dOuter = abs(rad - 0.86) - 0.028;
        float dInner = abs(rad - 0.44) - 0.022;
        float dStar  = min(abs(sdEqTri(g, 0.728)), abs(sdEqTri(-g, 0.728))) - 0.024;
        float s6 = 1.04719755;
        float a6 = abs(fract((ang - 0.5235988) / s6 + 0.5) - 0.5) * s6;
        vec2 p6 = rad * vec2(cos(a6), sin(a6));
        float dNode = length(p6 - vec2(0.84, 0.0)) - 0.064;
        float s12 = 0.5235988;
        float a12 = abs(fract(ang / s12 + 0.5) - 0.5) * s12;
        vec2 p12 = rad * vec2(cos(a12), sin(a12));
        float dTick = max(abs(p12.y) - 0.015, max(p12.x - 0.85, 0.74 - p12.x));
        float d = min(min(dOuter, dInner), min(min(dStar, dNode), dTick));
        vec3 accent = mix(col, vec3(0.28, 0.96, 1.0), 0.38);
        vec3 body = (dStar < dOuter || dNode < dOuter) ? saturate(accent * 1.20) : saturate(col * 1.18);
        float hotK = max(ramp(0.01, -0.038, dNode) * 0.96, ramp(0.0, -0.020, d) * 0.80);
        vec4 res = composeCinematic(d, e * 0.92, q, col, body, hotK, A, 0.19, 0.72, 0.98);
        float diskA = exp(-sq(rad / 0.80)) * 0.09 * A;
        vec3 diskCol = deepChroma(col) * 1.10;
        vec3 outRgb = res.rgb + (diskCol * diskA) * (1.0 - res.a);
        float  outA   = saturate(res.a + diskA * (1.0 - res.a));
        return vec4(clamp(outRgb, 0.0, outA), outA);
    }
    if (kind == 14) {
        // SlashArc: Razor-Sharp Tapered Anime Energy Slash / Aero-Scythe / Crashing Wave Crest (tight optical glow, ZERO pool-noodle fog!)
        float rad = length(g);
        float ang = (dot(g, g) > 1e-6) ? atan(g.y, g.x) : 0.0;
        float halfSpan = (shape.y > 0.35 && shape.y < 3.0) ? shape.y : 1.20;
        float u = ang / halfSpan;
        float tLead  = pow(saturate(1.0 - (u - 0.25) / 0.75), 1.35);
        float tTrail = pow(saturate((u + 1.0) / 1.25), 1.55);
        float taper = (u > 0.25) ? tLead : tTrail;
        float rCenter = 0.82 - 0.12 * saturate(-u);
        float halfW = 0.078 * taper + 0.003;
        float dRad = abs(rad - rCenter) - halfW;
        float dAng = max(0.0, abs(ang) - halfSpan) * max(rad, 0.35);
        float dMain = (dAng > 0.0) ? length(vec2(max(dRad, 0.0), dAng)) : dRad;
        float rWake = rCenter - halfW * 1.85 - 0.028;
        float dWakeR = abs(rad - rWake) - (0.018 * taper + 0.002);
        float dWake = (dAng > 0.0) ? length(vec2(max(dWakeR, 0.0), dAng)) : dWakeR;
        float d = min(dMain, dWake);
        float edgeHot = exp(-sq((rad - (rCenter + halfW * 0.45)) / max(0.022, halfW * 0.42))) * taper;
        float streak = 0.5 + 0.5 * sin((rad - rCenter) * 48.0 - u * 11.0);
        vec3 body = mix(saturate(col * 1.14), saturate(col * 1.28 + 0.18), streak * 0.46);
        return composeCinematic(d, e * 0.96, q, col, body, saturate(edgeHot * 0.96 + streak * 0.22 * taper), A, 0.18, 0.68, 0.98);
    }
    if (kind == 16) {
        // LensFlare: Crisp Cinematic Anamorphic Horizontal Sunburst Cross + Lens Ring (Solalion signature!)
        float rad = length(g);
        float coreSc = (shape.y > 0.08 && shape.y < 1.2) ? shape.y : 0.30;
        float qGuard = (1.0 - ramp(1.22, 1.82, abs(g.x))) * (1.0 - ramp(1.22, 1.82, abs(g.y)));
        float hCore = exp(-abs(g.y) / (0.032 * coreSc + 0.006)) * exp(-abs(g.x) * 1.32);
        float hHalo = exp(-abs(g.y) / (0.105 * coreSc + 0.018)) * exp(-abs(g.x) * 1.05);
        float vRay  = exp(-abs(g.x) / (0.042 * coreSc + 0.008)) * exp(-abs(g.y) * 2.9);
        float d1 = abs(g.x - g.y) * 0.7071, d2 = abs(g.x + g.y) * 0.7071;
        float diag = (exp(-d1 / (0.036 * coreSc + 0.007)) + exp(-d2 / (0.036 * coreSc + 0.007))) * exp(-rad * 3.3) * 0.74;
        float sunCore = exp(-sq(rad / (0.20 * coreSc + 0.032)));
        float sunMid  = exp(-sq(rad / (0.48 * coreSc + 0.068)));
        float lensRing = exp(-sq((rad - (0.68 * coreSc + 0.16)) / 0.034)) * 0.36;
        float coreI = saturate(sunCore * 1.15 + hCore * 0.94 + vRay * 0.68 + diag * 0.58) * qGuard;
        float midI  = saturate(sunMid * 0.90 + hCore * 0.76 + hHalo * 0.48 + vRay * 0.54 + diag * 0.48 + lensRing) * qGuard;
        float haloI = saturate(exp(-sq(rad / (0.82 * coreSc + 0.18))) * 0.54 + hHalo * 0.54 + lensRing * 0.65) * qGuard;
        return composeVolumetricLight(coreI, midI, haloI, col, A);
    }
    // kind == 18: ShockWave (Crisp Volumetric 3D-Tilted Mach Cone / Floor Caustic Water Ripple / Corona / Cyber Ring)
    float asp = (shape.y > 0.15 && shape.y <= 1.05) ? shape.y : 1.0;
    vec2 hs = vec2(g.x, g.y / asp);
    float radS = length(hs);
    float angS = (dot(hs, hs) > 1e-6) ? atan(hs.y, hs.x) : 0.0;
    float shimS = 0.86 + 0.14 * sin(angS * 6.0 + shape.w * 5.0);
    float qGuardS = 1.0 - ramp(1.30, 1.84, length(q));
    float wake = step(radS, 0.84) * exp(-(0.82 - radS) * 7.5) * ramp(0.36, 0.64, radS) * 0.50 * shimS;
    float crestCore = exp(-sq((radS - 0.82) / 0.025)) * shimS;
    float crestMid  = exp(-sq((radS - 0.82) / 0.056)) * shimS;
    float outerHalo = exp(-sq(max(0.0, radS - 0.82) / 0.12)) * step(0.80, radS) * 0.52 + wake * 0.68;
    return composeVolumetricLight(crestCore * 0.96 * qGuardS, saturate(crestMid * 0.92 + wake * 0.54) * qGuardS, saturate(outerHalo + crestMid * 0.50) * qGuardS, col, A);
}
void main() { light = shade(); }`;

const stride = 12; // floats in a SparkGpu
let canvas, gl, view, buffer;

// Where the graphics card is slow or missing the lights are drawn smaller and less often, so that the pet and the page
// stay smooth. `cost` is how long the last pictures took, in milliseconds.
let detail = 1, cost = 0, drawn = 0;

function open() {
  canvas = new OffscreenCanvas(64, 64);
  gl = canvas.getContext('webgl2', { premultipliedAlpha: true, antialias: false });
  if (!gl) return;
  const program = gl.createProgram();
  for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, source);
    gl.compileShader(shader);
    gl.attachShader(program, shader);
  }
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) {
    console.error('MyCursorPet: không dựng được hiệu ứng năng lực. ' + gl.getAttachedShaders(program).map(s => gl.getShaderInfoLog(s)).join('\n'));
    gl = null;
    return;
  }
  gl.useProgram(program);
  view = gl.getUniformLocation(program, 'view');
  buffer = gl.createBuffer();
  gl.bindBuffer(gl.ARRAY_BUFFER, buffer);
  for (let i = 0; i < 3; i++) {
    gl.enableVertexAttribArray(i);
    gl.vertexAttribPointer(i, 4, gl.FLOAT, false, stride * 4, i * 16);
    gl.vertexAttribDivisor(i, 1);
  }
  gl.enable(gl.BLEND);
  gl.blendFunc(gl.ONE, gl.ONE_MINUS_SRC_ALPHA);
  canvas.addEventListener('webglcontextlost', () => { canvas = null; });
}

// Returns the picture and its place, or null when there is nothing to show. All in device pixels of the viewport.
function drawSparks(sparks, width, height) {
  if (!canvas) open();
  if (!gl) return null; // no WebGL 2: the pet goes without its lights
  let left = Infinity, top = Infinity, right = -Infinity, bottom = -Infinity;
  for (let i = 0; i < sparks.length; i += stride) {
    const kind = Math.round(sparks[i + 10]), segment = kind === 0 || kind === 7 || kind === 15 || kind === 17;
    const r = segment ? Math.max(sparks[i + 8], sparks[i + 9]) : sparks[i + 8];
    const pad = kind === 0 || kind === 7 ? r * 4.5 + 6 : segment ? r * 4 + 8 : r * 2.05 + 7;
    left = Math.min(left, sparks[i] - pad, sparks[i + 2] - pad); right = Math.max(right, sparks[i] + pad, sparks[i + 2] + pad);
    top = Math.min(top, sparks[i + 1] - pad, sparks[i + 3] - pad); bottom = Math.max(bottom, sparks[i + 1] + pad, sparks[i + 3] + pad);
  }
  left = Math.max(0, Math.floor(left)); top = Math.max(0, Math.floor(top));
  right = Math.min(width, Math.ceil(right)); bottom = Math.min(height, Math.ceil(bottom));
  if (right <= left || bottom <= top) return null;
  // Whole steps of 64, so that the canvas does not change size with every frame.
  const w = Math.ceil((right - left) / 64) * 64, h = Math.ceil((bottom - top) / 64) * 64;
  if (canvas.width !== w * detail || canvas.height !== h * detail) { canvas.width = w * detail; canvas.height = h * detail; }
  gl.viewport(0, 0, w * detail, h * detail);
  gl.clearColor(0, 0, 0, 0);
  gl.clear(gl.COLOR_BUFFER_BIT);
  gl.uniform4f(view, left, top, w, h);
  gl.bufferData(gl.ARRAY_BUFFER, sparks, gl.DYNAMIC_DRAW);
  gl.drawArraysInstanced(gl.TRIANGLE_STRIP, 0, 4, sparks.length / stride);
  return { bitmap: canvas.transferToImageBitmap(), left, top, width: w, height: h };
}

self.onmessage = ({ data }) => {
  const start = performance.now(), picture = drawSparks(data.sparks, data.width, data.height);
  self.postMessage({ picture }, picture ? [picture.bitmap] : []);
  if (!gl) return; // never ready again
  gl.readPixels(0, 0, 1, 1, gl.RGBA, gl.UNSIGNED_BYTE, new Uint8Array(4)); // waits until the card has finished
  if (++drawn > 3) cost += (performance.now() - start - cost) * .2;
  if (cost > 10 && detail > .5) { detail /= 2; cost = 5; }
  if (cost < 5) self.postMessage({ ready: true });
  else setTimeout(() => self.postMessage({ ready: true }), cost * 2); // a third of the time at most
};
