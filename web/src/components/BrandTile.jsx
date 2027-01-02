// Architectural UI brand marks (decorative; the adjacent "BuildPro" text names the product).

/** Sidebar mark: gold roofline over a white doorway on the secondary green tile. */
export function RailMark() {
  return (
    <span className="bp-rail-mark" aria-hidden="true">
      <svg width="20" height="20" viewBox="0 0 24 24" fill="none" focusable="false">
        <path d="M4 20V8L12 4L20 8V20" stroke="var(--bp-accent)" strokeWidth="2" strokeLinecap="square" />
        <path d="M9 20V12H15V20" stroke="#fff" strokeWidth="1.75" strokeLinecap="square" />
        <path d="M12 4V12" stroke="var(--bp-accent)" strokeWidth="1.5" />
      </svg>
    </span>
  )
}

/** Login mark: dark building outline on the gold tile. */
export function GoldMark() {
  return (
    <span className="bp-gold-mark" aria-hidden="true">
      <svg width="22" height="22" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2.2" strokeLinecap="square" focusable="false">
        <path d="M3 21h18M5 21V7l7-4 7 4v14M9 21v-6h6v6M9 10h.01M15 10h.01" />
      </svg>
    </span>
  )
}
