"use client";

import { useSearchParams } from "next/navigation";
import { Suspense } from "react";
import { DayView } from "@/components/DayView";
import { isIsoDate } from "@/lib/dates";

// Static export: no [date] segment, the date comes from ?date=YYYY-MM-DD.
function DayFromQuery() {
  const date = useSearchParams().get("date");
  return <DayView key={date ?? "today"} date={isIsoDate(date) ? date : null} />;
}

export default function DayPage() {
  return (
    <Suspense fallback={<p role="status" className="py-10 text-center text-muted">Loading…</p>}>
      <DayFromQuery />
    </Suspense>
  );
}
