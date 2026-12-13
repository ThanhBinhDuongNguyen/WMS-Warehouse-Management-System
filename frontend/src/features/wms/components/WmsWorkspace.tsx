"use client";
import {accessCan} from "@/access/AccessShell";

import { useQuery } from "@tanstack/react-query";
import { useDispatch, useSelector } from "react-redux";
import { useEffect, useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import { AlertTriangle, Archive, CheckCircle2, Search } from "lucide-react";
import type { WorkItem, WorkStatus } from "@/features/wms/types/wms";
import { wmsService } from "@/features/wms/api/wms.service";
import { OperationScreen } from "@/features/wms/components/OperationScreen";
import { RmaScreen } from "@/features/wms/components/RmaScreen";
import { InventoryScreen } from "@/features/wms/components/InventoryScreen";
import { InventoryExport } from "./InventoryExport";
import { ReportsScreen } from "@/features/wms/components/ReportsScreen";
import { SettingsScreen } from "@/features/wms/components/SettingsScreen";
import type { RootState } from "@/stores/store";
import { clearNotice, notify, type Section } from "@/stores/workspace.slice";
import { hydrateFromApi } from "@/stores/wms.slice";

const statusTone: Record<WorkStatus, string> = {
  Scheduled: "bg-slate-100 text-slate-600", "QC pending": "bg-amber-100 text-amber-800", "Ready to put away": "bg-brand-100 text-brand-800",
  Reserved: "bg-blue-100 text-blue-800", Picking: "bg-cyan-100 text-cyan-800", Packed: "bg-indigo-100 text-indigo-800",
  "Put away": "bg-emerald-100 text-emerald-800", "Handed over": "bg-emerald-100 text-emerald-800",
  "Awaiting receipt": "bg-slate-100 text-slate-600", "Physically received": "bg-sky-100 text-sky-800", "QC accepted": "bg-emerald-100 text-emerald-800", "QC hold": "bg-rose-100 text-rose-800", Restocked: "bg-emerald-100 text-emerald-800", Disposed: "bg-slate-100 text-slate-700", Cancelled: "bg-slate-100 text-slate-500",
};

function Status({ value }: { value: WorkStatus }) { return <span className={`rounded-md px-2.5 py-1 text-xs font-semibold ${statusTone[value]}`}>{value}</span>; }
function SectionTitle({ kicker, title, detail }: { kicker: string; title: string; detail: string }) { return <div><p className="text-xs font-bold tracking-[.14em] text-brand-700">{kicker}</p><h1 className="mt-2 text-3xl font-semibold text-[var(--ink)]">{title}</h1><p className="mt-2 text-sm text-[#475569]">{detail}</p></div>; }

function WorkTable({ items, onSelect }: { items: WorkItem[]; onSelect: (item: WorkItem) => void }) {
  const [term, setTerm] = useState("");
  const rows = items.filter(item => `${item.id} ${item.reference} ${item.partner}`.toLowerCase().includes(term.toLowerCase()));
  return <section className="rounded-xl border border-slate-200 bg-white"><div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-5 py-4"><h2 className="font-semibold">Danh sách công việc</h2><label className="flex items-center gap-2 rounded-lg border border-slate-200 px-3 py-2 text-sm"><Search size={16} className="text-slate-400" /><input value={term} onChange={event => setTerm(event.target.value)} placeholder="Tìm mã, chứng từ, đối tác" className="w-52 outline-none" /></label></div><div className="overflow-x-auto"><table className="w-full min-w-[830px] text-left text-sm"><thead className="bg-slate-50 text-xs uppercase tracking-wide text-slate-500"><tr>{["Mã", "Loại", "Chứng từ", "Trạng thái", "Vị trí", "Phụ trách", "Cập nhật"].map(head => <th className="px-5 py-3 font-semibold" key={head}>{head}</th>)}</tr></thead><tbody>{rows.map(item => <tr onClick={() => onSelect(item)} className="cursor-pointer border-t border-slate-100 hover:bg-brand-50/40" key={item.id}><td className="px-5 py-4 font-semibold text-brand-700">{item.id}</td><td className="px-5 py-4">{item.kind}</td><td className="px-5 py-4"><p>{item.reference}</p><p className="mt-1 text-xs text-slate-500">{item.partner}</p></td><td className="px-5 py-4"><Status value={item.status} /></td><td className="px-5 py-4">{item.location}</td><td className="px-5 py-4">{item.owner}</td><td className="px-5 py-4 text-slate-500">{item.updatedAt}</td></tr>)}</tbody></table></div></section>;
}

function DetailPanel({ item, close }: { item: WorkItem; close: () => void }) {
  const dispatch = useDispatch();
  const action = item.kind === "RMA" ? item.status === "Awaiting receipt" ? "Xác nhận nhận vật lý" : item.status === "QC hold" ? "Gửi duyệt định đoạt" : "Mở hồ sơ RMA" : item.kind === "Receipt" ? item.status === "QC pending" ? "Xác nhận QC" : "Mở phiếu nhận" : item.status === "Reserved" ? "Bắt đầu pick" : "Xác nhận đóng gói";
  return <aside className="w-full border-l border-slate-200 bg-white p-6 xl:w-[380px]"><div className="flex items-start justify-between"><div><p className="text-xs font-bold tracking-[.14em] text-brand-700">{item.kind.toUpperCase()}</p><h2 className="mt-2 text-2xl font-semibold">{item.id}</h2></div><button onClick={close} className="text-slate-400 hover:text-slate-700">×</button></div><div className="mt-6 space-y-4 text-sm"><div className="rounded-lg bg-slate-50 p-4"><p className="text-slate-500">Trạng thái</p><div className="mt-2"><Status value={item.status} /></div></div><Info label="Chứng từ" value={item.reference} /><Info label="Đối tác / kênh" value={item.partner} /><Info label="Số lượng" value={item.quantity === null ? "Chưa khóa lượt đếm" : `${item.quantity} đơn vị`} /><Info label="Vị trí" value={item.location} /><Info label="Ghi chú" value={item.note} /></div><div className="mt-8 rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-900"><b>Hard control:</b> chỉ cho phép chuyển trạng thái sau khi có quét mã/bằng chứng hợp lệ. Bản prototype mô phỏng hành vi này.</div><button onClick={() => { dispatch(notify(`${action}: ${item.id} đã được ghi nhận trong prototype.`)); close(); }} className="mt-6 w-full rounded-lg bg-brand-700 px-4 py-3 text-sm font-semibold text-white hover:bg-brand-800">{action}</button></aside>;
}
function Info({ label, value }: { label: string; value: string }) { return <div><p className="text-xs uppercase tracking-wide text-slate-400">{label}</p><p className="mt-1 font-medium text-slate-700">{value}</p></div>; }

function Overview({items,onOpen,onRecord}:{items:WorkItem[];onOpen:(section:Section)=>void;onRecord:(item:WorkItem)=>void}){
 const done=(item:WorkItem)=>item.completed??["Put away","Handed over","Restocked","Disposed","Cancelled"].includes(item.status);
 const cards:{title:string;kind:WorkItem["kind"];section:Section;caption:string;steps:[string,WorkStatus[]][]}[]=[
  {title:"Phiếu nhập kho",kind:"Receipt",section:"receipts",caption:"Nhận hàng, QC và cất hàng",steps:[["Chờ nhận",["Scheduled"]],["Đang QC",["QC pending"]],["Chờ cất",["Ready to put away"]],["Giữ cách ly",["QC hold"]]]},
  {title:"Lệnh giao hàng",kind:"Pick",section:"operations",caption:"Giữ tồn, soạn và bàn giao",steps:[["Đã giữ",["Reserved"]],["Đang soạn",["Picking"]],["Đã đóng gói",["Packed"]]]},
  {title:"Sửa chữa & RMA",kind:"RMA",section:"rma",caption:"Nhận hoàn, QC và định đoạt",steps:[["Chờ nhận",["Awaiting receipt"]],["Chờ QC",["Physically received"]],["QC đạt",["QC accepted"]],["Giữ cách ly",["QC hold"]]]}
 ];
 const attention=items.filter(x=>!done(x)&&(x.serialIssue||x.status==="QC hold"));
 return <><div className="flex flex-wrap items-center justify-between gap-4"><SectionTitle kicker="TỔNG QUAN TỒN KHO" title="Tổng quan tồn kho" detail="Số liệu thực trong kho, chỉ gồm các chức năng tài khoản được cấp."/>{accessCan("inventory")&&<InventoryExport/>}</div>{!cards.some(card=>accessCan(card.section==="operations"?"deliveries":card.section))&&<p className="mt-5 rounded border border-slate-200 bg-white p-4 text-sm">Admin chưa cấp quyền xem phiếu nhập, xuất hoặc hàng hoàn. Chọn mục được cấp trong menu để xem dữ liệu.</p>}<div className="mt-7 grid gap-5 xl:grid-cols-3">{cards.filter(card=>accessCan(card.section==="operations"?"deliveries":card.section)).map(card=>{const rows=items.filter(x=>x.kind===card.kind),open=rows.filter(x=>!done(x)),total=Math.max(1,rows.length);return <button key={card.kind} onClick={()=>onOpen(card.section)} className="rounded-xl border border-slate-200 bg-white p-5 text-left shadow-sm transition hover:border-brand-500 hover:shadow-md"><h2 className="text-xl font-semibold text-brand-700">{card.title}</h2><p className="mt-3 text-sm text-slate-600"><b className="text-lg text-brand-700">{open.length}</b> đang mở · {card.caption}</p><dl className="mt-6 space-y-3">{[...card.steps.map(([label,statuses])=>[label,open.filter(x=>statuses.includes(x.status)).length] as [string,number]),["Đã khép hồ sơ",rows.length-open.length] as [string,number]].map(([label,count])=><div key={label}><div className="mb-1 flex justify-between gap-3 text-sm"><dt>{label}</dt><dd>{count}</dd></div><div className="h-2 rounded bg-slate-100"><span className="block h-2 rounded bg-brand-500" style={{width:`${count/total*100}%`}}/></div></div>)}</dl><p className="mt-5 text-sm font-semibold text-brand-700">Xem chứng từ →</p></button>;})}</div><section className="mt-7 rounded-xl border border-slate-200 bg-white p-5"><h2 className="font-semibold">Hồ sơ cần chú ý</h2>{attention.length?<div className="mt-4 grid gap-3 md:grid-cols-2">{attention.slice(0,8).map(item=><button key={item.apiId??item.id} onClick={()=>onRecord(item)} className="rounded border border-rose-200 bg-rose-50 p-3 text-left text-sm text-rose-800"><b><AlertTriangle className="mr-2 inline" size={16}/>{item.id}</b><p className="mt-2 break-words">{item.serialIssue||"Hàng đang cách ly, chờ xử lý có chứng cứ."}</p></button>)}</div>:<p className="mt-4 text-sm text-slate-500">Không có hồ sơ giữ cách ly cần chú ý.</p>}</section></>;
}

const routes: Record<Section, string> = { overview: "/", receipts: "/receipts", operations: "/deliveries", inventory: "/inventory", rma: "/rma", reports: "/reports", configuration: "/settings" };

export function WmsWorkspace({ section, recordId, inventoryQuery }: { section: Section; recordId?: string; inventoryQuery?: string }) {
  const [mounted, setMounted] = useState(false); const router = useRouter(); const dispatch = useDispatch(); const notice = useSelector((state: RootState) => state.workspace.notice);
  const dashboard = useQuery({ queryKey: ["wms-dashboard"], queryFn: wmsService.dashboard, retry: false });
  useEffect(() => { const timer = window.setTimeout(() => setMounted(true), 0); return () => window.clearTimeout(timer); }, []);
  useEffect(() => { if (dashboard.data) dispatch(hydrateFromApi(dashboard.data)); }, [dashboard.data, dashboard.dataUpdatedAt, dispatch]);
  const [selected, setSelected] = useState<WorkItem | null>(null); const { workItems: items, stockRows, dataStatus } = useSelector((state: RootState) => state.wms);
  const content = useMemo(() => {
    if (section === "overview") return <Overview items={items ?? []} onOpen={nextSection => router.push(routes[nextSection])} onRecord={item=>router.push(`${item.kind==="Receipt"?"/receipts":item.kind==="Pick"?"/deliveries":"/rma"}/${encodeURIComponent(item.id)}`)} />;
    if (section === "inventory") return <InventoryScreen key={inventoryQuery} rows={stockRows} initialQuery={inventoryQuery} />;
    if (section === "receipts") return <OperationScreen kind="receipt" initialId={recordId} items={items.filter(item => item.kind === "Receipt")} />;
    if (section === "operations") return <OperationScreen kind="delivery" initialId={recordId} items={items.filter(item => item.kind === "Pick")} />;
    if (section === "rma") return <RmaScreen initialId={recordId} items={items.filter(item => item.kind === "RMA")} />;
    if (section === "reports") return <ReportsScreen />;
    if (section === "configuration") return <SettingsScreen />;
    return <Placeholder section={section} />;
  }, [inventoryQuery, items, recordId, router, section, stockRows]);
  if (dashboard.isError || dataStatus === "error") return <div role="alert" className="rounded-lg border border-rose-200 bg-rose-50 p-4 text-rose-800">Không tải được dữ liệu kho. Các thao tác và xuất báo cáo tạm khóa.<button className="ml-3 underline" onClick={() => { void dashboard.refetch(); }}>Thử lại</button></div>;
  if (!mounted || dashboard.isPending || dataStatus !== "ready") return <div className="animate-pulse space-y-4" role="status" aria-label="Đang tải dữ liệu kho"><div className="h-8 w-64 rounded-md bg-slate-200" /><div className="grid gap-4 md:grid-cols-3">{[1, 2, 3].map(item => <div key={item} className="h-64 rounded-xl bg-slate-200" />)}</div><span className="sr-only">Đang tải dữ liệu kho…</span></div>;
  const noticeError = notice.startsWith("Lỗi:");
  return <>{notice && <div className={`mb-5 flex items-center justify-between rounded-lg border px-4 py-3 text-sm ${noticeError ? "border-rose-200 bg-rose-50 text-rose-800" : "border-emerald-200 bg-emerald-50 text-emerald-900"}`}><span><CheckCircle2 className="mr-2 inline" size={17} />{notice}</span><button onClick={() => dispatch(clearNotice())}>×</button></div>}<div className="flex gap-7"><div className="min-w-0 flex-1">{content}</div>{selected && <DetailPanel item={selected} close={() => setSelected(null)} />}</div></>;
}

function WorkArea({ kicker, title, detail, items, onSelect }: { kicker: string; title: string; detail: string; items: WorkItem[]; onSelect: (item: WorkItem) => void }) { return <><SectionTitle kicker={kicker} title={title} detail={detail} /><div className="mt-7"><WorkTable items={items} onSelect={onSelect} /></div></>; }
function Inventory() { const { data } = useQuery({ queryKey: ["wms-dashboard"], queryFn: wmsService.dashboard }); return <><SectionTitle kicker="WMS / INVENTORY" title="Tổng quan tồn kho" detail="ATP = tồn bán được - phần giữ chỗ - buffer. Hàng quarantine không được bán." /><section className="mt-7 overflow-x-auto rounded-xl border border-slate-200 bg-white"><table className="w-full min-w-[800px] text-left text-sm"><thead className="bg-slate-50 text-xs uppercase tracking-wide text-slate-500"><tr>{["SKU", "Sản phẩm", "Vị trí", "On hand", "Đã giữ", "Quarantine", "Reorder"].map(head => <th className="px-5 py-3" key={head}>{head}</th>)}</tr></thead><tbody>{(data?.stockRows ?? []).map(row => <tr className="border-t border-slate-100" key={row.sku}><td className="px-5 py-4 font-semibold text-brand-700">{row.sku}</td><td className="px-5 py-4">{row.product}</td><td className="px-5 py-4">{row.location}</td><td className="px-5 py-4">{row.onHand}</td><td className="px-5 py-4">{row.reserved}</td><td className="px-5 py-4 text-rose-700">{row.quarantine}</td><td className="px-5 py-4">{row.reorder}</td></tr>)}</tbody></table></section></>; }
function Placeholder({ section }: { section: Section }) { const labels: Record<string, [string, string]> = { reports: ["Báo cáo vận hành", "KPI SLA, tồn theo vị trí và ageing RMA sẽ được bổ sung khi bạn gửi màn hình tham chiếu."], configuration: ["Cấu hình kho", "Vị trí, loại vận hành và policy tồn sẽ được triển khai ở bước cấu hình tiếp theo."] }; const [title, detail] = labels[section]; return <><SectionTitle kicker={`WMS / ${section.toUpperCase()}`} title={title} detail={detail} /><div className="mt-7 rounded-xl border border-dashed border-slate-300 bg-white p-10 text-center text-slate-500"><Archive className="mx-auto mb-3 text-slate-400" size={34} />Màn hình nền tảng đã sẵn sàng để mở rộng.</div></>; }
