"use client";

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { api } from "./api";
import type {
  Area,
  Day,
  EntryStatus,
  FocusGroupBy,
  Habit,
  HabitInput,
  HabitStandings,
  Inbox,
  IsoDate,
  Me,
  ScheduleInput,
  Session,
  SessionInput,
  SessionLinks,
  Settings,
  Summary,
  Task,
  TaskInput,
  Trends,
  Week,
} from "./types";

export const keys = {
  me: ["me"] as const,
  day: (date: IsoDate | null) => ["day", date ?? "today"] as const,
  week: (start: IsoDate | null) => ["week", start ?? "this"] as const,
  habits: (archived: boolean) => ["habits", archived] as const,
  areas: ["areas"] as const,
  settings: ["settings"] as const,
  activeSession: ["sessions", "active"] as const,
  sessions: (from: IsoDate, to: IsoDate) => ["sessions", from, to] as const,
};

export const useMe = () => useQuery({ queryKey: keys.me, queryFn: () => api<Me>("/auth/me"), staleTime: 5 * 60_000 });

export const useDay = (date: IsoDate | null) =>
  useQuery({ queryKey: keys.day(date), queryFn: () => api<Day>(date ? `/day?date=${date}` : "/day") });

export const useWeek = (start: IsoDate | null) =>
  useQuery({ queryKey: keys.week(start), queryFn: () => api<Week>(start ? `/week?start=${start}` : "/week") });

export const useHabits = (includeArchived = false) =>
  useQuery({
    queryKey: keys.habits(includeArchived),
    queryFn: () => api<Habit[]>(`/habits?includeArchived=${includeArchived}`),
  });

export const useAreas = () => useQuery({ queryKey: keys.areas, queryFn: () => api<Area[]>("/areas") });

export const useSettings = () =>
  useQuery({ queryKey: keys.settings, queryFn: () => api<Settings>("/settings"), staleTime: 5 * 60_000 });

/** Any change can move numbers on the day, week and manage screens, so refresh them all. */
function useInvalidatePlan() {
  const qc = useQueryClient();
  return () =>
    Promise.all([
      qc.invalidateQueries({ queryKey: ["day"] }),
      qc.invalidateQueries({ queryKey: ["week"] }),
      qc.invalidateQueries({ queryKey: ["habits"] }),
      qc.invalidateQueries({ queryKey: ["areas"] }),
      qc.invalidateQueries({ queryKey: ["insights"] }),
    ]);
}

export function useSetEntry() {
  const done = useInvalidatePlan();
  return useMutation({
    mutationFn: (v: { habitId: string; date: IsoDate; status: EntryStatus; note?: string | null }) =>
      api(`/habits/${v.habitId}/entries/${v.date}`, "PUT", { status: v.status, note: v.note ?? null }),
    onSuccess: done,
  });
}

export function useClearEntry() {
  const done = useInvalidatePlan();
  return useMutation({
    mutationFn: (v: { habitId: string; date: IsoDate }) => api(`/habits/${v.habitId}/entries/${v.date}`, "DELETE"),
    onSuccess: done,
  });
}

export function useSaveTask() {
  const done = useInvalidatePlan();
  return useMutation({
    mutationFn: (v: { id?: string; input: TaskInput }) =>
      v.id ? api<Task>(`/tasks/${v.id}`, "PUT", v.input) : api<Task>("/tasks", "POST", v.input),
    onSuccess: done,
  });
}

export function useDeleteTask() {
  const done = useInvalidatePlan();
  return useMutation({ mutationFn: (id: string) => api(`/tasks/${id}`, "DELETE"), onSuccess: done });
}

export function useMoveTaskToToday() {
  const done = useInvalidatePlan();
  return useMutation({ mutationFn: (id: string) => api<Task>(`/tasks/${id}/move-to-today`, "POST"), onSuccess: done });
}

export function useSaveHabit() {
  const done = useInvalidatePlan();
  return useMutation({
    mutationFn: async (v: { id?: string; habit: HabitInput; schedule?: ScheduleInput }) => {
      if (!v.id) return api<Habit>("/habits", "POST", { habit: v.habit, schedule: v.schedule });
      const saved = await api<Habit>(`/habits/${v.id}`, "PUT", v.habit);
      return v.schedule ? api<Habit>(`/habits/${v.id}/schedule`, "POST", v.schedule) : saved;
    },
    onSuccess: done,
  });
}

export function useDeleteHabit() {
  const done = useInvalidatePlan();
  return useMutation({ mutationFn: (id: string) => api(`/habits/${id}`, "DELETE"), onSuccess: done });
}

export function useSaveArea() {
  const done = useInvalidatePlan();
  return useMutation({
    mutationFn: (v: { id?: string; name: string; color: string; isArchived: boolean }) =>
      v.id
        ? api<Area>(`/areas/${v.id}`, "PUT", { name: v.name, color: v.color, isArchived: v.isArchived })
        : api<Area>("/areas", "POST", { name: v.name, color: v.color, isArchived: v.isArchived }),
    onSuccess: done,
  });
}

export function useDeleteArea() {
  const done = useInvalidatePlan();
  return useMutation({ mutationFn: (id: string) => api(`/areas/${id}`, "DELETE"), onSuccess: done });
}

// ---------- Notifications inbox ----------

export const useInbox = () =>
  useQuery({
    queryKey: ["inbox"],
    queryFn: () => api<Inbox>("/notifications/inbox"),
    staleTime: 60_000,
    refetchInterval: 120_000,
  });

export function useMarkRead() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (id: string | null) => api(id ? `/notifications/${id}/read` : "/notifications/read-all", "POST"),
    onSuccess: () => qc.invalidateQueries({ queryKey: ["inbox"] }),
  });
}

export const usePushDevices = () =>
  useQuery({ queryKey: ["push-devices"], queryFn: () => api<{ count: number }>("/push/devices") });

// ---------- Insights ----------

export const useSummary = (from: IsoDate, to: IsoDate, groupBy: FocusGroupBy) =>
  useQuery({
    queryKey: ["insights", "summary", from, to, groupBy],
    queryFn: () => api<Summary>(`/insights/summary?from=${from}&to=${to}&groupBy=${groupBy}`),
  });

export const useTrends = (rangeDays: number) =>
  useQuery({ queryKey: ["insights", "trends", rangeDays], queryFn: () => api<Trends>(`/insights/trends?range=${rangeDays}d`) });

export const useHabitStandings = (rangeDays: number) =>
  useQuery({
    queryKey: ["insights", "habits", rangeDays],
    queryFn: () => api<HabitStandings>(`/insights/habits?range=${rangeDays}d`),
  });

// ---------- Focus sessions ----------

/** The running/paused session, or null. Refetches when the app regains focus (visibilitychange). */
export const useActiveSession = () =>
  useQuery({
    queryKey: keys.activeSession,
    queryFn: async () => (await api<Session | undefined>("/sessions/active")) ?? null,
    staleTime: 15_000,
    refetchOnWindowFocus: "always",
  });

export const useSessions = (from: IsoDate, to: IsoDate) =>
  useQuery({ queryKey: keys.sessions(from, to), queryFn: () => api<Session[]>(`/sessions?from=${from}&to=${to}`) });

/** Session changes can complete a timed habit, so refresh plan data too. */
function useInvalidateSessions() {
  const qc = useQueryClient();
  const plan = useInvalidatePlan();
  return () =>
    Promise.all([
      qc.invalidateQueries({ queryKey: keys.activeSession }),
      qc.invalidateQueries({ queryKey: ["sessions"] }),
      plan(),
    ]);
}

export function useStartSession() {
  const done = useInvalidateSessions();
  return useMutation({
    mutationFn: (v: { links: SessionLinks; note?: string | null; finishOpen?: boolean }) =>
      api<Session>(`/sessions/start${v.finishOpen ? "?finishOpen=true" : ""}`, "POST", { ...v.links, note: v.note ?? null }),
    onSuccess: done,
  });
}

export function useSessionAction() {
  const done = useInvalidateSessions();
  return useMutation({
    mutationFn: (v: { id: string; action: "pause" | "resume" | "finish"; note?: string | null }) =>
      api<Session>(`/sessions/${v.id}/${v.action}`, "POST", v.action === "finish" ? { note: v.note ?? null } : undefined),
    onSuccess: done,
  });
}

export function useSaveSession() {
  const done = useInvalidateSessions();
  return useMutation({
    mutationFn: (v: { id?: string; input: SessionInput; force?: boolean }) => {
      const q = v.force ? "?force=true" : "";
      return v.id ? api<Session>(`/sessions/${v.id}${q}`, "PUT", v.input) : api<Session>(`/sessions${q}`, "POST", v.input);
    },
    onSuccess: done,
  });
}

export function useDeleteSession() {
  const done = useInvalidateSessions();
  return useMutation({ mutationFn: (id: string) => api(`/sessions/${id}`, "DELETE"), onSuccess: done });
}

export function useSaveSettings() {
  const qc = useQueryClient();
  return useMutation({
    mutationFn: (s: Settings) => api<Settings>("/settings", "PUT", s),
    onSuccess: (s) => {
      qc.setQueryData(keys.settings, s);
      return Promise.all([qc.invalidateQueries({ queryKey: ["day"] }), qc.invalidateQueries({ queryKey: ["week"] })]);
    },
  });
}
