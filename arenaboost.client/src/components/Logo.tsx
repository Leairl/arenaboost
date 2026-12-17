import { Link } from "react-router";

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
