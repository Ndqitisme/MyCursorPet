import {
  AtlasRenderer,
  CANONICAL_DIRECTION_MAP,
  Rig25DRenderer,
  SKIN_STATES,
  STATE_DEFS,
  type Direction8,
  type ExpressionId,
  type LanguageCode,
  type LoadedSkin,
  type SkinState,
} from '@mycursorpet/web';

export interface PoseDrawOptions {
  skin: LoadedSkin;
  state: SkinState;
  direction: Direction8;
  /** Zero-based frame index */
  frameIndex: number;
  /** Total logical frame count */
  frameCount: number;
  /** Render display size in logical CSS px */
  displaySize: number;
  /** Logical canvas width & height */
  canvasWidth: number;
  canvasHeight: number;
  /** Ground anchor Y inside logical canvas (defaults to 84% height) */
  anchorY?: number;
  timeMs?: number;
  /** Optional continuous normalized phase [0, 1) (overrides frameIndex on AtlasRenderer when set) */
  phase?: number;
  /** Optional continuous roll angle in degrees for smooth roll scrub previews */
  rollAngleDeg?: number;
  /** Optional monotonic clock ms to enable zero-RAM transition crossfade on live stage previews */
  crossfadeNowMs?: number;
  showShadow?: boolean;
  showBones?: boolean;
  bonesOnly?: boolean;
  showBaseline?: boolean;
  showEffects?: boolean;
  showSpeechBubble?: boolean;
  language?: LanguageCode;
  speechText?: string;
  /** Optional turntable horizontal foreshortening squeeze (default 1) */
  turnScaleX?: number;
  /** Optional turntable inertial banking tilt in degrees (default 0) */
  turnTiltDeg?: number;
}

export class PetStageRenderer {
  private rigRenderer = new Rig25DRenderer();
  private atlasRenderer = new AtlasRenderer();
  private currentSkinId: string | null = null;
  private currentSkinRef: LoadedSkin | null = null;

  syncSkin(skin: LoadedSkin): void {
    if (this.currentSkinRef !== skin || this.currentSkinId !== skin.id) {
      this.currentSkinRef = skin;
      this.currentSkinId = skin.id;
      this.rigRenderer.setSkin(skin);
      this.atlasRenderer.setSkin(skin);
    }
  }

  updateSprings(dtMs: number, vx: number, vy: number): void {
    this.rigRenderer.updateSprings(dtMs, vx, vy);
  }

  getFrameCount(skin: LoadedSkin, state: SkinState, direction: Direction8): number {
    this.syncSkin(skin);
    const atlas = skin.atlas;
    if (atlas?.frames?.[state]) {
      const resolved = this.atlasRenderer.resolveFrame(state, direction, 0);
      if (resolved && resolved.frameCount > 0) {
        return resolved.frameCount;
      }
    }
    return Math.max(1, skin.manifest.animations[state]?.frameCount ?? 16);
  }

  /** Frames per second as played live: a rig state lasts its own duration, whatever its frame count. */
  getPlaybackFps(skin: LoadedSkin, state: SkinState, direction: Direction8): number {
    const rigMs = skin.rig?.animations?.[state]?.durationMs;
    if (rigMs && this.getEffectiveMode(skin, state, direction) === 'rig') {
      return (this.getFrameCount(skin, state, direction) * 1000) / rigMs;
    }
    return skin.manifest.animations[state]?.fps ?? 24;
  }

  getEffectiveMode(skin: LoadedSkin, state: SkinState, direction: Direction8): 'rig' | 'sheet' {
    this.syncSkin(skin);
    const spec = skin.manifest.animations[state];
    if (spec?.mode === 'sheet' && skin.atlasImage && skin.atlas) {
      const resolved = this.atlasRenderer.resolveFrame(state, direction, 0);
      if (resolved) return 'sheet';
    }
    return 'rig';
  }

  /**
   * Render a crisp single-pose frame into a HiDPI 2D canvas context.
   * Uses AtlasRenderer when animation mode="sheet" has valid atlas frames,
   * otherwise Rig25DRenderer (and always overlays 20-bone Rig skeleton when showBones=true!).
   */
  renderPose(
    ctx: CanvasRenderingContext2D,
    opts: PoseDrawOptions
  ): { expression: ExpressionId; flipX: boolean; usedMode: 'rig' | 'sheet' } {
    this.syncSkin(opts.skin);

    const { skin, state, displaySize, canvasWidth, canvasHeight } = opts;
    const direction = skin.manifest.animations[state]?.directional === false ? 'S' : opts.direction;
    const cx = canvasWidth * 0.5;
    const anchorY = opts.anchorY ?? canvasHeight * 0.85;
    const count = Math.max(1, opts.frameCount);
    const clampedIdx = ((opts.frameIndex % count) + count) % count;
    const progress = count <= 1 ? 0 : clampedIdx / (count - 1);
    const animSpec = skin.manifest.animations[state];
    const fps = this.getPlaybackFps(skin, state, direction);
    const clipElapsedMs = (clampedIdx / Math.max(1, fps)) * 1000;
    const timeMs = opts.timeMs ?? clipElapsedMs;
    // Looping roll maps frames evenly across [0, 360) without duplicating 0°/360°; continuous rollAngleDeg overrides cleanly.
    const rollAngleDeg =
      state === 'roll'
        ? opts.rollAngleDeg ?? (count <= 1 ? 0 : (clampedIdx / count) * 360)
        : undefined;
    const cm = CANONICAL_DIRECTION_MAP[direction] ?? CANONICAL_DIRECTION_MAP.S;
    const expression: ExpressionId = animSpec?.expression ?? STATE_DEFS[state].expression;

    if (opts.bonesOnly) {
      this.rigRenderer.render(ctx, {
        x: cx,
        y: anchorY,
        size: displaySize,
        state,
        direction,
        progress,
        timeMs,
        expression,
        rollAngleDeg,
        showBones: true,
        bonesOnly: true,
      });
      return {
        expression,
        flipX: cm.flipX,
        usedMode: animSpec?.mode === 'sheet' ? 'sheet' : 'rig',
      };
    }

    if (opts.showShadow !== false) {
      this.atlasRenderer.renderShadow(
        ctx,
        cx,
        anchorY,
        displaySize,
        skin.manifest.outlineTheme?.shadowRgba ?? 'rgba(15, 23, 42, 0.16)',
        state === 'sleep' || state === 'lie_down' ? 1.18 : 1
      );
    }

    let drewSheet = false;
    const hasTurnTransform =
      (opts.turnScaleX !== undefined && Math.abs(opts.turnScaleX - 1) > 0.002) ||
      (opts.turnTiltDeg !== undefined && Math.abs(opts.turnTiltDeg) > 0.05);
    if (hasTurnTransform) {
      ctx.save();
      ctx.translate(cx, anchorY);
      if (opts.turnTiltDeg) ctx.rotate((opts.turnTiltDeg * Math.PI) / 180);
      if (opts.turnScaleX !== undefined) ctx.scale(opts.turnScaleX, 1);
      ctx.translate(-cx, -anchorY);
    }

    if (animSpec?.mode === 'sheet' && skin.atlasImage && skin.atlas) {
      const continuousRollScrub = state === 'roll' && opts.rollAngleDeg !== undefined;
      drewSheet = this.atlasRenderer.render(ctx, {
        x: cx,
        y: anchorY,
        size: displaySize,
        state,
        direction,
        frameIndex: continuousRollScrub || opts.phase !== undefined ? undefined : clampedIdx,
        phase: opts.phase,
        rollAngleDeg,
        nowMs: opts.crossfadeNowMs,
        showBaseline: opts.showBaseline,
      });
    }

    if (!drewSheet) {
      this.rigRenderer.render(ctx, {
        x: cx,
        y: anchorY,
        size: displaySize,
        state,
        direction,
        progress,
        timeMs,
        expression,
        rollAngleDeg,
        showBones: opts.showBones,
        showBaseline: opts.showBaseline,
      });
    } else if (opts.showBones) {
      // Overlay real 20-joint skeleton on top of sheet frames in Mechanism Show bones mode
      this.rigRenderer.render(ctx, {
        x: cx,
        y: anchorY,
        size: displaySize,
        state,
        direction,
        progress,
        timeMs,
        expression,
        rollAngleDeg,
        showBones: true,
        bonesOnly: true,
      });
    }

    if (hasTurnTransform) {
      ctx.restore();
    }

    // Optional state particle effects (Zzz, hearts, stars, sweat, paw bursts)
    if (opts.showEffects) {
      const effect = animSpec?.effect ?? STATE_DEFS[state].effect;
      if (effect && effect !== 'none' && effect !== 'speech_bubble') {
        this.atlasRenderer.renderEffects(
          ctx,
          effect,
          cx,
          anchorY,
          displaySize,
          timeMs,
          clipElapsedMs,
          cm.flipX
        );
      }
    }

    // Optional comic speech bubble on voice state
    if (opts.showSpeechBubble && state === 'voice') {
      const lang = opts.language ?? 'vi';
      const lines =
        skin.manifest.stateSpeechLines?.voice?.[lang] ??
        skin.manifest.speechLines?.[lang] ??
        skin.manifest.speechLines?.en ??
        ['FLUFFY!'];
      const text = opts.speechText ?? lines[0] ?? 'FLUFFY!';
      this.atlasRenderer.renderSpeechBubble(
        ctx,
        cx,
        anchorY - displaySize * 0.92,
        text
      );
    }

    return {
      expression,
      flipX: cm.flipX,
      usedMode: drewSheet ? 'sheet' : 'rig',
    };
  }

  /**
   * Render the 1:1 Mechanism oval turntable ground disc with orbital compass dot
   * (matching sample1.mp4 00:38-00:48).
   */
  renderTurntableBase(
    ctx: CanvasRenderingContext2D,
    cx: number,
    cy: number,
    rx: number,
    ry: number,
    direction: Direction8,
    theme: 'light' | 'dark',
    continuousYawDeg?: number
  ): void {
    const discFill = theme === 'dark' ? '#232731' : '#E4E5EA';
    const discStroke = theme === 'dark' ? 'rgba(255, 255, 255, 0.08)' : 'rgba(24, 26, 31, 0.08)';
    const dotFill = theme === 'dark' ? '#EAB32E' : '#F5B731';
    const dotRing = theme === 'dark' ? '#14161B' : '#FFFFFF';

    ctx.save();
    // Soft radial oval turntable plate
    const grad = ctx.createRadialGradient(cx, cy - ry * 0.15, rx * 0.15, cx, cy, rx * 1.05);
    grad.addColorStop(0, theme === 'dark' ? '#2A2F3C' : '#ECEDF1');
    grad.addColorStop(1, discFill);

    ctx.fillStyle = grad;
    ctx.strokeStyle = discStroke;
    ctx.lineWidth = 1.5;
    ctx.beginPath();
    ctx.ellipse(cx, cy, rx, ry, 0, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    // Inner hairline guide ring
    ctx.strokeStyle = theme === 'dark' ? 'rgba(255,255,255,0.04)' : 'rgba(24,26,31,0.045)';
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.ellipse(cx, cy, rx * 0.68, ry * 0.68, 0, 0, Math.PI * 2);
    ctx.stroke();

    // Directional compass angle (E=0, S=PI/2, W=PI, N=-PI/2)
    const dirAngles: Record<Direction8, number> = {
      E: 0,
      SE: Math.PI * 0.25,
      S: Math.PI * 0.5,
      SW: Math.PI * 0.75,
      W: Math.PI,
      NW: -Math.PI * 0.75,
      N: -Math.PI * 0.5,
      NE: -Math.PI * 0.25,
    };
    // Continuous yawDeg (S=0°, SW=45°, W=90°, NW=135°, N=180°, NE=225°, E=270°, SE=315°)
    const ang =
      continuousYawDeg !== undefined
        ? Math.PI * 0.5 + (continuousYawDeg * Math.PI) / 180
        : (dirAngles[direction] ?? Math.PI * 0.5);
    const dotX = cx + Math.cos(ang) * (rx * 0.86);
    const dotY = cy + Math.sin(ang) * (ry * 0.86);

    // Subtle ticks around 8 directions
    ctx.fillStyle = theme === 'dark' ? 'rgba(255,255,255,0.16)' : 'rgba(24,26,31,0.16)';
    for (const a of Object.values(dirAngles)) {
      const tx = cx + Math.cos(a) * (rx * 0.86);
      const ty = cy + Math.sin(a) * (ry * 0.86);
      ctx.beginPath();
      ctx.arc(tx, ty, 2.2, 0, Math.PI * 2);
      ctx.fill();
    }

    // Active compass dot
    ctx.fillStyle = dotFill;
    ctx.strokeStyle = dotRing;
    ctx.lineWidth = 2;
    ctx.beginPath();
    ctx.arc(dotX, dotY, 6, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();
    ctx.restore();
  }

  /**
   * Export a crisp transparent PNG sprite grid for a specific animation or all 17 animations.
   */
  exportAnimationGridDataUrl(
    skin: LoadedSkin,
    state: SkinState,
    direction: Direction8,
    cellSize = 128,
    showBaseline = false
  ): string {
    const count = this.getFrameCount(skin, state, direction);
    const cols = Math.min(4, count);
    const rows = Math.ceil(count / cols);
    const canvas = document.createElement('canvas');
    canvas.width = cols * cellSize;
    canvas.height = rows * cellSize;
    const ctx = canvas.getContext('2d');
    if (!ctx) return '';

    for (let i = 0; i < count; i++) {
      const col = i % cols;
      const row = Math.floor(i / cols);
      ctx.save();
      ctx.translate(col * cellSize, row * cellSize);
      ctx.beginPath();
      ctx.rect(0, 0, cellSize, cellSize);
      ctx.clip();
      this.renderPose(ctx, {
        skin,
        state,
        direction,
        frameIndex: i,
        frameCount: count,
        displaySize: Math.round(cellSize * 0.8),
        canvasWidth: cellSize,
        canvasHeight: cellSize,
        anchorY: Math.round(cellSize * 0.87),
        showShadow: true,
        showBaseline,
      });
      ctx.restore();
    }
    return canvas.toDataURL('image/png');
  }

  /**
   * Export a crisp 2-column contact sheet PNG covering ALL 17 canonical animations (U11).
   */
  exportOverviewContactSheetDataUrl(
    skin: LoadedSkin,
    direction: Direction8,
    lang: LanguageCode,
    bgHex = '#EDEDED',
    showBaseline = false
  ): string {
    this.syncSkin(skin);
    const cols = 2;
    const rows = Math.ceil(SKIN_STATES.length / cols);
    const cellSize = 112;
    const cardW = cellSize * 4 + 32;
    const cardH = cellSize + 44;
    const pad = 24;
    const gap = 16;

    const canvas = document.createElement('canvas');
    canvas.width = pad * 2 + cols * cardW + (cols - 1) * gap;
    canvas.height = pad * 2 + 36 + rows * cardH + (rows - 1) * gap;
    const ctx = canvas.getContext('2d');
    if (!ctx) return '';

    const isDark = bgHex === '#1E1E1E' || bgHex === '#000000';
    ctx.fillStyle = isDark ? '#14161B' : '#F2F2F4';
    ctx.fillRect(0, 0, canvas.width, canvas.height);

    // Header (localized VI/EN — V2U5)
    ctx.fillStyle = isDark ? '#F2F4F8' : '#181A1F';
    ctx.font = '700 18px "Be Vietnam Pro", system-ui, sans-serif';
    const skinName = skin.manifest.name[lang] ?? skin.manifest.name.en;
    const headerSuffix = lang === 'vi' ? '17 hoạt cảnh' : '17 Animations';
    ctx.fillText(`${skinName} — ${headerSuffix} (${direction})`, pad, pad + 18);

    SKIN_STATES.forEach((state, idx) => {
      const col = idx % cols;
      const row = Math.floor(idx / cols);
      const ox = pad + col * (cardW + gap);
      const oy = pad + 36 + row * (cardH + gap);

      // Card surface
      ctx.fillStyle = isDark ? '#1E2128' : '#FFFFFF';
      ctx.strokeStyle = isDark ? 'rgba(255,255,255,0.09)' : 'rgba(24,26,31,0.09)';
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.roundRect(ox, oy, cardW, cardH, 12);
      ctx.fill();
      ctx.stroke();

      // Label
      const label = skin.manifest.actionLabels?.[state]?.[lang] ?? state;
      ctx.fillStyle = isDark ? '#F2F4F8' : '#181A1F';
      ctx.font = '600 13px "Be Vietnam Pro", system-ui, sans-serif';
      ctx.fillText(`${label} (${state})`, ox + 14, oy + 22);

      // 4 Sample frames
      const frameCount = this.getFrameCount(skin, state, direction);
      const samples = [0, 1, 2, 3].map((slot) =>
        frameCount <= 1 ? 0 : Math.round((slot / 3) * (frameCount - 1))
      );

      samples.forEach((fIdx, sIdx) => {
        const fx = ox + 12 + sIdx * (cellSize + 2);
        const fy = oy + 32;
        ctx.save();
        ctx.fillStyle = bgHex;
        ctx.beginPath();
        ctx.roundRect(fx, fy, cellSize - 4, cellSize - 4, 8);
        ctx.fill();
        ctx.clip();
        ctx.translate(fx, fy);
        this.renderPose(ctx, {
          skin,
          state,
          direction: skin.manifest.animations[state]?.directional ? direction : 'S',
          frameIndex: fIdx,
          frameCount,
          displaySize: 80,
          canvasWidth: cellSize - 4,
          canvasHeight: cellSize - 4,
          anchorY: cellSize - 18,
          showShadow: true,
          showBaseline,
          showEffects: true,
          language: lang,
        });
        ctx.restore();
      });
    });

    return canvas.toDataURL('image/png');
  }
}

/** Configure a canvas for crisp HiDPI rendering and return its 2D context */
export function prepareHiDpiCanvas(
  canvas: HTMLCanvasElement,
  cssWidth: number,
  cssHeight: number
): CanvasRenderingContext2D | null {
  const dpr = Math.min(window.devicePixelRatio || 1, 2.5);
  const targetW = Math.max(1, Math.round(cssWidth * dpr));
  const targetH = Math.max(1, Math.round(cssHeight * dpr));
  if (canvas.width !== targetW || canvas.height !== targetH) {
    canvas.width = targetW;
    canvas.height = targetH;
  }
  const ctx = canvas.getContext('2d');
  if (!ctx) return null;
  ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  ctx.clearRect(0, 0, cssWidth, cssHeight);
  return ctx;
}
