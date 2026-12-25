import {
  createFallbackSkin,
  type CanvasImageLike,
  type LoadedSkin,
} from '@mycursorpet/web';

function tryLoadImage(url: string): Promise<HTMLImageElement | null> {
  return new Promise((resolve) => {
    const img = new Image();
    img.crossOrigin = 'anonymous';
    img.onload = () => resolve(img);
    img.onerror = () => resolve(null);
    img.src = url;
  });
}

/** Draw a crisp vector sticker prop fallback if PNG prop isn't on disk yet */
export function makeProceduralPropCanvas(kind: 'carrot' | 'yarn'): HTMLCanvasElement {
  const c = document.createElement('canvas');
  c.width = 128;
  c.height = 128;
  const ctx = c.getContext('2d');
  if (!ctx) return c;

  ctx.save();
  ctx.translate(64, 64);

  if (kind === 'carrot') {
    ctx.rotate(-0.45);
    ctx.lineJoin = 'round';
    ctx.lineCap = 'round';
    ctx.fillStyle = '#FFFFFF';
    ctx.strokeStyle = '#FFFFFF';
    ctx.lineWidth = 11;
    ctx.beginPath();
    ctx.moveTo(0, 44);
    ctx.quadraticCurveTo(-24, -10, -18, -26);
    ctx.quadraticCurveTo(0, -34, 18, -26);
    ctx.quadraticCurveTo(24, -10, 0, 44);
    ctx.closePath();
    ctx.stroke();
    ctx.fill();

    ctx.fillStyle = '#22C55E';
    ctx.strokeStyle = '#2A303C';
    ctx.lineWidth = 3.5;
    for (const ang of [-0.45, 0, 0.45]) {
      ctx.save();
      ctx.translate(0, -26);
      ctx.rotate(ang);
      ctx.beginPath();
      ctx.ellipse(0, -14, 6, 14, 0, 0, Math.PI * 2);
      ctx.fill();
      ctx.stroke();
      ctx.restore();
    }

    const grad = ctx.createLinearGradient(-18, -24, 18, 42);
    grad.addColorStop(0, '#FB923C');
    grad.addColorStop(1, '#EA580C');
    ctx.fillStyle = grad;
    ctx.strokeStyle = '#2A303C';
    ctx.lineWidth = 3.5;
    ctx.beginPath();
    ctx.moveTo(0, 44);
    ctx.quadraticCurveTo(-24, -10, -18, -26);
    ctx.quadraticCurveTo(0, -34, 18, -26);
    ctx.quadraticCurveTo(24, -10, 0, 44);
    ctx.closePath();
    ctx.fill();
    ctx.stroke();

    ctx.strokeStyle = 'rgba(124, 45, 18, 0.45)';
    ctx.lineWidth = 2.5;
    ctx.beginPath();
    ctx.moveTo(-10, -8);
    ctx.lineTo(4, -5);
    ctx.moveTo(-6, 8);
    ctx.lineTo(8, 10);
    ctx.moveTo(-3, 22);
    ctx.lineTo(4, 23);
    ctx.stroke();
  } else {
    ctx.strokeStyle = '#FFFFFF';
    ctx.lineWidth = 10;
    ctx.beginPath();
    ctx.arc(0, 0, 34, 0, Math.PI * 2);
    ctx.stroke();

    ctx.strokeStyle = '#0D9488';
    ctx.lineWidth = 5;
    ctx.lineCap = 'round';
    ctx.beginPath();
    ctx.moveTo(24, 24);
    ctx.bezierCurveTo(38, 34, 44, 18, 54, 28);
    ctx.stroke();

    const grad = ctx.createRadialGradient(-12, -12, 6, 0, 0, 36);
    grad.addColorStop(0, '#5EEAD4');
    grad.addColorStop(0.65, '#14B8A6');
    grad.addColorStop(1, '#0F766E');
    ctx.fillStyle = grad;
    ctx.strokeStyle = '#2A303C';
    ctx.lineWidth = 3.5;
    ctx.beginPath();
    ctx.arc(0, 0, 34, 0, Math.PI * 2);
    ctx.fill();
    ctx.stroke();

    ctx.strokeStyle = 'rgba(255,255,255,0.45)';
    ctx.lineWidth = 2.6;
    for (let i = -2; i <= 2; i++) {
      ctx.beginPath();
      ctx.arc(i * 6, 0, 30, -1.1, 1.1);
      ctx.stroke();
    }
  }
  ctx.restore();
  return c;
}

/**
 * Create a clean fallback LoadedSkin using @mycursorpet/web's calibrated 20-bone default rig,
 * enriched with any Phase 0 processed sprites & sounds already present under /skins/<id>/.
 */
export async function buildEnrichedFallbackSkin(skinId: string): Promise<LoadedSkin> {
  const skin = createFallbackSkin(skinId);
  const isSnowball = !skinId.includes('cat');
  const baseUrl = `/skins/${skin.id}`;

  if (isSnowball) {
    const [masterImg, carrotImg] = await Promise.all([
      tryLoadImage(`${baseUrl}/processed/master_idle.png`),
      tryLoadImage(`${baseUrl}/processed/carrot_prop.png`),
    ]);

    if (masterImg) {
      skin.avatarUrl = `${baseUrl}/processed/master_idle.png`;
    }
    skin.propImage = (carrotImg as CanvasImageLike | null) ?? makeProceduralPropCanvas('carrot');
    skin.manifest.actionLabels.loading = { vi: 'Đang tải (Tạ hồng)', en: 'Loading (Dumbbell)' };
    skin.manifest.actionLabels.drag_toy = { vi: 'Kéo cà rốt', en: 'Drag carrot' };
    skin.manifest.speechLines = {
      vi: ['FLUFFY!', 'GRRR!', 'CÀ RỐT!', 'ĐẠI CA THỎ!'],
      en: ['FLUFFY!', 'GRRR!', 'CARROT!', 'BUNNY BOSS!'],
    };
    skin.soundUrls = {
      voice: `${baseUrl}/sounds/voice_fluffy.wav`,
      left_paw: `${baseUrl}/sounds/paw_tap.wav`,
      right_paw: `${baseUrl}/sounds/paw_tap.wav`,
      both_paws: `${baseUrl}/sounds/voice_rage.wav`,
      purr_turn: `${baseUrl}/sounds/hop.wav`,
      spin_fall: `${baseUrl}/sounds/spin_dizzy.wav`,
      roll: `${baseUrl}/sounds/hop.wav`,
      sleep: `${baseUrl}/sounds/sleep_zzz.wav`,
      wake_up: `${baseUrl}/sounds/hop.wav`,
      drag_toy: `${baseUrl}/sounds/carrot_crunch.wav`,
      loading: `${baseUrl}/sounds/dumbbell_clink.wav`,
      step: `${baseUrl}/sounds/hop.wav`,
    };
  } else {
    skin.propImage = makeProceduralPropCanvas('yarn');
  }

  return skin;
}
