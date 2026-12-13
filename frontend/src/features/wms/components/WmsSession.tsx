"use client";
import {accessCanWrite} from "@/access/AccessShell";

import { isAxiosError } from "axios";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, type ReactNode } from "react";
import { usePathname, useRouter } from "next/navigation";
import { LogOut } from "lucide-react";
import { http } from "@/services/http";

export type WmsSessionData = {
  username: string;
  displayName?: string;
  role: "Viewer" | "Operator" | "Supervisor";
  warehouseId?: string;
  adjustmentLimit?: number;
};

const roles: Record<WmsSessionData["role"], string> = {
  Viewer: "Chỉ xem",
  Operator: "Vận hành",
  Supervisor: "Giám sát",
};

export function useWmsSession(enabled = true) {
  return useQuery({
    queryKey: ["wms-session"],
    enabled,
    queryFn: async () => {
      try {
        const data=(await http.get<WmsSessionData>("/wms/auth/me")).data;return accessCanWrite()?data:{...data,role:"Viewer" as const};
      } catch (error) {
        if (isAxiosError(error) && error.response?.status === 401) return null;
        throw error;
      }
    },
    retry: false,
  });
}

export function WmsSessionGate({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const router = useRouter();
  const isLoginPage = pathname === "/login";
  const session = useWmsSession(!isLoginPage);

  useEffect(() => {
    if (isLoginPage || session.isPending || session.isError) return;
    if (session.data === null) {
      const ret = window.location.pathname + window.location.search;
      router.replace("/login" + (ret && ret !== "/" ? `?returnUrl=${encodeURIComponent(ret)}` : ""));
    }
  }, [isLoginPage, router, session.data, session.isError, session.isPending]);

  if (isLoginPage) return <>{children}</>;
  if (session.isPending) {
    return (
      <main className="grid min-h-dvh place-items-center bg-[var(--canvas)] p-6">
        <p role="status" className="text-sm text-slate-600">Đang kiểm tra phiên kho…</p>
      </main>
    );
  }
  if (session.isError) {
    return (
      <main className="grid min-h-dvh place-items-center bg-[var(--canvas)] p-6">
        <section className="w-full max-w-md space-y-4 rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
          <h1 className="text-lg font-semibold text-slate-900">NexusOMS · Kho & RMA</h1>
          <p role="alert" className="text-sm text-rose-700">Không kết nối được API kho tại cổng 5114.</p>
          <div className="flex gap-3">
            <button type="button" className="rounded-lg bg-[var(--brand)] px-4 py-2 text-sm font-medium text-white hover:bg-[var(--brand-hover)]" onClick={() => void session.refetch()}>Thử lại</button>
            <button type="button" className="rounded-lg border border-slate-200 bg-white px-4 py-2 text-sm font-medium text-slate-700 hover:bg-slate-50" onClick={() => router.replace("/login")}>Trang đăng nhập</button>
          </div>
        </section>
      </main>
    );
  }
  if (!session.data) return null;

  return <>{children}</>;
}

export function WmsAccountMenu() {
  const router = useRouter();
  const client = useQueryClient();
  const session = useWmsSession(true);
  const logout = useMutation({
    mutationFn: () => http.post("/wms/auth/logout"),
    onSuccess: () => {
      client.clear();
      router.replace("/login?loggedOut=1");
    },
  });

  if (!session.data) return null;
  return (
    <div className="flex items-center gap-2">
      <div className="hidden sm:flex flex-col items-end leading-tight">
        <span className="text-xs font-semibold text-slate-800">
          {session.data.displayName || session.data.username}
        </span>
        <span className="text-[11px] text-slate-500">
          {roles[session.data.role]} · {session.data.warehouseId ?? "WH-DEMO"} · {session.data.username}
        </span>
      </div>
      <button
        type="button"
        disabled={logout.isPending}
        onClick={() => logout.mutate()}
        className="inline-flex items-center gap-1.5 h-9 rounded-lg border border-slate-200 bg-white px-3 text-xs font-medium text-slate-700 hover:bg-slate-50 disabled:opacity-50"
      >
        <LogOut size={15} />
        <span className="hidden md:inline">Đăng xuất</span>
      </button>
    </div>
  );
}
