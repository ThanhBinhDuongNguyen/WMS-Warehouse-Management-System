"use client";

import { isAxiosError } from "axios";
import { Barcode, ChevronLeft, MoreVertical, Plus, Search, Star } from "lucide-react";
import { useEffect, useMemo, useRef, useState } from "react";
import { useDispatch } from "react-redux";
import type { WorkItem, WorkStatus } from "@/features/wms/types/wms";
import { hydrateFromApi } from "@/stores/wms.slice";
import { wmsService, type ProcurementQcInput } from "@/features/wms/api/wms.service";
import { notify } from "@/stores/workspace.slice";

type OperationKind = "receipt" | "delivery";
const config = {
  receipt: {
    label: "Phiếu nhập kho", kind: "Receipt" as const, code: "WH/IN", partner: "Nhập từ",
    stages: ["Nháp", "Chờ QC", "Chờ cất hàng", "Đã cất hàng"],
    status: ["Scheduled", "QC pending", "Ready to put away", "Put away"] as WorkStatus[],
  },
  delivery: {
    label: "Lệnh giao hàng", kind: "Pick" as const, code: "WH/OUT", partner: "Địa chỉ giao hàng",
    stages: ["Đã giữ tồn", "Đang lấy hàng", "Đã đóng gói", "Đã bàn giao"],
    status: ["Reserved", "Picking", "Packed", "Handed over"] as WorkStatus[],
  },
};
const display = (item: WorkItem, kind: OperationKind) => {
  if (item.status === "Cancelled") return "Đã hủy";
  if (item.fromProcurement && item.status === "QC hold") return "Không đạt QC";
  const stage = config[kind].status.indexOf(item.status);
  return config[kind].stages[stage] ?? "Đang chờ";
};
const pill = (value: string) => value === "Đã hủy" ? "bg-rose-100 text-rose-700" : value === "Hoàn tất" ? "bg-emerald-100 text-emerald-700" : value === "Sẵn sàng" ? "bg-sky-100 text-sky-700" : "bg-slate-100 text-slate-600";

export function OperationScreen({ kind, items, initialId }: { kind: OperationKind; items: WorkItem[]; initialId?: string }) {
  const dispatch = useDispatch(); const c = config[kind]; const [query, setQuery] = useState(""); const [record, setRecord] = useState<WorkItem | null>(() => items.find(x => x.id === initialId) ?? null); const [dirty, setDirty] = useState(false); const [scanOpen, setScanOpen] = useState(false); const [scan, setScan] = useState(""); const [cancelOpen, setCancelOpen] = useState(false); const [cancelReason, setCancelReason] = useState("");
  const openedInitial = useRef(Boolean(record));
  const [qcOpen, setQcOpen] = useState(false);
  const qcDelivery = record?.procurementQcDelivery;
  const waitingForReceipt = qcDelivery === "Pending" || qcDelivery === "Retry";
  useEffect(() => {
    if (!waitingForReceipt) return;
    const refresh = window.setInterval(() => {
      void wmsService.dashboard().then(data => dispatch(hydrateFromApi(data))).catch(() => {});
    }, 3000);
    return () => window.clearInterval(refresh);
  }, [dispatch, waitingForReceipt]);
  useEffect(() => { const id = record?.id ?? (!openedInitial.current ? initialId : undefined); const saved = !dirty ? items.find(item => item.id === id && item.apiId) : undefined; if (!saved || saved === record) return; const timer = window.setTimeout(() => { openedInitial.current = true; setRecord(saved); }, 0); return () => window.clearTimeout(timer); }, [items, record, dirty, initialId]);
  const rows = useMemo(() => items.filter(x => `${x.id} ${x.partner} ${x.reference}`.toLowerCase().includes(query.toLowerCase())), [items, query]);
  const change = (patch: Partial<WorkItem>) => { if (record) { setRecord({ ...record, ...patch }); setDirty(true); } };
  const create = () => { const number = items.length + 1; setRecord({ id: `${c.code}/${String(number).padStart(5, "0")}`, kind: c.kind, partner: "", reference: "", owner: "Thanh Bình", location: kind === "receipt" ? "A-01-02" : "A-02-04", sku: kind === "receipt" ? "NXS-EAR-001" : "NXS-CBL-008", quantity: 1, note: "", status: c.status[0], updatedAt: "Chưa lưu" }); setDirty(true); };
  const validate = () => { if (!record?.partner.trim() || !record.reference.trim() || record.quantity <= 0) { dispatch(notify("Lỗi: cần nhập đối tác, chứng từ gốc và số lượng hợp lệ.")); return false; } return true; };
  const [saving, setSaving] = useState(false);
  const run = async (operation: () => Promise<WorkItem>) => {
    if (saving) return false;
    setSaving(true);
    try {
      const saved = await operation();
      setRecord(saved);
      setDirty(false);
      openedInitial.current = true;
      try {
        dispatch(hydrateFromApi(await wmsService.dashboard()));
      } catch {
        dispatch(notify("Đã lưu chứng từ, chưa tải lại được danh sách."));
      }
      return true;
    } catch (error) {
      const message = isAxiosError<{ error?: string }>(error) ? error.response?.data?.error : undefined;
      dispatch(notify(`Lỗi: ${message ?? "Không thể lưu chứng từ. Vui lòng thử lại."}`));
      return false;
    } finally {
      setSaving(false);
    }
  };
  const save = async () => {
    if (!record || !validate()) return;
    await run(() => record.apiId ? wmsService.updateWorkOrder(record) : wmsService.createWorkOrder(record));
  };
  const workflow = async () => {
    if (!record?.apiId || (!record.fromProcurement && !validate())) return;
    if (dirty) return dispatch(notify("Lỗi: hãy lưu thay đổi trước khi chuyển bước."));
    const next = c.status[c.status.indexOf(record.status) + 1];
    if (!next) return;
    if (next !== "QC pending" && next !== "Picking" && !record.scanVerified) {
      setScanOpen(true);
      return;
    }
    if (record.fromProcurement && next === "Ready to put away") {
      setQcOpen(true);
      return;
    }
    await run(() => wmsService.transition({ ...record, status: next }));
  };
  const confirmProcurementQc = async (input: ProcurementQcInput) => {
    if (!record?.apiId) return;
    if (await run(() => wmsService.transition({ ...record, status: "Ready to put away" }, undefined, input))) setQcOpen(false);
  };
  const scanAndContinue = async () => {
    if (!record?.apiId || !scan.trim()) return dispatch(notify("Lỗi: nhập mã barcode hoặc serial để xác nhận."));
    if (await run(() => wmsService.scan(record, scan.trim()))) {
      setScanOpen(false);
      setScan("");
    }
  };
  const cancel = async () => {
    if (!record?.apiId || !cancelReason.trim()) return dispatch(notify("Lỗi: chứng từ đã lưu và lý do hủy là bắt buộc."));
    if (await run(() => wmsService.transition({ ...record, status: "Cancelled" }, cancelReason))) {
      setCancelOpen(false);
      setCancelReason("");
    }
  };
  if (!record) return <section><Header title={c.label} onCreate={create} /><article className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm"><div className="border-b border-slate-200 p-4"><label className="flex max-w-xl items-center gap-2 rounded-full border border-slate-200 bg-slate-50 px-4 py-2 text-sm"><Search size={16} /><input value={query} onChange={e => setQuery(e.target.value)} className="w-full bg-transparent outline-none" placeholder="Tìm mã, đối tác, chứng từ..." /></label></div><table className="w-full text-left text-sm"><thead className="bg-slate-50 text-xs uppercase text-slate-500"><tr>{["Tham chiếu", c.partner, "Chứng từ gốc", "Trạng thái"].map(x => <th key={x} className="px-5 py-3">{x}</th>)}</tr></thead><tbody>{rows.map(item => <tr key={item.id} onClick={() => { setRecord(item); setDirty(false); }} className="cursor-pointer border-t border-slate-100 hover:bg-brand-50"><td className="px-5 py-4 font-semibold text-brand-700">{item.id}</td><td className="px-5 py-4">{item.partner || "—"}</td><td className="px-5 py-4">{item.reference}</td><td className="px-5 py-4"><span className={`rounded-full px-3 py-1 text-xs font-semibold ${pill(display(item, kind))}`}>{display(item, kind)}</span></td></tr>)}</tbody></table></article></section>;
  const cancelled = record.status === "Cancelled"; const stage = Math.max(0, c.status.indexOf(record.status)); const final = stage === c.status.length - 1 || (record.fromProcurement && record.status === "QC hold");
  return <section><div className="mb-5 flex flex-wrap items-center justify-between gap-3"><button onClick={() => setRecord(null)} className="flex items-center gap-2 text-sm text-slate-600"><ChevronLeft size={18} />Quay lại danh sách</button><div className="flex items-center gap-2"><button onClick={() => setScanOpen(true)} disabled={saving || cancelled || final || !record.apiId} className="flex items-center gap-2 rounded border border-slate-200 bg-white px-3 py-2 text-sm disabled:opacity-40"><Barcode size={16} />Quét mã</button><button onClick={() => setCancelOpen(true)} disabled={saving || cancelled || final || !record.apiId || record.fromProcurement} className="rounded border border-rose-200 bg-white px-3 py-2 text-sm text-rose-700 disabled:opacity-40">Thao tác khác · Hủy</button></div></div>{cancelled && <div className="mb-4 rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm font-semibold text-rose-800">Chứng từ đã hủy. Biểu mẫu và workflow đã bị khóa.</div>}<div className="mb-4 flex flex-wrap items-center justify-between gap-3"><div className="flex gap-2">{dirty && !cancelled && <button onClick={save} disabled={saving} className="rounded border border-brand-200 bg-white px-4 py-2.5 text-sm font-semibold text-brand-700">Lưu thay đổi</button>}{!cancelled && <button onClick={workflow} disabled={saving || final || !record.apiId || (record.fromProcurement && record.status === "Ready to put away" && qcDelivery !== "Acknowledged")} className="rounded bg-brand-700 px-4 py-2.5 text-sm font-semibold text-white disabled:bg-slate-300">{final ? "Đã hoàn tất" : record.fromProcurement && record.status === "QC pending" ? "Xác nhận QC" : "Xác nhận bước tiếp theo"}</button>}</div><div className="flex overflow-hidden rounded-lg border border-slate-200 bg-white">{c.stages.map((name, index) => <span key={name} className={`px-3 py-2 text-sm ${index === stage && !cancelled ? "bg-sky-100 font-semibold text-sky-800" : "text-slate-400"}`}>{name}</span>)}</div></div><article className="rounded-xl border border-slate-200 bg-white shadow-sm"><div className="p-7"><div className="flex items-center gap-3"><Star className="text-slate-300" /><div><p className="text-sm text-teal-700">{c.label}</p><h1 className="text-3xl font-semibold">{record.id}</h1></div></div><div className="mt-7 grid gap-5 md:grid-cols-2">{[[c.partner, "partner"], ["Chứng từ gốc", "reference"], ["Vị trí", "location"], ["Người phụ trách", "owner"]].map(([label, key]) => <Field key={key} label={label} value={record[key as keyof WorkItem] as string} disabled={cancelled || final || record.fromProcurement === true} onChange={value => change({ [key]: value })} />)}<Field label="SKU" value={record.sku ?? ""} disabled={cancelled || final || record.fromProcurement === true} onChange={value => change({ sku: value })} /><label className="text-sm font-medium text-slate-700">Số lượng<input type="number" min="1" disabled={cancelled || final || record.fromProcurement === true} value={record.fromProcurement && !qcDelivery ? "" : record.quantity} onChange={e => change({ quantity: Number(e.target.value) })} className="mt-2 w-full border-b border-slate-300 bg-transparent py-2 outline-none" /></label></div>{qcDelivery && <p role="status" className="mt-4 text-sm text-slate-600">{qcDelivery === "Acknowledged" ? "Procurement đã xác nhận QC." : qcDelivery === "DeadLetter" ? "Gửi kết quả QC thất bại. Cần đối chiếu với Procurement." : "Đang chờ Procurement xác nhận QC."}</p>}</div></article>{qcOpen && <ProcurementQcDialog serialRequired={Boolean(record.procurementSerialRequired)} saving={saving} close={() => setQcOpen(false)} confirm={confirmProcurementQc} />}{scanOpen && <Dialog title="Quét barcode / serial" onClose={() => setScanOpen(false)}><input autoFocus value={scan} onChange={e => setScan(e.target.value)} className="w-full rounded border border-slate-300 p-2" placeholder={record.serial ?? record.sku ?? "Nhập mã scanner"} /><button onClick={scanAndContinue} disabled={saving} className="mt-4 rounded bg-brand-700 px-4 py-2 text-sm font-semibold text-white">Xác nhận quét</button></Dialog>}{cancelOpen && <Dialog title="Hủy chứng từ?" onClose={() => setCancelOpen(false)}><p className="text-sm text-slate-600">Thao tác này chặn toàn bộ bước workflow tiếp theo.</p><input value={cancelReason} onChange={e => setCancelReason(e.target.value)} className="mt-3 w-full rounded border border-slate-300 p-2" placeholder="Lý do hủy (bắt buộc)" /><button onClick={cancel} disabled={saving} className="mt-4 rounded bg-rose-700 px-4 py-2 text-sm font-semibold text-white">Xác nhận hủy</button></Dialog>}</section>;
}
function ProcurementQcDialog({ serialRequired, saving, close, confirm }: {
  serialRequired: boolean;
  saving: boolean;
  close: () => void;
  confirm: (input: ProcurementQcInput) => Promise<void>;
}) {
  return <Dialog title="Xác nhận QC phiếu nhận từ Procurement" onClose={close}>
    <form className="grid gap-3" onSubmit={event => {
      event.preventDefault();
      const data = new FormData(event.currentTarget);
      void confirm({
        countedQuantity: Number(data.get("counted")),
        rejectedQuantity: Number(data.get("rejected")),
        acceptedSerials: String(data.get("serials") ?? "").split("\n").map(value => value.trim()).filter(Boolean),
      });
    }}>
      <label>Số lượng đếm<input autoFocus name="counted" type="number" min="1" required className="mt-1 w-full rounded border border-slate-300 p-2" /></label>
      <label>Số lượng không đạt<input name="rejected" type="number" min="0" defaultValue="0" required className="mt-1 w-full rounded border border-slate-300 p-2" /></label>
      {serialRequired && <label>Serial đạt QC, mỗi mã một dòng<textarea name="serials" className="mt-1 w-full rounded border border-slate-300 p-2" /></label>}
      <button disabled={saving} className="rounded bg-brand-700 px-4 py-2 text-white">Ghi nhận QC</button>
    </form>
  </Dialog>;
}
function Header({ title, onCreate }: { title: string; onCreate: () => void }) { return <header className="mb-6 flex items-center justify-between"><div><p className="text-xs font-bold tracking-widest text-teal-600">WMS / OPERATION</p><h1 className="mt-2 text-3xl font-semibold">{title}</h1></div><button onClick={onCreate} className="flex items-center gap-2 rounded bg-brand-700 px-4 py-2.5 text-sm font-semibold text-white"><Plus size={16} />Mới</button></header>; }
function Field({ label, value, disabled, onChange }: { label: string; value: string; disabled: boolean; onChange: (value: string) => void }) { return <label className="text-sm font-medium text-slate-700">{label}<input disabled={disabled} value={value} onChange={e => onChange(e.target.value)} className="mt-2 w-full border-b border-slate-300 bg-transparent py-2 outline-none disabled:text-slate-400" /></label>; }
function Dialog({ title, children, onClose }: { title: string; children: React.ReactNode; onClose: () => void }) { return <div className="fixed inset-0 z-50 grid place-items-center bg-slate-950/30 p-4"><section className="w-full max-w-md rounded-xl bg-white p-6 shadow-xl"><div className="flex items-center justify-between"><h2 className="font-semibold">{title}</h2><button onClick={onClose}>×</button></div><div className="mt-4">{children}</div></section></div>; }
