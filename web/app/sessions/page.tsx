"use client";

import { useSearchParams } from "next/navigation";
import { Suspense } from "react";
import { SessionsView } from "@/components/SessionsView";
import { isIsoDate } from "@/lib/dates";

// /sessions?week=YYYY-MM-DD (any date in the week; snapped to the week start).
function SessionsFromQuery() {
  const week = useSearchParams().get("week");
  return <SessionsView key={week ?? "this"} week={isIsoDate(week) ? week : null} />;
}

export default function SessionsPage() {
  return (
    <Suspense fallback={<p role="status" className="py-10 text-center text-muted">Loading…</p>}>
      <SessionsFromQuery />
    </Suspense>
  );
}
