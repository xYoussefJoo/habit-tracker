// Same-origin JSON client. The auth cookie is HttpOnly; state-changing calls echo the
// readable XSRF-TOKEN cookie in the X-XSRF-TOKEN header (see docs/decisions.md #2, #30).

export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
    public errors?: Record<string, string[]>,
    /** Machine-readable reason on 409s, e.g. "session_open" or "session_overlap". */
    public code?: string,
    public problem: Problem = {},
  ) {
    super(message);
  }
}

export interface Problem {
  title?: string;
  detail?: string;
  code?: string;
  errors?: Record<string, string[]>;
  [extension: string]: unknown;
}

function readCookie(name: string): string | null {
  if (typeof document === "undefined") return null;
  const match = document.cookie.split("; ").find((c) => c.startsWith(`${name}=`));
  return match ? decodeURIComponent(match.slice(name.length + 1)) : null;
}

/** Gets a fresh antiforgery token. Call after login and logout, because tokens are tied to the user. */
export async function refreshAntiforgery(): Promise<void> {
  await fetch("/api/auth/antiforgery", { credentials: "same-origin" });
}

type Method = "GET" | "POST" | "PUT" | "DELETE";

async function send(method: Method, path: string, body?: unknown): Promise<Response> {
  const headers: Record<string, string> = { Accept: "application/json" };
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (method !== "GET") {
    if (!readCookie("XSRF-TOKEN")) await refreshAntiforgery();
    headers["X-XSRF-TOKEN"] = readCookie("XSRF-TOKEN") ?? "";
  }
  return fetch(`/api${path}`, {
    method,
    headers,
    credentials: "same-origin",
    body: body === undefined ? undefined : JSON.stringify(body),
  });
}

export async function api<T = void>(path: string, method: Method = "GET", body?: unknown): Promise<T> {
  let res = await send(method, path, body);

  if (!res.ok) {
    let problem: Problem = {};
    try {
      problem = (await res.json()) as Problem;
    } catch {
      /* no body */
    }

    // A stale token (e.g. after signing in on another tab): refresh once and retry.
    if (res.status === 400 && method !== "GET" && problem.detail?.includes("antiforgery")) {
      await refreshAntiforgery();
      res = await send(method, path, body);
      if (res.ok) return parse<T>(res);
      try {
        problem = (await res.json()) as Problem;
      } catch {
        problem = {};
      }
    }

    throw new ApiError(res.status, problem.detail ?? problem.title ?? `Request failed (${res.status})`, problem.errors, problem.code, problem);
  }

  return parse<T>(res);
}

async function parse<T>(res: Response): Promise<T> {
  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

/** First validation message, for showing next to a form. */
export function errorMessage(err: unknown): string {
  if (err instanceof ApiError) {
    const first = err.errors && Object.values(err.errors)[0]?.[0];
    return first ?? err.message;
  }
  return "Something went wrong. Check your connection and try again.";
}
