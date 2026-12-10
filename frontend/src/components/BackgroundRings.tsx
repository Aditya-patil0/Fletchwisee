
interface RingsProps {
  theme?: 'dark' | 'light';
}

export function LeftPanelRings({ theme = 'dark' }: RingsProps) {
  const isLight = theme === 'light';

  return (
    <div className="pointer-events-none absolute inset-0 overflow-hidden" aria-hidden="true">
      {/* Continuously drifting top-left violet aurora */}
      <div
        className="animate-orb-3 absolute -top-16 -left-16 h-72 w-72 rounded-full blur-3xl"
        style={{
          background: isLight
            ? 'radial-gradient(circle, rgba(132, 102, 255, 0.22) 0%, rgba(124, 92, 255, 0.08) 55%, transparent 75%)'
            : 'radial-gradient(circle, rgba(132, 102, 255, 0.34) 0%, rgba(92, 54, 186, 0.1) 55%, transparent 75%)',
        }}
      />
      <div
        className="animate-orb-sweep absolute -bottom-24 -left-12 h-64 w-64 rounded-full blur-3xl"
        style={{
          background: isLight
            ? 'radial-gradient(circle, rgba(99, 102, 241, 0.18) 0%, rgba(139, 92, 246, 0.06) 55%, transparent 76%)'
            : 'radial-gradient(circle, rgba(108, 62, 212, 0.28) 0%, rgba(64, 30, 138, 0.08) 55%, transparent 76%)',
        }}
      />

      <svg
        className="animate-ring-breathe absolute inset-0 h-full w-full"
        viewBox="0 0 420 820"
        fill="none"
        preserveAspectRatio="xMinYMin slice"
      >
        <circle
          cx="24"
          cy="24"
          r="142"
          stroke={isLight ? 'rgba(91, 69, 245, 0.11)' : 'rgba(255, 255, 255, 0.055)'}
          strokeWidth="1"
        />
        <circle
          cx="24"
          cy="24"
          r="242"
          stroke={isLight ? 'rgba(91, 69, 245, 0.095)' : 'rgba(255, 255, 255, 0.052)'}
          strokeWidth="1"
        />
        <circle
          cx="24"
          cy="24"
          r="346"
          stroke={isLight ? 'rgba(91, 69, 245, 0.075)' : 'rgba(255, 255, 255, 0.04)'}
          strokeWidth="1"
        />
        {/* Travelling luminous pulse along sidebar orbital rings */}
        <circle
          cx="24"
          cy="24"
          r="242"
          stroke={isLight ? 'rgba(99, 102, 241, 0.36)' : 'rgba(167, 139, 250, 0.32)'}
          strokeWidth="1.5"
          strokeDasharray="140 1400"
          strokeLinecap="round"
          className="animate-dash-orbit"
        />
      </svg>
    </div>
  );
}

export function RightCanvasRings({ theme = 'dark' }: RingsProps) {
  const isLight = theme === 'light';
  const strokeBase = isLight ? 'rgba(91, 69, 245, 0.09)' : 'rgba(255, 255, 255, 0.06)';
  const strokeMid = isLight ? 'rgba(91, 69, 245, 0.11)' : 'rgba(255, 255, 255, 0.065)';
  const strokeOuter = isLight ? 'rgba(91, 69, 245, 0.075)' : 'rgba(255, 255, 255, 0.055)';
  const strokeFar = isLight ? 'rgba(91, 69, 245, 0.055)' : 'rgba(255, 255, 255, 0.04)';

  return (
    <div className="pointer-events-none absolute inset-0 overflow-hidden" aria-hidden="true">
      {/* Dynamic, visibly moving ambient purple-violet aurora layers */}
      <div
        className="animate-orb-1 absolute -top-24 -right-20 h-[560px] w-[560px] rounded-full blur-[96px]"
        style={{
          background: isLight
            ? 'radial-gradient(circle, rgba(139, 92, 246, 0.24) 0%, rgba(167, 139, 250, 0.12) 48%, transparent 74%)'
            : 'radial-gradient(circle, rgba(124, 62, 214, 0.58) 0%, rgba(72, 30, 138, 0.28) 48%, transparent 74%)',
        }}
      />
      <div
        className="animate-orb-2 absolute -bottom-32 -left-20 h-[580px] w-[580px] rounded-full blur-[104px]"
        style={{
          background: isLight
            ? 'radial-gradient(circle, rgba(99, 102, 241, 0.22) 0%, rgba(129, 140, 248, 0.1) 50%, transparent 76%)'
            : 'radial-gradient(circle, rgba(84, 48, 186, 0.62) 0%, rgba(46, 22, 112, 0.28) 50%, transparent 76%)',
        }}
      />
      <div
        className="animate-orb-3 absolute top-1/2 left-1/2 -ml-72 -mt-72 h-[500px] w-[500px] rounded-full blur-[110px]"
        style={{
          background: isLight
            ? 'radial-gradient(circle, rgba(168, 85, 247, 0.14) 0%, rgba(192, 132, 252, 0.06) 55%, transparent 76%)'
            : 'radial-gradient(circle, rgba(138, 92, 255, 0.26) 0%, rgba(92, 42, 170, 0.1) 55%, transparent 76%)',
        }}
      />
      <div
        className="animate-orb-sweep absolute bottom-12 right-16 h-[420px] w-[420px] rounded-full blur-[108px]"
        style={{
          background: isLight
            ? 'radial-gradient(circle, rgba(249, 115, 22, 0.11) 0%, rgba(139, 92, 246, 0.08) 55%, transparent 76%)'
            : 'radial-gradient(circle, rgba(154, 76, 224, 0.26) 0%, rgba(76, 30, 140, 0.1) 55%, transparent 76%)',
        }}
      />

      {/* Concentric orbital rings with flowing luminous highlights */}
      <svg
        className="absolute inset-0 h-full w-full"
        viewBox="0 0 1040 820"
        fill="none"
        preserveAspectRatio="xMidYMid slice"
      >
        <defs>
          <linearGradient id={`ring-glow-1-${theme}`} x1="0%" y1="0%" x2="100%" y2="100%">
            <stop offset="0%" stopColor={isLight ? '#6366F1' : '#C4B5FD'} stopOpacity={isLight ? '0.42' : '0.6'} />
            <stop offset="50%" stopColor={isLight ? '#8B5CF6' : '#8B5CF6'} stopOpacity={isLight ? '0.24' : '0.32'} />
            <stop offset="100%" stopColor="#6366F1" stopOpacity="0.04" />
          </linearGradient>
          <linearGradient id={`ring-glow-2-${theme}`} x1="100%" y1="0%" x2="0%" y2="100%">
            <stop offset="0%" stopColor={isLight ? '#7C3AED' : '#DDD6FE'} stopOpacity={isLight ? '0.36' : '0.52'} />
            <stop offset="50%" stopColor="#7C5CFF" stopOpacity={isLight ? '0.2' : '0.28'} />
            <stop offset="100%" stopColor="#4F46E5" stopOpacity="0.04" />
          </linearGradient>
        </defs>

        {/* Lower-left sweeping concentric orbital rings */}
        <g className="animate-ring-breathe">
          <circle cx="-12" cy="835" r="270" stroke={strokeBase} strokeWidth="1" />
          <circle cx="-12" cy="835" r="418" stroke={strokeMid} strokeWidth="1" />
          <circle cx="-12" cy="835" r="570" stroke={strokeOuter} strokeWidth="1" />
          <circle cx="-12" cy="835" r="728" stroke={strokeFar} strokeWidth="1" />
          <circle
            cx="-12"
            cy="835"
            r="418"
            stroke={`url(#ring-glow-1-${theme})`}
            strokeWidth="1.7"
            strokeDasharray="220 2410"
            strokeLinecap="round"
            className="animate-dash-orbit"
          />
          <circle
            cx="-12"
            cy="835"
            r="570"
            stroke={`url(#ring-glow-2-${theme})`}
            strokeWidth="1.45"
            strokeDasharray="190 3390"
            strokeLinecap="round"
            className="animate-dash-orbit-slow"
          />
        </g>

        {/* Upper-right sweeping concentric orbital rings */}
        <g className="animate-ring-breathe" style={{ animationDelay: '-4.5s' }}>
          <circle cx="1030" cy="-20" r="265" stroke={strokeBase} strokeWidth="1" />
          <circle cx="1030" cy="-20" r="430" stroke={strokeMid} strokeWidth="1" />
          <circle cx="1030" cy="-20" r="600" stroke={strokeOuter} strokeWidth="1" />
          <circle cx="1030" cy="-20" r="775" stroke={strokeFar} strokeWidth="1" />
          <circle
            cx="1030"
            cy="-20"
            r="430"
            stroke={`url(#ring-glow-2-${theme})`}
            strokeWidth="1.7"
            strokeDasharray="240 2460"
            strokeLinecap="round"
            className="animate-dash-orbit-slow"
          />
          <circle
            cx="1030"
            cy="-20"
            r="600"
            stroke={`url(#ring-glow-1-${theme})`}
            strokeWidth="1.45"
            strokeDasharray="200 3570"
            strokeLinecap="round"
            className="animate-dash-orbit"
          />
        </g>
      </svg>
    </div>
  );
}
