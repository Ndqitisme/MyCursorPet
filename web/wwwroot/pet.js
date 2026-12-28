// <script src="/pet/pet.js" data-pet="paw-orange" data-scale="1" async></script>
(() => {
  const script = document.currentScript;
  const pet = script.dataset.pet || 'paw-orange';
  const scale = Number(script.dataset.scale || 1);

  if (script.dataset.motion !== 'always' && matchMedia('(prefers-reduced-motion: reduce)').matches) {
    console.info('MyCursorPet: thiết bị tắt hiệu ứng chuyển động, thú cưng không hiển thị. Thêm data-motion="always" để luôn hiển thị.');
    return;
  }
  if (!(scale >= .4 && scale <= 2)) {
    console.error(`MyCursorPet: data-scale="${script.dataset.scale}" không hợp lệ. Nhập số từ 0.4 đến 2.`);
    return;
  }

  const canvas = document.createElement('canvas');
  canvas.setAttribute('aria-hidden', 'true');
  canvas.style.cssText = 'position:fixed;left:0;top:0;margin:0;pointer-events:none;z-index:2147483647';
  const view = canvas.getContext('bitmaprenderer');

  // Until the first pointer event the pet waits in the bottom right corner.
  let x = document.documentElement.clientWidth - 96 * scale, y = innerHeight - 40 * scale, press = 0, scroll = 0, grab = false, anchor = null;
  let rest = 0, busy = false, last = 0;
  const minGap = [12, 30, 60]; // ms between frames: moving, calm, asleep
  const listen = (type, f) => addEventListener(type, e => { f(e); rest = 0; }, { passive: true, capture: true });

  listen('pointermove', e => {
    x = e.clientX; y = e.clientY;
    grab = anchor !== null && Math.abs(x - anchor.x) + Math.abs(y - anchor.y) > 9;
  });
  listen('pointerdown', e => {
    x = e.clientX; y = e.clientY;
    if (e.button === 0) { press |= 1; anchor = { x, y }; }
    if (e.button === 2) press |= 2;
  });
  const release = () => { anchor = null; grab = false; };
  listen('pointerup', release);
  listen('pointercancel', release);
  listen('dragend', release);
  // One wheel notch is 100 px or 3 lines here and 120 in the core, with the opposite sign.
  listen('wheel', e => { scroll -= e.deltaY * (e.deltaMode ? 40 : 1.2); });

  function tick(now) {
    requestAnimationFrame(tick);
    if (busy || now - last < minGap[rest]) return;
    const dpr = devicePixelRatio;
    busy = true;
    worker.postMessage({
      time: now / 1000, dt: (now - last) / 1000, x: x * dpr, y: y * dpr,
      width: innerWidth * dpr, height: innerHeight * dpr, scale, dpr, press, scroll, grab,
    });
    last = now; press = scroll = 0;
  }

  function fail(message) {
    canvas.remove();
    worker.terminate();
    console.error('MyCursorPet: ' + message);
  }

  const worker = new Worker(new URL('worker.js?pet=' + encodeURIComponent(pet), script.src), { type: 'module' });
  worker.onerror = e => fail(e.message || 'không tải được worker.js. Kiểm tra thư mục pet đã được chép đủ lên máy chủ.');
  worker.onmessage = ({ data }) => {
    if (data.error) return fail(data.error);
    if (data.ready) {
      document.documentElement.append(canvas);
      requestAnimationFrame(tick);
      return;
    }
    busy = false;
    rest = data.rest;
    const size = data.side / devicePixelRatio + 'px';
    if (canvas.style.width !== size) canvas.style.width = canvas.style.height = size;
    canvas.style.transform = `translate(${data.left / devicePixelRatio}px,${data.top / devicePixelRatio}px)`;
    view.transferFromImageBitmap(data.bitmap);
  };
})();
