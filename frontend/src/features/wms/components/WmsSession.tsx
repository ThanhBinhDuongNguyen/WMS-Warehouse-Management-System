"use client";

import { isAxiosError } from "axios";
import { useMutation, useQuery } from "@tanstack/react-query";
import type { FormEvent, ReactNode } from "react";
import { http } from "@/services/http";

type Session = { username: string; role: "Viewer" | "Operator" | "Supervisor" };
const roles = { Viewer: "Chỉ xem", Operator: "Vận hành", Supervisor: "Giám sát" };

function useSession() {
  return useQuery({
    queryKey: ["wms-session"],
    queryFn: async () => {
      try {
        return (await http.get<Session>("/wms/auth/me")).data;
      } catch (error) {
        if (isAxiosError(error) && error.response?.status === 401) return null;
        throw error;
      }
    },
    retry: false,
  });
}

export function WmsSessionGate({ children }: { children: ReactNode }) {
  const session = useSession();
  const login = useMutation({
    mutationFn: (credentials: { username: string; password: string }) => http.post("/wms/auth/login", credentials),
    onSuccess: () => window.location.reload(),
  });

  function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const values = new FormData(event.currentTarget);
    login.mutate({ username: String(values.get("username")), password: String(values.get("password")) });
  }

  if (session.isPending) return <p className="p-8" role="status">Đang kiểm tra phiên kho…</p>;
  if (session.isError) return <div className="space-y-3 p-8"><p role="alert">Không kết nối được API kho.</p><button type="button" className="underline" onClick={() => void session.refetch()}>Thử lại</button></div>;
  if (session.data) return children;

  return <main className="grid min-h-dvh place-items-center bg-slate-50 p-5">
    <form onSubmit={submit} className="w-full max-w-sm space-y-4 rounded-xl border border-line bg-surface p-6 shadow-sm">
      <h1 className="text-xl font-semibold">Đăng nhập kho</h1>
      <label className="block text-sm">Tên đăng nhập<input name="username" autoComplete="username" maxLength={100} required className="mt-1 block w-full rounded border border-line p-2" /></label>
      <label className="block text-sm">Mật khẩu<input name="password" type="password" autoComplete="current-password" maxLength={300} required className="mt-1 block w-full rounded border border-line p-2" /></label>
      {login.isError && <p role="alert" className="text-sm text-rose-800">{
        isAxiosError(login.error) && login.error.response?.status === 429
          ? "Bạn đã thử quá nhiều lần. Vui lòng thử lại sau."
          : "Đăng nhập thất bại. Kiểm tra thông tin hoặc kết nối lại."
      }</p>}
      <button type="submit" disabled={login.isPending} className="rounded bg-brand-700 px-4 py-2 font-semibold text-white disabled:opacity-50">Đăng nhập</button>
    </form>
  </main>;
}

export function WmsAccountMenu() {
  const session = useSession();
  const logout = useMutation({
    mutationFn: () => http.post("/wms/auth/logout"),
    onSuccess: () => window.location.reload(),
  });

  if (!session.data) return null;
  return <div className="flex items-center gap-2">
    <span className="hidden text-sm sm:inline">{session.data.username} · {roles[session.data.role]}</span>
    <button type="button" disabled={logout.isPending} onClick={() => logout.mutate()} className="rounded border border-line px-2 py-1 text-sm">Đăng xuất</button>
    {logout.isError && <p role="alert" className="text-sm text-rose-800">Chưa đăng xuất được.</p>}
  </div>;
}
