"use client";

import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { api, errorMessage, refreshAntiforgery } from "@/lib/api";
import { useMe } from "@/lib/queries";

export default function LoginPage() {
  const router = useRouter();
  const qc = useQueryClient();
  const me = useMe();

  // Already signed in, or the server has login switched off: go straight to Today.
  useEffect(() => {
    if (me.data) router.replace("/");
  }, [me.data, router]);
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await refreshAntiforgery();
      await api("/auth/login", "POST", { email, password });
      await refreshAntiforgery(); // tokens are tied to the signed-in user
      qc.clear();
      router.replace("/");
    } catch (err) {
      setError(errorMessage(err));
    } finally {
      setBusy(false);
    }
  }

  return (
    // Brand moment: forest page, cream card. Everything inside the card uses the normal (light) tokens.
    <main className="flex min-h-dvh flex-col items-center justify-center gap-8 bg-hero p-4">
      <div className="flex flex-col items-center gap-3 text-hero-fg">
        {/* eslint-disable-next-line @next/next/no-img-element -- static export, decorative brand mark */}
        <img src="/icons/daymark.svg" alt="" width={72} height={72} className="size-18 rounded-[1.4rem] ring-1 ring-hero-fg/25" />
        <p className="display text-3xl font-semibold">Daymark</p>
        <p className="text-sm text-hero-muted">Small steps, marked every day.</p>
      </div>
      <form onSubmit={submit} className="w-full max-w-sm space-y-4 rounded-3xl bg-bg p-6 shadow-xl" aria-labelledby="login-title">
        <div>
          <h1 id="login-title" className="text-2xl font-semibold">Welcome back</h1>
          <p className="mt-1 text-sm text-muted">Sign in to see today&apos;s plan.</p>
        </div>
        <div>
          <label htmlFor="email" className="label">Email</label>
          <input id="email" type="email" autoComplete="username" required className="input" value={email} onChange={(e) => setEmail(e.target.value)} />
        </div>
        <div>
          <label htmlFor="password" className="label">Password</label>
          <input id="password" type="password" autoComplete="current-password" required className="input" value={password} onChange={(e) => setPassword(e.target.value)} />
        </div>
        {error && <p role="alert" className="text-sm text-danger">{error}</p>}
        <button type="submit" className="btn-primary w-full" disabled={busy}>
          {busy ? "Signing in…" : "Sign in"}
        </button>
      </form>
    </main>
  );
}
