"use client";

import { useQuery } from "@tanstack/react-query";
import { useDispatch, useSelector } from "react-redux";
import { useEffect, useMemo, useState } from "react";
import { useRouter } from "next/navigation";
import { AlertTriangle, Archive, CheckCircle2, Clock3, Search } from "lucide-react";
import type { WorkItem, WorkStatus } from "@/features/wms/types/wms";
import { wmsService } from "@/features/wms/api/wms.service";
import { OperationScreen } from "@/features/wms/components/OperationScreen";
import { RmaScreen } from "@/features/wms/components/RmaScreen";
import { InventoryScreen } from "@/features/wms/components/InventoryScreen";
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
  return <aside className="w-full border-l border-slate-200 bg-white p-6 xl:w-[380px]"><div className="flex items-start justify-between"><div><p className="text-xs font-bold tracking-[.14em] text-brand-700">{item.kind.toUpperCase()}</p><h2 className="mt-2 text-2xl font-semibold">{item.id}</h2></div><button onClick={close} className="text-slate-400 hover:text-slate-700">×</button></div><div className="mt-6 space-y-4 text-sm"><div className="rounded-lg bg-slate-50 p-4"><p className="text-slate-500">Trạng thái</p><div className="mt-2"><Status value={item.status} /></div></div><Info label="Chứng từ" value={item.reference} /><Info label="Đối tác / kênh" value={item.partner} /><Info label="Số lượng" value={`${item.quantity} đơn vị`} /><Info label="Vị trí" value={item.location} /><Info label="Ghi chú" value={item.note} /></div><div className="mt-8 rounded-lg border border-amber-200 bg-amber-50 p-4 text-sm text-amber-900"><b>Hard control:</b> chỉ cho phép chuyển trạng thái sau khi có quét mã/bằng chứng hợp lệ. Bản prototype mô phỏng hành vi này.</div><button onClick={() => { dispatch(notify(`${action}: ${item.id} đã được ghi nhận trong prototype.`)); close(); }} className="mt-6 w-full rounded-lg bg-brand-700 px-4 py-3 text-sm font-semibold text-white hover:bg-brand-800">{action}</button></aside>;
}
function Info({ label, value }: { label: string; value: string }) { return <div><p className="text-xs uppercase tracking-wide text-slate-400">{label}</p><p className="mt-1 font-medium text-slate-700">{value}</p></div>; }

function Overview({ items, onOpen }: { items: WorkItem[]; onOpen: (section: Section) => void }) {
  const receiptPending = items.filter(item => item.kind === "Receipt" && item.status === "QC pending").length;
  const pickOpen = items.filter(item => item.kind === "Pick" && ["Reserved", "Picking"].includes(item.status)).length;
  const rmaOpen = items.filter(item => item.kind === "RMA" && item.status !== "Restocked").length;
  const cards: { title: string; count: number; section: Section; bars: number[]; caption: string }[] = [{ title: "Phiếu nhập kho", count: receiptPending, section: "receipts", bars: [42, 78, 54, 54, 78, 54], caption: "Nhận hàng, QC và put-away" }, { title: "Lệnh giao hàng", count: pickOpen, section: "operations", bars: [78, 24, 24, 54, 54, 43], caption: "Pick, pack và bàn giao" }, { title: "Sửa chữa & RMA", count: rmaOpen, section: "rma", bars: [68, 78, 48, 20, 38, 60], caption: "Hàng hoàn, sửa chữa và QC" }];
  return <><div className="flex flex-wrap items-center justify-between gap-4"><SectionTitle kicker="TỔNG QUAN TỒN KHO" title="Tổng quan tồn kho" detail="Theo dõi các hoạt động vận hành tại Kho HCM-01." /><button className="rounded-md border border-[var(--line)] bg-white px-3 py-2 text-sm text-[#334155]">⋮ Xuất</button></div><div className="mt-7 grid gap-5 xl:grid-cols-3">{cards.map(card => <button key={card.title} onClick={() => onOpen(card.section)} className="group min-h-72 rounded-lg border border-[var(--line)] bg-white p-5 text-left shadow-sm transition hover:-translate-y-0.5 hover:border-[var(--focus)] hover:shadow-md"><h2 className="text-xl font-semibold text-brand-700">{card.title}</h2><div className="mt-5 flex items-center gap-3"><span className="rounded-md bg-[var(--brand)] px-3 py-2 text-sm font-semibold text-white">{card.count} Mở</span><span className="text-sm text-[#64748b]">{card.caption}</span></div><div className="mt-10 flex h-32 items-end gap-5 border-b border-[var(--line)] px-1">{card.bars.map((height, index) => <span key={index} style={{ height: `${height}%` }} className="w-full max-w-16 bg-[#dbe1ea] transition group-hover:bg-[#a7b2c3]" />)}</div><p className="mt-4 flex items-center justify-between text-sm text-[#64748b]">Xem chứng từ <span className="text-brand-700">→</span></p></button>)}</div><section className="mt-7 rounded-lg border border-[var(--line)] bg-white p-5 shadow-sm"><h2 className="font-semibold text-[var(--ink)]">Cần chú ý</h2><div className="mt-4 grid gap-3 md:grid-cols-3"><p className="rounded border border-rose-200 bg-rose-50 p-3 text-sm text-rose-800"><AlertTriangle className="mr-2 inline" size={16} />RMA-018 sai serial, đang cách ly.</p><p className="rounded border border-sky-200 bg-sky-50 p-3 text-sm text-sky-800"><Clock3 className="mr-2 inline" size={16} />PICK/00412 hạn bàn giao lúc 11:00.</p><p className="rounded border border-teal-200 bg-teal-50 p-3 text-sm text-teal-800">IN/00049 đã xác nhận lịch nhận hàng.</p></div></section></>;
}

const routes: Record<Section, string> = { overview: "/", receipts: "/receipts", operations: "/deliveries", inventory: "/inventory", rma: "/rma", reports: "/reports", configuration: "/settings" };

export function WmsWorkspace({ section, recordId, inventoryQuery }: { section: Section; recordId?: string; inventoryQuery?: string }) {
  const [mounted, setMounted] = useState(false); const router = useRouter(); const dispatch = useDispatch(); const notice = useSelector((state: RootState) => state.workspace.notice);
  const dashboard = useQuery({ queryKey: ["wms-dashboard"], queryFn: wmsService.dashboard, retry: false });
  useEffect(() => { const timer = window.setTimeout(() => setMounted(true), 0); return () => window.clearTimeout(timer); }, []);
  useEffect(() => { if (dashboard.data) dispatch(hydrateFromApi(dashboard.data)); }, [dashboard.data, dispatch]);
  const [selected, setSelected] = useState<WorkItem | null>(null); const { workItems: items, stockRows } = useSelector((state: RootState) => state.wms);
  const content = useMemo(() => {
    if (section === "overview") return <Overview items={items ?? []} onOpen={nextSection => router.push(routes[nextSection])} />;
    if (section === "inventory") return <InventoryScreen key={inventoryQuery} rows={stockRows} initialQuery={inventoryQuery} />;
    if (section === "receipts") return <OperationScreen kind="receipt" initialId={recordId} items={items.filter(item => item.kind === "Receipt")} />;
    if (section === "operations") return <OperationScreen kind="delivery" initialId={recordId} items={items.filter(item => item.kind === "Pick")} />;
    if (section === "rma") return <RmaScreen initialId={recordId} items={items.filter(item => item.kind === "RMA")} />;
    if (section === "reports") return <ReportsScreen />;
    if (section === "configuration") return <SettingsScreen />;
    return <Placeholder section={section} />;
  }, [inventoryQuery, items, recordId, router, section, stockRows]);
  if (!mounted) return <div className="animate-pulse space-y-4" role="status" aria-label="Đang tải dữ liệu kho"><div className="h-8 w-64 rounded-md bg-slate-200" /><div className="grid gap-4 md:grid-cols-3">{[1, 2, 3].map(item => <div key={item} className="h-64 rounded-xl bg-slate-200" />)}</div><span className="sr-only">Đang tải dữ liệu kho…</span></div>;
  const noticeError = notice.startsWith("Lỗi:");
  return <>{dashboard.isError && <div className="mb-5 rounded-lg border border-rose-200 bg-rose-50 px-4 py-3 text-sm text-rose-800">Không kết nối được hệ thống kho. Kiểm tra kết nối và tải lại trang để thử lại.</div>}{notice && <div className={`mb-5 flex items-center justify-between rounded-lg border px-4 py-3 text-sm ${noticeError ? "border-rose-200 bg-rose-50 text-rose-800" : "border-emerald-200 bg-emerald-50 text-emerald-900"}`}><span><CheckCircle2 className="mr-2 inline" size={17} />{notice}</span><button onClick={() => dispatch(clearNotice())}>×</button></div>}<div className="flex gap-7"><div className="min-w-0 flex-1">{content}</div>{selected && <DetailPanel item={selected} close={() => setSelected(null)} />}</div></>;
}

function WorkArea({ kicker, title, detail, items, onSelect }: { kicker: string; title: string; detail: string; items: WorkItem[]; onSelect: (item: WorkItem) => void }) { return <><SectionTitle kicker={kicker} title={title} detail={detail} /><div className="mt-7"><WorkTable items={items} onSelect={onSelect} /></div></>; }
function Inventory() { const { data } = useQuery({ queryKey: ["wms-dashboard"], queryFn: wmsService.dashboard }); return <><SectionTitle kicker="WMS / INVENTORY" title="Tổng quan tồn kho" detail="ATP = tồn bán được - phần giữ chỗ - buffer. Hàng quarantine không được bán." /><section className="mt-7 overflow-x-auto rounded-xl border border-slate-200 bg-white"><table className="w-full min-w-[800px] text-left text-sm"><thead className="bg-slate-50 text-xs uppercase tracking-wide text-slate-500"><tr>{["SKU", "Sản phẩm", "Vị trí", "On hand", "Đã giữ", "Quarantine", "Reorder"].map(head => <th className="px-5 py-3" key={head}>{head}</th>)}</tr></thead><tbody>{(data?.stockRows ?? []).map(row => <tr className="border-t border-slate-100" key={row.sku}><td className="px-5 py-4 font-semibold text-brand-700">{row.sku}</td><td className="px-5 py-4">{row.product}</td><td className="px-5 py-4">{row.location}</td><td className="px-5 py-4">{row.onHand}</td><td className="px-5 py-4">{row.reserved}</td><td className="px-5 py-4 text-rose-700">{row.quarantine}</td><td className="px-5 py-4">{row.reorder}</td></tr>)}</tbody></table></section></>; }
function Placeholder({ section }: { section: Section }) { const labels: Record<string, [string, string]> = { reports: ["Báo cáo vận hành", "KPI SLA, tồn theo vị trí và ageing RMA sẽ được bổ sung khi bạn gửi màn hình tham chiếu."], configuration: ["Cấu hình kho", "Vị trí, loại vận hành và policy tồn sẽ được triển khai ở bước cấu hình tiếp theo."] }; const [title, detail] = labels[section]; return <><SectionTitle kicker={`WMS / ${section.toUpperCase()}`} title={title} detail={detail} /><div className="mt-7 rounded-xl border border-dashed border-slate-300 bg-white p-10 text-center text-slate-500"><Archive className="mx-auto mb-3 text-slate-400" size={34} />Màn hình nền tảng đã sẵn sàng để mở rộng.</div></>; }
