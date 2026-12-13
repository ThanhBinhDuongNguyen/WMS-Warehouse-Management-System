"use client";

import { useAnimate } from "motion/react-mini";
import { useReducedMotion } from "motion/react";
import { isAxiosError } from "axios";
import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import { useDispatch } from "react-redux";
import { http } from "@/services/http";
import { hydrateFromApi } from "@/stores/wms.slice";
import { notify } from "@/stores/workspace.slice";
import { wmsService } from "@/features/wms/api/wms.service";
import type { StockRow } from "@/features/wms/types/wms";

type Plan = {
  onHand: number; reserved: number; quarantine: number; leadDemand: number; confirmedIncoming: number;
  inventoryPosition: number; reorderPoint: number; targetPosition: number; suggestedQuantity: number;
};

const fields = [
  { key: "averageDailyDemand", label: "Nhu cầu trung bình mỗi ngày", step: 0.01, max: 100000 },
  { key: "leadDays", label: "Số ngày chờ hàng", min: 1, max: 365 },
  { key: "safetyStock", label: "Tồn an toàn", max: 1000000 },
  { key: "confirmedIncoming", label: "Hàng chắc chắn về trong thời gian chờ", max: 1000000 },
  { key: "coverageDays", label: "Số ngày muốn phủ thêm sau khi hàng về", max: 365 },
  { key: "minimumOrder", label: "Số lượng mua tối thiểu", max: 1000000 },
  { key: "packSize", label: "Số đơn vị mỗi gói", min: 1, max: 1000000 },
] as const;
const primary = "rounded bg-brand-700 px-4 py-2 text-sm font-semibold text-white disabled:opacity-50";
const secondary = "rounded border border-slate-300 px-4 py-2 text-sm font-medium text-slate-700 disabled:opacity-50";
const display = new Intl.NumberFormat("vi-VN");

function message(error: unknown) {
  return isAxiosError<{ error?: string }>(error)
    ? error.response?.data?.error ?? "Chưa kết nối được API kho."
    : "Có lỗi khi xử lý đề xuất.";
}

export function ReplenishmentPlanner({ row, safetyBuffer, close: onClose }: { row: StockRow; safetyBuffer: number; close: () => void }) {
  const dispatch = useDispatch();
  const title = useId();
  const [dialog, animate] = useAnimate<HTMLDialogElement>();
  const reduced = useReducedMotion();
  const closing = useRef(false);
  const [plan, setPlan] = useState<Plan>();
  const [busy, setBusy] = useState<"preview" | "save">();
  const [error, setError] = useState("");
  const defaults: Record<string, number> = { safetyStock: safetyBuffer, confirmedIncoming: 0, coverageDays: 7, minimumOrder: 1, packSize: 1 };
  useEffect(() => {
    const modal = dialog.current!;
    modal.showModal();
    animate(modal, { opacity: [0, 1] }, { duration: reduced ? 0 : 0.2 });
    return () => modal.close();
  }, [animate, dialog, reduced]);
  async function close() {
    if (closing.current) return;
    closing.current = true;
    await animate(dialog.current!, { opacity: 0 }, { duration: reduced ? 0 : 0.12 });
    onClose();
  }

  async function preview(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const values = Object.fromEntries(fields.map(field => [field.key, Number(form.get(field.key))]));
    setError("");
    setPlan(undefined);
    setBusy("preview");
    try {
      const response = await http.post<Plan>("/wms/replenishments/plan", {
        sku: row.sku, location: row.location, ...values,
      });
      setPlan(response.data);
    } catch (error) { setError(message(error)); }
    finally { setBusy(undefined); }
  }
  async function create() {
    if (busy || !plan || plan.suggestedQuantity <= 0) return;
    setBusy("save");
    setError("");
    try {
      await wmsService.createReplenishment(row.sku, plan.suggestedQuantity, row.location);
    } catch (error) {
      setError(message(error));
      setBusy(undefined);
      return;
    }
    try {
      dispatch(hydrateFromApi(await wmsService.dashboard()));
      dispatch(notify("Đã tạo đề xuất bổ sung nháp."));
    } catch {
      dispatch(notify("Đã tạo đề xuất nháp. Tải lại để xem danh sách mới."));
    }
    close();
  }

  return <dialog ref={dialog} aria-labelledby={title} onCancel={event => { event.preventDefault(); if (!busy) close(); }}
    className="m-auto max-h-[92vh] w-[min(42rem,calc(100%-2rem))] overflow-y-auto rounded-xl bg-white p-5 shadow-xl backdrop:bg-slate-950/40 sm:p-6">
    <header className="mb-4 flex items-start justify-between gap-4">
      <div><h2 id={title} className="text-xl font-semibold">Tính đề xuất bổ sung</h2>
        <p className="mt-1 text-sm text-slate-600">{row.sku} · {row.location} · {row.product}</p></div>
      <button type="button" className={secondary} disabled={!!busy} onClick={close}>Đóng</button>
    </header>
    <form onSubmit={preview} onChange={() => { setPlan(undefined); setError(""); }}>
      <fieldset disabled={!!busy} className="grid gap-3 sm:grid-cols-2">
        {fields.map(field => <label key={field.key} className="block text-sm font-medium text-slate-700">
          {field.label}<input type="number" name={field.key} className="mt-1 block w-full rounded border border-slate-300 px-3 py-2"
            min={"min" in field ? field.min : 0} max={field.max} step={"step" in field ? field.step : 1} required defaultValue={defaults[field.key]} />
        </label>)}
        <button className={primary} type="submit">{busy === "preview" ? "Đang tính…" : "Tính đề xuất"}</button>
      </fieldset>
    </form>
    {error && <p role="alert" className="mt-3 text-sm text-red-700">{error}</p>}
    {plan && <section aria-label="Kết quả đề xuất" className="mt-4 rounded-lg border border-brand-200 bg-brand-50 p-4">
      <dl className="grid grid-cols-2 gap-3 text-sm sm:grid-cols-3">{[
        ["Vị thế tồn", plan.inventoryPosition], ["Điểm đặt lại", plan.reorderPoint], ["Tồn mục tiêu", plan.targetPosition],
        ["Giữ chỗ", plan.reserved], ["Cách ly", plan.quarantine], ["Hàng về đã tính", plan.confirmedIncoming],
      ].map(([label, value]) => <div key={label}><dt className="text-slate-600">{label}</dt><dd className="font-semibold">{display.format(Number(value))}</dd></div>)}</dl>
      <p className="mt-4 text-xl font-semibold">{plan.suggestedQuantity > 0 ? `Đề xuất ${display.format(plan.suggestedQuantity)} đơn vị` : "Chưa cần đặt thêm theo giả định này"}</p>
      {plan.suggestedQuantity > 0 && <button type="button" onClick={create} disabled={!!busy} className={`${primary} mt-3`}>{busy === "save" ? "Đang tạo…" : "Tạo đề xuất nháp"}</button>}
    </section>}
  </dialog>;
}
