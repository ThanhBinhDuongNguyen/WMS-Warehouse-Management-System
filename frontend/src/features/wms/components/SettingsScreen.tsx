"use client";

import { useEffect, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import type { RootState } from "@/stores/store";
import { useSelector } from "react-redux";
import { wmsService } from "@/features/wms/api/wms.service";

const stockKey = (row: { sku: string; location: string }) => JSON.stringify([row.sku, row.location]);

export function SettingsScreen() {
  const queryClient = useQueryClient();
  const { safetyBuffer, stockRows } = useSelector((state: RootState) => state.wms);
  const session = useQuery({ queryKey: ["wms-session"], queryFn: wmsService.session, retry: false });
  const [buffer, setBuffer] = useState(String(safetyBuffer));
  const [sku, setSku] = useState(stockRows[0] ? stockKey(stockRows[0]) : "");
  const [reorder, setReorder] = useState(String(stockRows[0]?.reorder ?? 0));
  const mutation = useMutation({
    mutationFn: () => {
      const row = stockRows.find(item => stockKey(item) === sku);
      return wmsService.policy(Number(buffer), row?.sku, row ? Number(reorder) : undefined, row?.location);
    },
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ["wms-dashboard"] });
      await queryClient.invalidateQueries({ queryKey: ["wms-session"] });
    },
  });
  const selected = stockRows.find(item => stockKey(item) === sku);

  useEffect(() => setBuffer(String(safetyBuffer)), [safetyBuffer]);
  useEffect(() => {
    if (!selected && stockRows[0]) {
      setSku(stockKey(stockRows[0]));
      setReorder(String(stockRows[0].reorder));
    }
  }, [selected, stockRows]);

  const supervisor = session.data?.role === "Supervisor";
  return <section>
    <p className="text-xs font-bold tracking-widest text-teal-600">SETTINGS / WAREHOUSE</p>
    <h1 className="mt-2 text-3xl font-semibold">Cấu hình kho</h1>
    <div className="mt-7 max-w-3xl rounded-xl border border-slate-200 bg-white p-6 shadow-sm">
      <h2 className="font-semibold">Chính sách tồn kho</h2>
      <p className="mt-2 text-sm text-slate-500">Thay đổi được lưu vào API. Chỉ supervisor được chỉnh chính sách.</p>
      <form className="mt-5 grid gap-5 md:grid-cols-2" onSubmit={event => { event.preventDefault(); mutation.mutate(); }}>
        <label className="text-sm text-slate-600">Safety buffer
          <input type="number" min="0" required value={buffer} onChange={event => setBuffer(event.target.value)} className="mt-2 w-full rounded border border-slate-300 p-2 text-slate-900" />
        </label>
        <label className="text-sm text-slate-600">SKU áp dụng
          <select value={sku} onChange={event => { setSku(event.target.value); const row = stockRows.find(item => stockKey(item) === event.target.value); setReorder(String(row?.reorder ?? 0)); }} className="mt-2 w-full rounded border border-slate-300 p-2 text-slate-900">
            {stockRows.map(row => <option key={stockKey(row)} value={stockKey(row)}>{row.sku} · {row.location}</option>)}
          </select>
        </label>
        <label className="text-sm text-slate-600">Reorder level
          <input type="number" min="0" required value={reorder} onChange={event => setReorder(event.target.value)} className="mt-2 w-full rounded border border-slate-300 p-2 text-slate-900" />
        </label>
        <div className="md:col-span-2">
          {mutation.isSuccess && <p role="status" className="mb-3 text-sm text-emerald-700">Đã lưu chính sách tồn kho vào hệ thống.</p>}
          {mutation.error && <p role="alert" className="mb-3 text-sm text-rose-700">{mutation.error.message}</p>}
          {!supervisor && <p className="mb-3 text-sm text-amber-700">Tài khoản hiện tại chỉ xem được cấu hình. Cần vai trò Supervisor để lưu.</p>}
          <button type="submit" disabled={!supervisor || mutation.isPending || stockRows.length === 0} className="rounded bg-brand-700 px-4 py-2 text-sm font-semibold text-white disabled:cursor-not-allowed disabled:opacity-50">
            {mutation.isPending ? "Đang lưu…" : "Lưu cấu hình"}
          </button>
        </div>
      </form>
    </div>
  </section>;
}
