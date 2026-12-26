import type { ReactNode } from "react";

// The menu's icons, drawn for Redline on one 20 px grid with one 1.5 px line, so they read as a set. Always decorative:
// the label next to them carries the meaning.

function Icon({ children }: { children: ReactNode }) {
  return (
    <svg aria-hidden="true" viewBox="0 0 20 20" className="h-5 w-5 shrink-0" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" strokeLinejoin="round">
      {children}
    </svg>
  );
}

const ICONS = {
  // The squad from above: a pitch with one lit player.
  squad: <><rect x="3" y="2.5" width="14" height="15" rx="1.5" /><path d="M3 10h14" /><circle cx="10" cy="6.3" r="1.4" fill="currentColor" /><path d="M7 14h.01M13 14h.01" strokeWidth="2.2" /></>,
  // A pulse trace.
  pulse: <path d="M2 10.5h3.2l2-6 3.4 11 2.4-7.4 1.2 2.4H18" />,
  // A week with one session moved.
  planner: <><rect x="2.5" y="4" width="15" height="13" rx="1.5" /><path d="M2.5 8h15M6.5 2.5v3M13.5 2.5v3" /><rect x="10.5" y="11" width="4" height="3.2" rx=".6" fill="currentColor" /></>,
  // Climbing back in steps.
  rtp: <path d="M2.5 16.5h4v-4h4v-4h4v-5M12 6l2.5-2.7L17 6" />,
  // How much of the data arrived: a signal with a gap.
  trust: <><path d="M3 16.5v-4M7 16.5v-7M11 16.5v-10" /><path d="M15 16.5v-13" strokeDasharray="2 2.6" /></>,
  report: <><path d="M4.5 2.5h7.5l3.5 3.5v11.5h-11z" /><path d="M7.5 9.5h5M7.5 12.5h5M7.5 15h3" /></>,
  // A dot sending its position.
  live: <><circle cx="10" cy="10" r="1.8" fill="currentColor" /><path d="M6.6 6.6a4.8 4.8 0 0 0 0 6.8M13.4 6.6a4.8 4.8 0 0 1 0 6.8M4 4a8.5 8.5 0 0 0 0 12M16 4a8.5 8.5 0 0 1 0 12" /></>,
  // A route ending in a dot.
  run: <><path d="M3.5 16.5c5 0 1.5-6 6-6s2.5-5 5-5" /><circle cx="15.7" cy="5.3" r="1.8" fill="currentColor" /></>,
  setup: <><path d="M3 6h8M15 6h2M3 14h2M9 14h8" /><circle cx="13" cy="6" r="2" /><circle cx="7" cy="14" r="2" /></>,
  day: <><circle cx="10" cy="10" r="3.4" /><path d="M10 2.5v1.6M10 15.9v1.6M2.5 10h1.6M15.9 10h1.6M4.7 4.7l1.1 1.1M14.2 14.2l1.1 1.1M15.3 4.7l-1.1 1.1M5.8 14.2l-1.1 1.1" /></>,
  // A line in its usual range, with today at the end of it.
  line: <><path d="M2 6.5c4-3.5 7 1.5 15-1.5M2 16c4-3.5 7 1.5 15-1.5" opacity=".5" /><path d="M2.5 11.5c3-3.5 5.5 2.5 12-1" /><circle cx="15.5" cy="10" r="1.8" fill="currentColor" /></>,
  more: <path d="M4.5 10h.01M10 10h.01M15.5 10h.01" strokeWidth="2.6" />,
  privacy: <><rect x="4" y="9" width="12" height="8.5" rx="1.5" /><path d="M6.8 9V6.4a3.2 3.2 0 0 1 6.4 0V9" /></>,
} as const;

export type IconName = keyof typeof ICONS;

export function NavIcon({ name }: { name: IconName }) {
  return <Icon>{ICONS[name]}</Icon>;
}
