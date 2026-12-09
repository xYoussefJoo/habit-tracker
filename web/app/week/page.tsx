"use client";

import { useSearchParams } from "next/navigation";
import { Suspense } from "react";
import { WeekView } from "@/components/WeekView";
import { isIsoDate } from "@/lib/dates";

function WeekFromQuery() {
  const start = useSearchParams().get("start");
  return <WeekView key={start ?? "this"} start={isIsoDate(start) ? start : null} />;
}

export default function WeekPage() {
  return (
    <Suspense fallback={<p role="status" className="py-10 text-center text-muted">Loading…</p>}>
      <WeekFromQuery />
    </Suspense>
  );
}
