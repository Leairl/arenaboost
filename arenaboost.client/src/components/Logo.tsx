import { Link } from "react-router";

// shield with two rank-up chevrons, plus the wordmark
export function LogoMark({ size = 28 }: { size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 32 32" aria-hidden="true">
      <defs>
        <linearGradient id="logo-g" x1="0" y1="0" x2="1" y2="1">
          <stop offset="0" stopColor="#5aa9ff" />
          <stop offset="1" stopColor="#1d5fd6" />
        </linearGradient>
      </defs>
      <path d="M16 2 28 7v9c0 7-5.2 12.2-12 14C9.2 28.2 4 23 4 16V7z" fill="url(#logo-g)" />
      <path d="m10 17 6-5 6 5M10 22l6-5 6 5" fill="none" stroke="#fff" strokeWidth="2.6"
        strokeLinecap="round" strokeLinejoin="round" />
    </svg>
  );
}

export default function Logo() {
  return (
    <Link to="/" className="flex items-center gap-2.5" aria-label="ConquestCoaching home">
      <LogoMark />
      <span className="display text-2xl text-white">
        Conquest<span style={{ color: "var(--accent-11)" }}>Coaching</span>
      </span>
    </Link>
  );
}
