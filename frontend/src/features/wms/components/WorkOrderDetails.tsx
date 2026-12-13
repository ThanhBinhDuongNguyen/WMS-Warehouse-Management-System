"use client";

import { useState, type FormEvent } from "react";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { isAxiosError } from "axios";
import { wmsService, type WorkEvidence } from "../api/wms.service";
import { useWmsCan } from "../lib/permissions";

export function workError(error: unknown) {
  return isAxiosError<{ error?: string }>(error) ? error.response?.data?.error || "Không hoàn tất được yêu cầu. Vui lòng tải lại và thử lại." : "Không kết nối được hệ thống.";
}
const stamp = (value: string) => new Date(value).toLocaleString("vi-VN", { timeZone: "Asia/Ho_Chi_Minh" });
const button = "rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm disabled:opacity-40";

export function WorkOrderHistory({ workOrderId }: { workOrderId?: string }) {
  const history = useQuery({ queryKey: ["wms-history", workOrderId], queryFn: () => wmsService.history(workOrderId!), enabled: !!workOrderId });
  const labels: Record<string, string> = { Created: "Tạo hồ sơ", Updated: "Cập nhật hồ sơ", "Status changed": "Chuyển trạng thái", "Barcode verified": "Xác nhận mã quét", "Evidence uploaded": "Tải chứng cứ" };
  return <aside className="min-w-0 rounded-xl border border-slate-200 bg-white p-5 shadow-sm" aria-label="Lịch sử hồ sơ">
    <div className="flex flex-wrap items-center justify-between gap-3"><h2 className="font-semibold">Lịch sử từ hệ thống</h2><button className={button} disabled={!workOrderId || history.isFetching} onClick={() => void history.refetch()}>Tải lại lịch sử</button></div>
    {!workOrderId ? <p className="mt-4 text-sm text-slate-500">Lưu hồ sơ để bắt đầu ghi nhận lịch sử.</p> : history.isPending ? <p role="status" className="mt-4">Đang tải lịch sử…</p> : history.isError ? <p role="alert" className="mt-4 text-sm text-rose-700">{workError(history.error)}</p> : history.data.length ? <ol className="mt-4 space-y-4">{history.data.map(event => <li key={event.id} className="break-words border-t border-slate-100 pt-3 text-sm"><b>{labels[event.action] || event.action}</b><p className="mt-1">{event.actor}</p><time className="text-xs text-slate-500" dateTime={event.createdAt}>{stamp(event.createdAt)}</time><p className="mt-2 break-all text-slate-600">{event.detail}</p></li>)}</ol> : <p className="mt-4 text-sm text-slate-500">Chưa có sự kiện được ghi nhận cho hồ sơ này.</p>}
    <p className="mt-4 text-xs text-slate-400">Tối đa 200 sự kiện gần nhất · Giờ Việt Nam</p>
  </aside>;
}

export function RmaEvidence({ workOrderId, kind = "Rma" }: { workOrderId?: string; kind?: "Rma" | "Receipt" }) {
  const can = useWmsCan(), cache = useQueryClient();
  const list = useQuery({ queryKey: ["wms-evidence", workOrderId], queryFn: () => wmsService.evidence(workOrderId!), enabled: !!workOrderId });
  const [file, setFile] = useState<File>();
  const [busy, setBusy] = useState(false), [error, setError] = useState(""), [notice, setNotice] = useState("");
  async function upload(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); if (!file || !workOrderId || busy) return;
    const form = event.currentTarget;
    setError(""); setNotice("");
    if (!file.size || file.size > 5 * 1024 * 1024) { setError("Chọn file không rỗng, tối đa 5 MB."); return; }
    setBusy(true);
    try {
      await wmsService.uploadEvidence(workOrderId, file);
      await Promise.all([cache.invalidateQueries({ queryKey: ["wms-evidence", workOrderId] }), cache.invalidateQueries({ queryKey: ["wms-history", workOrderId] })]);
      setFile(undefined); form.reset(); setNotice("Đã lưu chứng cứ và ghi nhận tài khoản tải lên.");
    } catch (error) { setError(workError(error)); } finally { setBusy(false); }
  }
  async function download(item: WorkEvidence) {
    if (!workOrderId || busy) return; setBusy(true); setError("");
    try {
      const blob = await wmsService.downloadEvidence(workOrderId, item.id);
      const url = URL.createObjectURL(blob), link = document.createElement("a"); link.href = url; link.download = item.fileName; link.click(); setTimeout(() => URL.revokeObjectURL(url), 1000);
    } catch (error) { setError(workError(error)); } finally { setBusy(false); }
  }
  if (!workOrderId) return <p className="p-6 text-sm text-slate-500">Lưu hồ sơ trước khi tải chứng cứ.</p>;
  return <section className="space-y-4 p-5" aria-label={kind === "Receipt" ? "Chứng cứ nhận hàng" : "Chứng cứ RMA"}>
    <h2 className="font-semibold">Ảnh và biên bản</h2><p className="text-sm text-slate-500">PNG, JPEG, WebP hoặc PDF · Tối đa 5 MB/file. Chứng cứ đã tải được giữ cùng hồ sơ.</p>
    {can(kind === "Receipt" ? "wms.receipts.write" : "wms.returns.write") && <form onSubmit={upload} className="flex flex-wrap items-end gap-3"><label className="min-w-0 flex-1 text-sm">Chọn chứng cứ<input className="mt-2 block max-w-full" type="file" accept=".png,.jpg,.jpeg,.webp,.pdf" disabled={busy} required onChange={event => setFile(event.target.files?.[0])} /></label><button className={button} disabled={busy || !file}>{busy ? "Đang xử lý…" : "Tải chứng cứ lên"}</button></form>}
    {error && <p role="alert" className="text-sm text-rose-700">{error}</p>}{notice && <p role="status" className="text-sm text-emerald-700">{notice}</p>}
    {list.isPending ? <p role="status">Đang tải chứng cứ…</p> : list.isError ? <div><p role="alert">{workError(list.error)}</p><button className={button} onClick={() => void list.refetch()}>Thử lại</button></div> : list.data.length ? <ul className="space-y-3">{list.data.map(item => <li key={item.id} className="min-w-0 rounded-lg border border-slate-200 p-3 text-sm"><div className="flex flex-wrap items-center justify-between gap-3"><b className="break-all">{item.fileName}</b><button className={button} disabled={busy} onClick={() => void download(item)}>Tải xuống</button></div><p className="mt-2 text-slate-500">{new Intl.NumberFormat("vi-VN").format(item.size)} bytes · {item.uploadedBy} · {stamp(item.createdAt)}</p><p className="mt-1 break-all text-xs text-slate-400">SHA-256: {item.sha256}</p></li>)}</ul> : <p className="text-sm text-slate-500">Chưa có chứng cứ được tải lên.</p>}
  </section>;
}
