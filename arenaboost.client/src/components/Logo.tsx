import { Link } from "react-router";

// the gold lion (public/logo-lion.png, transparent background); the sign-in page shows it. The tab icon is the same file.
export function LogoMark({ size = 30 }: { size?: number }) {
  return <img src="/logo-lion.png" width={size} height={size} alt="" aria-hidden="true" className="shrink-0" />;
}

// the wordmark, in the header and footer
export default function Logo() {
  return (
    <Link to="/" className="flex items-center" aria-label="ConquestCoaching home">
      <span className="display text-2xl text-white">
        Conquest<span style={{ color: "#ffd36b" }}>Coaching</span>
      </span>
    </Link>
  );
}
