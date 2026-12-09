"use client";

import Link from "next/link";
import { useInbox } from "@/lib/queries";
import { useOnline } from "./PwaStatus";
import type { Totals } from "@/lib/types";

export function PageHeader({ title, children }: { title: string; children?: React.ReactNode }) {
  return (
    <header className="mb-6 flex flex-wrap items-center justify-between gap-3">
      <h1 className="text-3xl font-semibold text-text md:text-4xl">{title}</h1>
      <div className="flex items-center gap-2">
        {children}
        <InboxBell />
      </div>
    </header>
  );
}

/** Bell with the unread count as a number (not just a colored dot). */
function InboxBell() {
  const inbox = useInbox();
  const unread = inbox.data?.unread ?? 0;
  return (
    <Link
      href="/notifications"
      className="btn-outline relative size-10 px-0"
      aria-label={unread ? `Notifications, ${unread} unread` : "Notifications"}
    >
      <svg aria-hidden="true" viewBox="0 0 24 24" className="size-5" fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" strokeLinejoin="round">
        <path d="M6 8a6 6 0 1 1 12 0c0 7 3 9 3 9H3s3-2 3-9M10.3 21a1.94 1.94 0 0 0 3.4 0" />
      </svg>
      {unread > 0 && (
        <span aria-hidden="true" className="absolute -top-1.5 -right-1.5 min-w-5 rounded-full bg-accent px-1 text-center text-xs font-semibold leading-5 text-accent-fg">
          {unread > 9 ? "9+" : unread}
        </span>
      )}
    </Link>
  );
}

export function NavArrow({ href, dir, label }: { href: string; dir: "prev" | "next"; label: string }) {
  return (
    <Link href={href} aria-label={label} className="btn-outline size-10 px-0">
      <span aria-hidden="true">{dir === "prev" ? "←" : "→"}</span>
    </Link>
  );
}

/** Supportive progress summary: never shames, bonus shown as a positive. */
export function ProgressSummary({ totals, scope }: { totals: Totals; scope: "day" | "week" }) {
  const { planned, done, bonus } = totals;
  const pct = planned === 0 ? 0 : Math.round((done / planned) * 100);
  let message: string;
  if (planned === 0) message = scope === "day" ? "Nothing planned. Rest counts too." : "A light week so far.";
  else if (done >= planned) message = scope === "day" ? "Everything planned is done. Nice work." : "Every planned item done this week.";
  else if (done === 0) message = "A fresh start. Pick one small thing.";
  else message = `${planned - done} to go. One at a time.`;

  return (
    // The screen's hero: forest card, cream type, amber progress on a deeper-forest track (4.8:1).
    <section aria-label="Progress" className="hero mb-5 p-5">
      <div className="flex items-start justify-between gap-3">
        <div>
          <p className="text-sm font-medium text-hero-muted">{scope === "day" ? "Today's plan" : "This week's plan"}</p>
          <p className="display mt-1 text-3xl font-semibold leading-tight">
            {done} <span className="text-hero-muted">of</span> {planned} <span className="text-xl font-medium text-hero-muted">done</span>
          </p>
        </div>
        {bonus > 0 && (
          // Amber highlight with ink text (7:1); the "+N bonus" words carry the meaning.
          <span className="mt-1 rounded-full bg-highlight px-2.5 py-1 text-xs font-semibold text-highlight-ink">+{bonus} bonus</span>
        )}
      </div>
      <div
        className="mt-4 h-2.5 overflow-hidden rounded-full bg-hero-track"
        role="progressbar"
        aria-valuemin={0}
        aria-valuemax={planned}
        aria-valuenow={done}
        aria-label={`${done} of ${planned} done`}
      >
        <div className="h-full rounded-full bg-highlight transition-all" style={{ width: `${pct}%` }} />
      </div>
      <p className="mt-3 text-sm text-hero-muted">{message}</p>
    </section>
  );
}

export function Section({ title, children, aside }: { title: string; children: React.ReactNode; aside?: React.ReactNode }) {
  return (
    <section className="mb-6" aria-label={title}>
      <div className="mb-2 flex items-center justify-between">
        <h2 className="section-label">{title}</h2>
        {aside}
      </div>
      {children}
    </section>
  );
}

export function LoadState({ isPending, error }: { isPending: boolean; error: unknown }) {
  const online = useOnline();
  if (isPending && online) return <p role="status" className="py-10 text-center text-muted">Loading…</p>;
  if (!online) return <p role="status" className="card p-4 text-sm text-muted">This needs a connection. It will load when you&apos;re back online.</p>;
  if (error) return <p role="alert" className="card p-4 text-sm text-danger">Couldn&apos;t load this. Try again in a moment.</p>;
  return null;
}

/** Round toggle used for habits and tasks; state is shown by icon and label, not only color. */
export function CheckButton({ checked, onClick, label, disabled }: { checked: boolean; onClick: () => void; label: string; disabled?: boolean }) {
  return (
    <button
      type="button"
      onClick={onClick}
      disabled={disabled}
      aria-pressed={checked}
      aria-label={label}
      className={`flex size-9 shrink-0 items-center justify-center rounded-full border-2 transition-colors disabled:opacity-50 ${
        // Unchecked ring uses the sage-forest step (3:1 on white, WCAG non-text contrast).
        checked ? "border-accent bg-accent text-accent-fg" : "border-seq-2 bg-surface hover:border-accent hover:bg-sage/50"
      }`}
    >
      {checked && (
        <svg aria-hidden="true" viewBox="0 0 24 24" className="size-5" fill="none" stroke="currentColor" strokeWidth={3} strokeLinecap="round" strokeLinejoin="round">
          <path d="m5 12 5 5L20 7" />
        </svg>
      )}
    </button>
  );
}
