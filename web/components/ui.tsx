"use client";

import Link from "next/link";
import type { Totals } from "@/lib/types";

export function PageHeader({ title, children }: { title: string; children?: React.ReactNode }) {
  return (
    <header className="mb-5 flex flex-wrap items-center justify-between gap-3">
      <h1 className="text-2xl font-semibold">{title}</h1>
      {children}
    </header>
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
    <section aria-label="Progress" className="card mb-5 p-4">
      <div className="flex items-baseline justify-between gap-2">
        <p className="text-lg font-semibold">
          {done} of {planned} planned done
        </p>
        {bonus > 0 && (
          <span className="rounded-full bg-accent-soft px-2.5 py-0.5 text-xs font-medium text-accent">+{bonus} bonus</span>
        )}
      </div>
      <div
        className="mt-3 h-2 overflow-hidden rounded-full bg-surface-2"
        role="progressbar"
        aria-valuemin={0}
        aria-valuemax={planned}
        aria-valuenow={done}
        aria-label={`${done} of ${planned} done`}
      >
        <div className="h-full rounded-full bg-accent transition-all" style={{ width: `${pct}%` }} />
      </div>
      <p className="mt-2 text-sm text-muted">{message}</p>
    </section>
  );
}

export function Section({ title, children, aside }: { title: string; children: React.ReactNode; aside?: React.ReactNode }) {
  return (
    <section className="mb-6" aria-label={title}>
      <div className="mb-2 flex items-center justify-between">
        <h2 className="text-sm font-semibold uppercase tracking-wide text-muted">{title}</h2>
        {aside}
      </div>
      {children}
    </section>
  );
}

export function LoadState({ isPending, error }: { isPending: boolean; error: unknown }) {
  if (isPending) return <p role="status" className="py-10 text-center text-muted">Loading…</p>;
  if (error) return <p role="alert" className="card p-4 text-sm text-danger">Couldn&apos;t load this. Pull to refresh or try again.</p>;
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
        checked ? "border-accent bg-accent text-accent-fg" : "border-border bg-surface hover:border-accent"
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
