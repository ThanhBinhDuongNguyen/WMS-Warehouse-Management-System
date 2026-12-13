"use client";

import { ChevronLeft, Search } from "lucide-react";
import { useMemo, useState, type ReactNode } from "react";
import { useDispatch } from "react-redux";
import { useQueryClient } from "@tanstack/react-query";
import type { WorkItem, WorkStatus } from "../types/wms";
import { wmsService } from "../api/wms.service";
import { useWmsCan } from "../lib/permissions";
import { useWmsSession } from "./WmsSession";
import { RmaFinancial } from "./RmaFinancial";
import { QcCorrections } from "./QcCorrections";
import { SerialHistory } from "./SerialHistory";
import { RmaEvidence, WorkOrderHistory, workError } from "./WorkOrderDetails";
import { hydrateFromApi } from "@/stores/wms.slice";

const stages = ["Mới", "Đã nhận vật lý", "QC đã chốt", "Đã định đoạt"];
type Disposition = NonNullable<WorkItem["disposition"]>;
const stageOf = (item: WorkItem) => item.status === "Restocked" || item.status === "Disposed" ? 3 : item.status === "QC accepted" || item.status === "QC hold" ? 2 : item.status === "Physically received" ? 1 : 0;
const button = "rounded-lg border border-slate-300 bg-white px-4 py-2 text-sm font-medium disabled:opacity-40";

export function RmaScreen({ items, initialId }: { items: WorkItem[]; initialId?: string }) {
  const can = useWmsCan(), session = useWmsSession(), cache = useQueryClient(), dispatch = useDispatch();
  const [query, setQuery] = useState("");
  const [record, setRecord] = useState<WorkItem | null>(() => items.find(item => item.id === initialId) ?? null);
  const [dirty, setDirty] = useState(false), [busy, setBusy] = useState(false);
  const [tab, setTab] = useState("Hàng hoàn & QC"), [error, setError] = useState(""), [notice, setNotice] = useState("");
  const rows = useMemo(() => items.filter(item => `${item.id} ${item.partner} ${item.reference}`.toLowerCase().includes(query.toLowerCase())), [items, query]);
  function open(item: WorkItem) { setRecord(item); setDirty(false); setError(""); setNotice(""); setTab("Hàng hoàn & QC"); }
  function create() {
    open({ id: "RMA mới", kind: "RMA", reference: "", partner: "", status: "Awaiting receipt", owner: session.data?.username || "", updatedAt: "Chưa lưu", quantity: 1, sku: "", serial: "", location: "Return-QA", note: "" });
    setDirty(true);
  }
  async function run(operation: () => Promise<WorkItem>) {
    if (busy) return;
    setBusy(true); setError(""); setNotice("");
    try {
      const saved = await operation(); setRecord(saved); setDirty(false);
      await Promise.all([cache.invalidateQueries({ queryKey: ["wms-history", saved.apiId] }),cache.invalidateQueries({queryKey:["wms-serial-history",saved.apiId]}),cache.invalidateQueries({queryKey:["wms-qc-corrections",saved.apiId]}),cache.invalidateQueries({queryKey:["wms-rma-financial",saved.apiId]})]);
      try { const data = await wmsService.dashboard(); dispatch(hydrateFromApi(data)); cache.setQueryData(["wms-dashboard"], data); setNotice("Đã lưu thay đổi vào hệ thống."); }
      catch { setNotice("Đã lưu hồ sơ. Chưa tải lại được danh sách; vui lòng tải lại khi có kết nối."); }
    } catch (error) { setError(workError(error)); }
    finally { setBusy(false); }
  }
  function save() {
    if (!record) return;
    if (!record.partner.trim() || !record.reference.trim() || !record.sku?.trim() || !record.location.trim() || !Number.isInteger(record.quantity) || (record.quantity === null || record.quantity <= 0)) {
      setError("Nhập khách hàng, đơn gốc, SKU, vị trí và số lượng nguyên lớn hơn 0."); return;
    }
    void run(() => record.apiId ? wmsService.updateWorkOrder(record) : wmsService.createWorkOrder(record));
  }
  function transition(status: WorkStatus, disposition?: Disposition) {
    if (!record?.apiId) { setError("Lưu hồ sơ trước khi chuyển trạng thái."); return; }
    if (dirty) { setError("Lưu thay đổi trước khi chuyển trạng thái."); return; }
    void run(() => wmsService.transition({ ...record, status, disposition: disposition || record.disposition }));
  }
  if (!record) return <section>
    <header className="mb-6 flex flex-wrap items-center justify-between gap-3"><div><p className="text-xs text-teal-600">RMA / HÀNG HOÀN</p><h1 className="mt-2 text-3xl font-semibold">Yêu cầu RMA</h1></div><button className={button} disabled={!can("wms.returns.propose")} onClick={create}>Mới</button></header>
    <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white shadow-sm"><label className="flex items-center gap-2 border-b border-slate-200 px-5 py-4"><Search size={17} /><input aria-label="Tìm RMA" value={query} onChange={event => setQuery(event.target.value)} className="min-w-0 flex-1 outline-none" placeholder="Tìm RMA, đơn gốc hoặc khách hàng…" /></label><table className="w-full text-left text-sm"><thead className="bg-slate-50"><tr>{["Mã RMA", "Cập nhật", "Đơn gốc", "Khách hàng", "Trạng thái"].map(name => <th key={name} className="whitespace-nowrap px-5 py-3">{name}</th>)}</tr></thead><tbody>{rows.map(item => <tr key={item.id} className="border-t border-slate-100"><td className="px-5 py-4"><button className="font-semibold text-brand-700 underline" onClick={() => open(item)}>{item.id}</button></td><td className="px-5 py-4">{item.updatedAt}</td><td className="px-5 py-4">{item.reference || "—"}</td><td className="px-5 py-4">{item.partner || "—"}</td><td className="px-5 py-4">{item.status === "Cancelled" ? "Đã hủy" : `${stages[stageOf(item)]}${stageOf(item)===3?(item.completed?" · Đã đóng hồ sơ":" · Chờ tài chính"):""}`}</td></tr>)}</tbody></table>{!rows.length && <p className="p-5 text-sm text-slate-500">Không có hồ sơ trong phạm vi này.</p>}</div>
  </section>;
  const stage = stageOf(record), qcPassed = record.status === "QC accepted" || record.status === "Restocked";
  const terminal = stage === 3 || record.status === "Cancelled";
  const editable = can("wms.returns.propose") && !terminal && !busy;
  const ready = !!record.apiId && !dirty && !busy;
  const independentQc = !!session.data?.username && ![record.createdBy,record.receivedBy].includes(session.data.username);
  const independentDisposition = independentQc && session.data?.username !== record.qcBy;
  function change(patch: Partial<WorkItem>) { setRecord({ ...record!, ...patch }); setDirty(true); setError(""); }
  return <section className="min-w-0 space-y-4">
    <header className="flex flex-wrap items-center justify-between gap-3"><button className={button} disabled={busy} onClick={() => setRecord(null)}><ChevronLeft size={18} className="mr-1 inline" />Danh sách RMA</button><button className={button} disabled={!editable} onClick={save}>{busy ? "Đang lưu…" : "Lưu hồ sơ"}</button></header>
    {error && <p role="alert" className="rounded-lg bg-rose-50 p-3 text-sm text-rose-700">{error}</p>}{notice && <p role="status" className="rounded-lg bg-emerald-50 p-3 text-sm text-emerald-700">{notice}</p>}
    <div className="flex flex-wrap items-center gap-3">{!terminal && stage === 0 && <button className={button} disabled={!ready || !can("wms.returns.receive")} onClick={() => transition("Physically received")}>Xác nhận nhận vật lý</button>}{!terminal && stage === 1 && <><button className={button} disabled={!ready || !can("wms.returns.qc") || !independentQc} onClick={() => transition("QC accepted")}>Chốt QC đạt</button><button className={button} disabled={!ready || !can("wms.returns.qc") || !independentQc} onClick={() => transition("QC hold")}>QC không đạt</button></>}<span className="text-sm text-slate-500">{record.status === "Cancelled" ? "Đã hủy" : stages[stage]}{dirty ? " · Chưa lưu thay đổi" : ""}</span></div>
    {stage === 1 && !independentQc && <p className="text-sm text-slate-600">QC cần tài khoản khác người lập và người nhận vật lý.</p>}
    <div className="grid min-w-0 gap-6 xl:grid-cols-[minmax(0,1fr)_320px]">
      <article className="min-w-0 overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm">
        <div className="p-5"><h1 className="break-all text-2xl font-semibold">{record.id}</h1><div className="mt-6 grid gap-4 md:grid-cols-2">
          <Field label="Khách hàng" value={record.partner} disabled={!editable} set={value => change({ partner: value })} /><Field label="Đơn giao gốc" value={record.reference} disabled={!editable||stage>=1} set={value => change({ reference: value })} />
          <Field label="SKU" value={record.sku || ""} disabled={!editable||stage>=1} set={value => change({ sku: value })} /><Field label="Vị trí cách ly" value={record.location} disabled={!editable||stage>=1} set={value => change({ location: value })} />
          <Field label="Người phụ trách" value={record.owner} disabled={!editable} set={value => change({ owner: value })} /><Field label="Số lượng" value={String(record.quantity)} disabled={!editable||stage>=1} type="number" set={value => change({ quantity: Number(value) })} />
          <Field label="Serial" value={record.serial || ""} disabled={!editable||stage>=1} set={value => change({ serial: value })} /><Field label="Lý do hoàn" value={record.returnReason || ""} disabled={!editable} set={value => change({ returnReason: value })} /><Field label="Ghi chú" value={record.note} disabled={!editable} set={value => change({ note: value })} />
        </div></div>
        <div role="tablist" aria-label="Chi tiết RMA" className="flex flex-wrap border-y border-slate-200 bg-slate-50">{["Hàng hoàn & QC", "Định đoạt", "Chứng cứ"].map(name => <button role="tab" aria-selected={tab === name} key={name} onClick={() => setTab(name)} className={`px-4 py-3 text-sm ${tab === name ? "bg-white font-semibold text-brand-700" : "text-slate-600"}`}>{name}</button>)}</div>
        {tab === "Hàng hoàn & QC" && <dl className="grid gap-4 p-5 text-sm sm:grid-cols-2"><Info title="SKU / Serial">{record.sku || "Chưa nhập"} · {record.serial || "Chưa có serial"}</Info><Info title="Số lượng">{record.quantity}</Info><Info title="Nhận vật lý">{stage >= 1 ? "Đã nhận" : "Chưa nhận"}</Info><Info title="Kết quả QC">{stage < 2 ? "Chưa chốt" : qcPassed ? "Đạt" : "Không đạt"}</Info></dl>}
        {tab === "Định đoạt" && <div className="space-y-4 p-5"><p className="text-sm text-slate-500">{stage < 2 ? "Chốt QC trước khi định đoạt." : record.disposition ? `Định đoạt đã ghi nhận: ${record.disposition}` : "Người định đoạt phải khác người lập, người nhận vật lý và người QC."}</p><div className="grid gap-3 sm:grid-cols-2">{(["Restock", "Repair", "RTV", "Dispose"] as Disposition[]).map(choice => <button key={choice} className={button} disabled={!ready || terminal || stage < 2 || !can("wms.returns.approve") || !independentDisposition || choice === "Restock" && !qcPassed} onClick={() => transition(choice === "Restock" ? "Restocked" : "Disposed", choice)}>{choice}</button>)}</div></div>}
        {tab === "Chứng cứ" && <RmaEvidence workOrderId={record.apiId} />}
      </article>
      {record.apiId&&<QcCorrections id={record.apiId} onSaved={()=>run(()=>wmsService.readWorkOrder(record.apiId!))}/>}
      <WorkOrderHistory workOrderId={record.apiId} />{record.apiId&&<SerialHistory id={record.apiId}/>}
    </div>
    {record.apiId&&<RmaFinancial id={record.apiId} onSaved={()=>run(()=>wmsService.readWorkOrder(record.apiId!))}/>}
  </section>;
}
function Field({ label, value, set, disabled, type = "text" }: { label: string; value: string; set: (value: string) => void; disabled: boolean; type?: string }) {
  return <label className="min-w-0 text-sm text-slate-600">{label}<input type={type} min={type === "number" ? 1 : undefined} value={value} disabled={disabled} onChange={event => set(event.target.value)} className="mt-2 w-full rounded-lg border border-slate-300 p-2 disabled:bg-slate-50" /></label>;
}
function Info({ title, children }: { title: string; children: ReactNode }) { return <div><dt className="text-slate-500">{title}</dt><dd className="mt-1 break-words font-medium">{children}</dd></div>; }
