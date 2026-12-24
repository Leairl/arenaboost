// short points, each with a check mark
export default function CheckList({ items, className = "" }: { items: string[]; className?: string }) {
  return (
    <ul className={className}>
      {items.map((item) => (
        <li key={item} className="flex gap-3">
          <svg className="mt-1 h-4 w-4 flex-none" style={{ color: "var(--accent-11)" }} viewBox="0 0 16 16" fill="none"
            stroke="currentColor" strokeWidth="1.8" aria-hidden="true">
            <path d="m3.5 8.5 3 3 6-7" strokeLinecap="round" strokeLinejoin="round" />
          </svg>
          <span className="min-w-0 text-pretty">{item}</span>
        </li>
      ))}
    </ul>
  );
}
