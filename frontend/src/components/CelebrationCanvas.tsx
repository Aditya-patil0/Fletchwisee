import { useEffect, useRef } from 'react';

interface CelebrationCanvasProps {
  active: boolean;
}

interface Particle {
  x: number;
  y: number;
  vx: number;
  vy: number;
  size: number;
  rotation: number;
  vRot: number;
  color: string;
  shape: 'circle' | 'ribbon' | 'star';
  alpha: number;
  life: number;
  maxLife: number;
  gravity: number;
  drag: number;
}

const CELEBRATION_COLORS = [
  '#8B6BFF',
  '#A78BFA',
  '#60A5FA',
  '#3B82F6',
  '#34D399',
  '#FBBF24',
  '#F97316',
  '#E879F9',
];

/** Confetti drawn behind the final onboarding step. Does nothing if the user prefers reduced motion. */
export function CelebrationCanvas({ active }: CelebrationCanvasProps) {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas || !active) return;

    const prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
    if (prefersReducedMotion) return;

    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    let animId = 0;
    let width = 0;
    let height = 0;
    const particles: Particle[] = [];

    const resize = () => {
      const parent = canvas.parentElement;
      if (!parent) return;
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      width = parent.clientWidth;
      height = parent.clientHeight;
      canvas.width = Math.floor(width * dpr);
      canvas.height = Math.floor(height * dpr);
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
    };

    resize();
    window.addEventListener('resize', resize);

    const spawnBurst = (originX: number, originY: number, count: number, spreadSpeed = 6.5) => {
      for (let i = 0; i < count; i++) {
        const angle = (Math.PI * 2 * i) / count + (Math.random() - 0.5) * 0.45;
        const speed = 2.2 + Math.random() * spreadSpeed;
        const shapeRoll = Math.random();
        const shape: Particle['shape'] =
          shapeRoll < 0.48 ? 'circle' : shapeRoll < 0.84 ? 'ribbon' : 'star';

        particles.push({
          x: originX,
          y: originY,
          vx: Math.cos(angle) * speed,
          vy: Math.sin(angle) * speed - (1.2 + Math.random() * 2.2),
          size: shape === 'circle' ? 2.5 + Math.random() * 3.5 : 4.5 + Math.random() * 4.5,
          rotation: Math.random() * Math.PI * 2,
          vRot: (Math.random() - 0.5) * 0.16,
          color: CELEBRATION_COLORS[Math.floor(Math.random() * CELEBRATION_COLORS.length)],
          shape,
          alpha: 0.95,
          life: 0,
          maxLife: 95 + Math.random() * 75,
          gravity: 0.045 + Math.random() * 0.03,
          drag: 0.985,
        });
      }
    };

    const spawnAmbientSparkle = () => {
      const side = Math.random() < 0.5 ? 0.14 + Math.random() * 0.18 : 0.68 + Math.random() * 0.2;
      particles.push({
        x: width * side,
        y: height * (0.18 + Math.random() * 0.65),
        vx: (Math.random() - 0.5) * 0.55,
        vy: -0.35 - Math.random() * 0.65,
        size: 2.2 + Math.random() * 3.2,
        rotation: Math.random() * Math.PI * 2,
        vRot: (Math.random() - 0.5) * 0.06,
        color: CELEBRATION_COLORS[Math.floor(Math.random() * CELEBRATION_COLORS.length)],
        shape: Math.random() < 0.7 ? 'circle' : 'ribbon',
        alpha: 0.8,
        life: 0,
        maxLife: 120 + Math.random() * 70,
        gravity: 0.004,
        drag: 0.995,
      });
    };

    // Initial celebratory double-burst right around the card center-top
    spawnBurst(width * 0.5, height * 0.36, 42, 7.2);
    const secondBurstTimer = window.setTimeout(() => {
      spawnBurst(width * 0.28, height * 0.3, 22, 5.4);
      spawnBurst(width * 0.72, height * 0.3, 22, 5.4);
    }, 340);

    // Ongoing celebratory bursts while on All Set screen (until Open my dashboard is clicked)
    let burstCounter = 0;
    const burstInterval = window.setInterval(() => {
      burstCounter += 1;
      const positions = [
        [0.24, 0.28],
        [0.76, 0.28],
        [0.5, 0.2],
        [0.2, 0.58],
        [0.8, 0.56],
      ];
      const [px, py] = positions[burstCounter % positions.length];
      spawnBurst(width * px, height * py, 20, 5.2);
    }, 2100);

    let frame = 0;
    const render = () => {
      frame += 1;
      ctx.clearRect(0, 0, width, height);

      if (frame % 16 === 0 && particles.length < 180) {
        spawnAmbientSparkle();
      }

      for (let i = particles.length - 1; i >= 0; i--) {
        const p = particles[i];
        p.life += 1;
        if (p.life >= p.maxLife) {
          particles.splice(i, 1);
          continue;
        }

        p.vx *= p.drag;
        p.vy = p.vy * p.drag + p.gravity;
        p.x += p.vx;
        p.y += p.vy;
        p.rotation += p.vRot;

        const progress = p.life / p.maxLife;
        const fadeIn = Math.min(1, p.life / 8);
        const fadeOut = progress > 0.65 ? Math.max(0, 1 - (progress - 0.65) / 0.35) : 1;
        const opacity = p.alpha * fadeIn * fadeOut;

        ctx.save();
        ctx.globalAlpha = opacity;
        ctx.translate(p.x, p.y);
        ctx.rotate(p.rotation);
        ctx.fillStyle = p.color;

        if (p.shape === 'circle') {
          ctx.beginPath();
          ctx.arc(0, 0, p.size, 0, Math.PI * 2);
          ctx.fill();
        } else if (p.shape === 'ribbon') {
          ctx.fillRect(-p.size * 0.7, -p.size * 0.34, p.size * 1.4, p.size * 0.68);
        } else {
          // 4-point celebration sparkle
          const r = p.size;
          const inner = r * 0.32;
          ctx.beginPath();
          for (let k = 0; k < 8; k++) {
            const rad = k % 2 === 0 ? r : inner;
            const a = (Math.PI * k) / 4;
            const sx = Math.cos(a) * rad;
            const sy = Math.sin(a) * rad;
            if (k === 0) ctx.moveTo(sx, sy);
            else ctx.lineTo(sx, sy);
          }
          ctx.closePath();
          ctx.fill();
        }

        ctx.restore();
      }

      animId = window.requestAnimationFrame(render);
    };

    animId = window.requestAnimationFrame(render);

    return () => {
      window.cancelAnimationFrame(animId);
      window.clearTimeout(secondBurstTimer);
      window.clearInterval(burstInterval);
      window.removeEventListener('resize', resize);
    };
  }, [active]);

  if (!active) return null;

  return (
    <canvas
      ref={canvasRef}
      aria-hidden="true"
      className="pointer-events-none absolute inset-0 z-20 h-full w-full"
    />
  );
}
