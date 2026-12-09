"use client";

import { useSearchParams } from "next/navigation";
import { Suspense } from "react";
import { FocusView } from "@/components/FocusView";

// ?habit=<id> or ?task=<id> preselects what the session is linked to.
function FocusFromQuery() {
  const params = useSearchParams();
  return <FocusView habit={params.get("habit")} task={params.get("task")} />;
}

export default function FocusPage() {
  return (
    <Suspense fallback={<p role="status" className="py-10 text-center text-muted">Loading…</p>}>
      <FocusFromQuery />
    </Suspense>
  );
}
