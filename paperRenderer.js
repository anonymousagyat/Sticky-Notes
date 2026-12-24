// Procedural physical paper, fibre texture, lighting, and curved-fold renderer
(function () {
  const PALETTES = {
    yellow: {
      base: [248, 227, 108],
      highlight: [255, 243, 158],
      shadow: [224, 198, 72],
      underside: [214, 188, 66],
      ink: '#26231e',
    },
    pink: {
      base: [246, 196, 210],
      highlight: [254, 220, 230],
      shadow: [222, 166, 182],
      underside: [210, 154, 170],
      ink: '#2b2024',
    },
    blue: {
      base: [194, 222, 242],
      highlight: [220, 238, 252],
      shadow: [164, 196, 220],
      underside: [152, 184, 208],
      ink: '#1e272e',
    },
    mint: {
      base: [198, 232, 204],
      highlight: [222, 246, 226],
      shadow: [168, 206, 175],
      underside: [156, 194, 163],
      ink: '#1e2a21',
    },
    lavender: {
      base: [220, 206, 240],
      highlight: [236, 226, 250],
      shadow: [192, 176, 216],
      underside: [180, 164, 204],
      ink: '#25202d',
    },
    peach: {
      base: [248, 210, 178],
      highlight: [255, 228, 204],
      shadow: [224, 182, 148],
      underside: [212, 170, 136],
      ink: '#2d231c',
    },
  };

  // Deterministic PRNG so paper fibres & edge imperfections stay consistent per note
  function mulberry32(seed) {
    let a = seed >>> 0;
    return function () {
      a |= 0;
      a = (a + 0x6d2b79f5) | 0;
      let t = Math.imul(a ^ (a >>> 15), 1 | a);
      t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t;
      return ((t ^ (t >>> 14)) >>> 0) / 4294967296;
    };
  }

  function rgb(arr, alpha = 1) {
    return `rgba(${arr[0]}, ${arr[1]}, ${arr[2]}, ${alpha})`;
  }

  // Build cached tileable microscopic paper-grain + fibre pattern
  let cachedGrainCanvas = null;
  function getGrainPattern(ctx) {
    if (!cachedGrainCanvas) {
      const size = 180;
      const c = document.createElement('canvas');
      c.width = size;
      c.height = size;
      const g = c.getContext('2d');
      const img = g.createImageData(size, size);
      const data = img.data;
      const rand = mulberry32(1337);

      // Fine matte grain
      for (let i = 0; i < data.length; i += 4) {
        const v = (rand() - 0.5) * 34;
        data[i] = v > 0 ? 255 : 40;
        data[i + 1] = v > 0 ? 250 : 35;
        data[i + 2] = v > 0 ? 235 : 25;
        data[i + 3] = Math.abs(v) * 1.1;
      }
      g.putImageData(img, 0, 0);

      // Delicate microscopic paper fibres
      for (let i = 0; i < 240; i++) {
        const x = rand() * size;
        const y = rand() * size;
        const len = 3 + rand() * 8;
        const angle = rand() * Math.PI * 2;
        const cx = x + Math.cos(angle + 0.5) * (len * 0.5);
        const cy = y + Math.sin(angle + 0.5) * (len * 0.5);
        const ex = x + Math.cos(angle) * len;
        const ey = y + Math.sin(angle) * len;

        g.beginPath();
        g.moveTo(x, y);
        g.quadraticCurveTo(cx, cy, ex, ey);
        g.strokeStyle = rand() > 0.45 ? 'rgba(90, 75, 50, 0.055)' : 'rgba(255, 255, 255, 0.08)';
        g.lineWidth = 0.5 + rand() * 0.5;
        g.stroke();
      }
      cachedGrainCanvas = c;
    }
    return ctx.createPattern(cachedGrainCanvas, 'repeat');
  }

  // Build organic paper silhouette with subtle edge imperfections & curved peel
  function buildPaperPath(x, y, w, h, peel, rand) {
    const p = new Path2D();
    const steps = 14;
    const jitter = () => (rand() - 0.5) * 0.9;

    p.moveTo(x, y);
    // Top edge
    for (let i = 1; i <= steps; i++) {
      p.lineTo(x + (w * i) / steps, y + jitter());
    }
    // Right edge down to peel start
    const rightEnd = h - peel;
    for (let i = 1; i <= steps; i++) {
      p.lineTo(x + w + jitter(), y + (rightEnd * i) / steps);
    }
    // Curved peeled corner
    p.quadraticCurveTo(
      x + w - peel * 0.18,
      y + h - peel * 0.18,
      x + w - peel,
      y + h
    );
    // Bottom edge
    for (let i = steps - 1; i >= 0; i--) {
      p.lineTo(x + ((w - peel) * i) / steps, y + h + jitter());
    }
    // Left edge
    for (let i = steps - 1; i >= 0; i--) {
      p.lineTo(x + jitter(), y + (h * i) / steps);
    }
    p.closePath();
    return p;
  }

  window.renderStickyPaper = function (canvas, colorKey, seed = 42) {
    const palette = PALETTES[colorKey] || PALETTES.yellow;
    const dpr = window.devicePixelRatio || 1;
    const width = canvas.clientWidth;
    const height = canvas.clientHeight;
    if (!width || !height) return palette.ink;

    canvas.width = Math.round(width * dpr);
    canvas.height = Math.round(height * dpr);
    const ctx = canvas.getContext('2d');
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    ctx.clearRect(0, 0, width, height);

    const padX = 16;
    const padTop = 14;
    const padBottom = 22;
    const x = padX;
    const y = padTop;
    const w = width - padX * 2;
    const h = height - padTop - padBottom;
    const peel = Math.min(28, Math.max(20, Math.round(Math.min(w, h) * 0.095)));

    const rand = mulberry32(seed);
    const paperPath = buildPaperPath(x, y, w, h, peel, rand);

    // 1. Soft contact shadow & ambient occlusion underneath the paper
    ctx.save();
    ctx.shadowColor = 'rgba(0, 0, 0, 0.24)';
    ctx.shadowBlur = 14;
    ctx.shadowOffsetX = 2;
    ctx.shadowOffsetY = 6;
    ctx.fillStyle = rgb(palette.base);
    ctx.fill(paperPath);
    ctx.restore();

    // Tighter contact shadow near the paper edges
    ctx.save();
    ctx.shadowColor = 'rgba(0, 0, 0, 0.16)';
    ctx.shadowBlur = 4;
    ctx.shadowOffsetX = 0;
    ctx.shadowOffsetY = 1.5;
    ctx.fillStyle = rgb(palette.base);
    ctx.fill(paperPath);
    ctx.restore();

    // 2. Clip to organic paper silhouette & render layered material
    ctx.save();
    ctx.clip(paperPath);

    // Base matte paper colour
    ctx.fillStyle = rgb(palette.base);
    ctx.fillRect(x - 2, y - 2, w + 4, h + 4);

    // Soft directional indoor lighting (top-left warm light, gentle falloff)
    const lightGrad = ctx.createLinearGradient(x, y, x + w, y + h);
    lightGrad.addColorStop(0, rgb(palette.highlight, 0.42));
    lightGrad.addColorStop(0.45, rgb(palette.base, 0));
    lightGrad.addColorStop(1, rgb(palette.shadow, 0.35));
    ctx.fillStyle = lightGrad;
    ctx.fillRect(x - 2, y - 2, w + 4, h + 4);

    // Subtle procedural tonal variations (natural paper density patches)
    for (let i = 0; i < 6; i++) {
      const px = x + rand() * w;
      const py = y + rand() * h;
      const pr = 45 + rand() * 85;
      const patch = ctx.createRadialGradient(px, py, 0, px, py, pr);
      const isLight = rand() > 0.5;
      patch.addColorStop(0, isLight ? rgb(palette.highlight, 0.14) : rgb(palette.shadow, 0.12));
      patch.addColorStop(1, 'rgba(0,0,0,0)');
      ctx.fillStyle = patch;
      ctx.fillRect(x, y, w, h);
    }

    // Fine fibrous grain & microscopic fibres
    const grain = getGrainPattern(ctx);
    if (grain) {
      ctx.fillStyle = grain;
      ctx.fillRect(x - 2, y - 2, w + 4, h + 4);
    }

    // Subtle adhesive strip sheen at the top ~28px
    const stripGrad = ctx.createLinearGradient(x, y, x, y + 30);
    stripGrad.addColorStop(0, 'rgba(0, 0, 0, 0.025)');
    stripGrad.addColorStop(0.85, 'rgba(0, 0, 0, 0.015)');
    stripGrad.addColorStop(1, 'rgba(0, 0, 0, 0)');
    ctx.fillStyle = stripGrad;
    ctx.fillRect(x, y, w, 30);

    // Subtle paper edge thickness & ambient occlusion
    ctx.strokeStyle = 'rgba(0, 0, 0, 0.09)';
    ctx.lineWidth = 1.2;
    ctx.stroke(paperPath);

    ctx.restore();

    // 3. Realistic curved folded corner (bottom-right)
    // Soft shadow cast onto the paper/desktop beneath the lifted curl
    ctx.save();
    ctx.beginPath();
    ctx.moveTo(x + w, y + h - peel);
    ctx.quadraticCurveTo(x + w - peel * 0.25, y + h - peel * 0.25, x + w - peel, y + h);
    ctx.lineTo(x + w - peel * 0.85, y + h + 3);
    ctx.quadraticCurveTo(x + w - peel * 0.15, y + h - peel * 0.1, x + w + 2, y + h - peel * 0.85);
    ctx.closePath();
    ctx.fillStyle = 'rgba(0, 0, 0, 0.14)';
    ctx.filter = 'blur(3px)';
    ctx.fill();
    ctx.restore();

    // Curved folded flap showing darker paper underside + bend highlight
    ctx.save();
    const foldPath = new Path2D();
    foldPath.moveTo(x + w, y + h - peel);
    foldPath.quadraticCurveTo(
      x + w - peel * 0.22,
      y + h - peel * 0.22,
      x + w - peel,
      y + h
    );
    foldPath.quadraticCurveTo(
      x + w - peel * 0.65,
      y + h - peel * 0.55,
      x + w - peel * 0.72,
      y + h - peel * 0.72
    );
    foldPath.quadraticCurveTo(
      x + w - peel * 0.45,
      y + h - peel * 0.68,
      x + w,
      y + h - peel
    );
    foldPath.closePath();

    const foldGrad = ctx.createLinearGradient(
      x + w - peel,
      y + h - peel,
      x + w,
      y + h
    );
    foldGrad.addColorStop(0, rgb(palette.underside));
    foldGrad.addColorStop(0.55, rgb(palette.highlight, 0.85));
    foldGrad.addColorStop(1, rgb(palette.shadow));
    ctx.fillStyle = foldGrad;
    ctx.fill(foldPath);

    ctx.strokeStyle = 'rgba(0, 0, 0, 0.1)';
    ctx.lineWidth = 0.7;
    ctx.stroke(foldPath);
    ctx.restore();

    return palette.ink;
  };
})();
