"use client";
import { useWmsCan } from "@/features/wms/lib/permissions";

import { ChevronLeft, ClipboardCheck, PackagePlus, Search, Truck } from "lucide-react";
import { useMemo, useState, type ReactNode } from "react";
import { useDispatch, useSelector } from "react-redux";
import type { ReplenishmentRequest, StockRow } from "@/features/wms/types/wms";
import type { RootState } from "@/stores/store";
import { cancelReplenishment, submitReplenishment, transferStock } from "@/stores/wms.slice";
import { notify } from "@/stores/workspace.slice";
import { InventoryChanges } from "./InventoryChanges";
import { ReplenishmentPlanner } from "./ReplenishmentPlanner";

const stockKey = (row: StockRow) => JSON.stringify([row.sku, row.location]);
const atp = (row: StockRow, buffer: number) => Math.max(0, row.onHand - row.quarantine - row.reserved - buffer);
const date = (value: string) => new Date(value).toLocaleString("vi-VN", { dateStyle: "short", timeStyle: "short" });

export function InventoryScreen({ rows, initialQuery = "" }: { rows: StockRow[]; initialQuery?: string }) {
  const dispatch = useDispatch(); const { safetyBuffer, movements, replenishments } = useSelector((state: RootState) => state.wms);
  const [query, setQuery] = useState(initialQuery); const [selected, setSelected] = useState<StockRow | null>(null); const [mode, setMode] = useState<"adjust" | "transfer" | "count" | null>(null); const [sku, setSku] = useState(rows[0] ? stockKey(rows[0]) : ""); const [qty, setQty] = useState(""); const [reason, setReason] = useState(""); const [serials,setSerials]=useState(""); const [destination, setDestination] = useState("B-01-01"); const [requestOpen, setRequestOpen] = useState(false);
  const filtered = useMemo(() => rows.filter(row => `${row.sku} ${row.product} ${row.location}`.toLowerCase().includes(query.toLowerCase())), [query, rows]);
  const currentSelected = selected ? rows.find(row => row.sku === selected.sku && row.location === selected.location) ?? selected : null;
  const openReplenishments = replenishments;
  const submit = () => { const row = rows.find(value => stockKey(value) === sku); const value = Number(qty); if (!row || !qty.trim() || !Number.isInteger(value) || (mode !== "transfer" && !reason.trim())) return dispatch(notify("Lỗi: cần nhập số lượng và lý do hợp lệ.")); if (mode === "transfer") dispatch(transferStock({ sku: row.sku, from: row.location, to: destination, quantity: value, serials:serials.split(/[\n,;]/).map(x=>x.trim()).filter(Boolean) })); setMode(null); setQty(""); setReason(""); setSerials(""); };
  if (currentSelected) return <><Detail row={currentSelected} buffer={safetyBuffer} movements={movements.filter(move => move.sku === currentSelected.sku && move.location === currentSelected.location)} requests={replenishments.filter(item => item.sku === currentSelected.sku && item.location === currentSelected.location)} back={() => setSelected(null)} onReplenish={() => setRequestOpen(true)} />{requestOpen && <ReplenishmentPlanner row={currentSelected} safetyBuffer={safetyBuffer} close={() => setRequestOpen(false)} />}</>;
  return <section>
    <header className="mb-6 flex flex-wrap items-end justify-between gap-4">
      <div>
        <p className="text-xs font-bold tracking-[.14em] text-brand-700">INVENTORY / ATP / LEDGER</p>
        <h1 className="mt-2 text-3xl font-semibold">Tồn kho</h1>
        <p className="mt-2 text-sm text-slate-600">ATP = tồn bán được − giữ chỗ − buffer. Quarantine không được phân bổ.</p>
      </div>
      <div className="flex flex-wrap gap-2">
        <Action permission="wms.inventory.count" icon={<ClipboardCheck size={16} />} onClick={() => setMode("count")}>Kiểm kê</Action>
        <Action permission="wms.inventory.transfer" icon={<Truck size={16} />} onClick={() => setMode("transfer")}>Điều chuyển</Action>
        <Action permission="wms.inventory.adjust" primary onClick={() => setMode("adjust")}>Điều chỉnh tồn</Action>
      </div>
    </header>
    <InventoryChanges rows={rows} mode={mode === "transfer" ? null : mode} close={() => setMode(null)}/>
    {mode === "transfer" && <Form serials={serials} setSerials={setSerials} mode={mode} rows={rows} sku={sku} qty={qty} reason={reason} destination={destination} setSku={setSku} setQty={setQty} setReason={setReason} setDestination={setDestination} submit={submit} close={() => setMode(null)} />}
    <article className="overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm">
      <div className="border-b border-slate-200 p-4">
        <label className="flex max-w-xl items-center gap-2 rounded-full border border-slate-200 bg-slate-50 px-4 py-2 text-sm">
          <Search size={16} aria-hidden="true" />
          <span className="sr-only">Tìm tồn kho</span>
          <input className="w-full bg-transparent outline-none" value={query} onChange={event => setQuery(event.target.value)} placeholder="Tìm SKU, sản phẩm, vị trí..." />
        </label>
      </div>
      <div className="overflow-x-auto">
        <table className="wms-inventory-table w-full text-left text-sm" aria-label="Tồn kho theo SKU và vị trí">
          <thead className="bg-slate-50 text-xs uppercase tracking-wide text-slate-500">
            <tr>
              <th scope="col" className="wms-inventory-product">SKU / Sản phẩm</th>
              <th scope="col" className="wms-inventory-location">Vị trí</th>
              <th scope="col" className="wms-inventory-desktop">On hand</th>
              <th scope="col" className="wms-inventory-desktop">Giữ chỗ</th>
              <th scope="col" className="wms-inventory-desktop">Quarantine</th>
              <th scope="col" className="wms-inventory-atp"><span className="hidden md:inline">ATP</span><span className="md:hidden">Có thể phân bổ</span></th>
              <th scope="col" className="wms-inventory-desktop">Reorder</th>
            </tr>
          </thead>
          <tbody>
            {filtered.map(row => {
              const available = atp(row, safetyBuffer);
              return <tr key={stockKey(row)} onClick={() => setSelected(row)} className="cursor-pointer border-t border-slate-100 hover:bg-brand-50">
                <td>
                  <button data-row-detail type="button" className="wms-inventory-detail font-bold text-brand-700 hover:underline focus-visible:underline" onClick={event => { event.stopPropagation(); setSelected(row); }}>
                    <span>{row.sku}</span>
                    <span className="mt-1 block text-xs font-normal text-slate-500">{row.product}</span>
                  </button>
                </td>
                <td>{row.location}</td>
                <td className="wms-inventory-desktop">{row.onHand}</td>
                <td className="wms-inventory-desktop text-sky-700">{row.reserved}</td>
                <td className="wms-inventory-desktop text-rose-700">{row.quarantine}</td>
                <td className={`wms-inventory-atp font-semibold ${available <= row.reorder ? "text-rose-700" : "text-emerald-700"}`}>{available}</td>
                <td className="wms-inventory-desktop">{row.reorder}</td>
              </tr>;
            })}
          </tbody>
        </table>
      </div>
    </article>
    <Requests requests={openReplenishments} title="Đề xuất bổ sung và lịch sử" />
  </section>;
}

function Detail({ row, buffer, movements, requests, back, onReplenish }: { row: StockRow; buffer: number; movements: RootState["wms"]["movements"]; requests: ReplenishmentRequest[]; back: () => void; onReplenish: () => void }) { const available = atp(row, buffer); return <section><header className="mb-6 flex flex-wrap items-center justify-between gap-3"><button onClick={back} className="flex items-center gap-2 text-sm text-slate-600"><ChevronLeft size={18} />Quay lại tồn kho</button><Action permission="wms.replenishments.propose" primary icon={<PackagePlus size={16} />} onClick={onReplenish}>Tạo đề xuất bổ sung</Action></header><div className="grid gap-4 sm:grid-cols-2 xl:grid-cols-5">{[["On hand", row.onHand], ["ATP", available], ["Đã giữ", row.reserved], ["Quarantine", row.quarantine], ["Reorder", row.reorder]].map(([label, value]) => <article key={String(label)} className="rounded-xl border border-slate-200 bg-white p-4"><p className="text-xs font-bold uppercase text-slate-500">{label}</p><p className="mt-2 text-2xl font-semibold">{value}</p></article>)}</div><div className="mt-6 grid gap-6 xl:grid-cols-[minmax(0,1fr)_320px]"><article className="overflow-hidden rounded-xl border border-slate-200 bg-white"><div className="p-6"><p className="text-sm text-teal-700">SKU {row.sku} · {row.location}</p><h1 className="mt-2 text-3xl font-semibold">{row.product}</h1></div><div className="border-y border-slate-200 bg-slate-50 px-6 py-3 text-sm font-semibold">Sổ cái tồn kho</div><table className="w-full text-left text-sm"><thead className="text-slate-500"><tr>{["Thời điểm", "Loại", "Tham chiếu", "Vị trí", "± Số lượng"].map(name => <th className="px-5 py-3" key={name}>{name}</th>)}</tr></thead><tbody>{movements.length ? movements.map(move => <tr key={move.id} className="border-t border-slate-100"><td className="px-5 py-3">{move.at}</td><td className="px-5 py-3">{move.type}</td><td className="px-5 py-3 text-brand-700">{move.reference}</td><td className="px-5 py-3">{move.location}</td><td className={`px-5 py-3 font-semibold ${move.quantity >= 0 ? "text-emerald-700" : "text-rose-700"}`}>{move.quantity > 0 ? "+" : ""}{move.quantity}</td></tr>) : <tr><td colSpan={5} className="px-5 py-10 text-center text-slate-500">Chưa có giao dịch mới trong phiên prototype.</td></tr>}</tbody></table></article><aside className="space-y-5"><div className="rounded-xl border border-slate-200 bg-white p-5"><h2 className="font-semibold">Quy tắc tồn</h2><p className="mt-4 text-sm text-slate-600">Safety buffer: <b>{buffer}</b></p><p className="mt-3 text-sm text-slate-600">Quarantine không tính vào ATP.</p></div><Requests requests={requests} title="Đề xuất của SKU này" /></aside></div></section>; }
function Requests({ requests, title }: { requests: ReplenishmentRequest[]; title: string }) { const can = useWmsCan(); const dispatch = useDispatch(); const [pending, setPending] = useState<string | null>(null); const act = async (id: string, submit: boolean) => { if (pending) return; setPending(id); try { await dispatch(submit ? submitReplenishment(id) : cancelReplenishment(id)); } finally { setPending(null); } }; return <section className="mt-6 overflow-hidden rounded-xl border border-slate-200 bg-white shadow-sm"><div className="flex items-center justify-between border-b border-slate-200 px-5 py-4"><h2 className="font-semibold">{title}</h2><span className="rounded-full bg-brand-100 px-2 py-1 text-xs font-semibold text-brand-700">{requests.length}</span></div>{requests.length ? <div className="divide-y divide-slate-100">{requests.map(item => <div key={item.id} className="flex flex-wrap items-center justify-between gap-3 px-5 py-4 text-sm"><div><b className="text-brand-700">{item.sku}</b><p className="mt-1 text-slate-500">{item.location} · tạo bởi {item.requestedBy} · {date(item.createdAt)}</p>{item.receiptCode && <a className="mt-2 inline-block font-semibold text-brand-700 underline" href={`/receipts/${encodeURIComponent(item.receiptCode)}`}>Mở {item.receiptCode}</a>}</div><div className="text-right"><b>{item.quantity} đơn vị</b><p className={`mt-1 text-xs font-semibold ${item.status === "Draft" ? "text-amber-700" : item.status === "Submitted" ? "text-sky-700" : "text-slate-600"}`}>{{ Draft: "Nháp", Submitted: "Chờ nhập hàng", Closed: "Đã nhập đủ", Cancelled: "Đã hủy" }[item.status]}</p>{item.status === "Draft" && <div className="mt-2 flex justify-end gap-2"><button disabled={pending !== null || !can("wms.replenishments.propose")} onClick={() => void act(item.id, false)} className="rounded border border-rose-200 px-2 py-1 text-xs font-semibold text-rose-700">Hủy</button><button disabled={pending !== null || !can("wms.replenishments.approve")} onClick={() => void act(item.id, true)} className="rounded bg-brand-700 px-2 py-1 text-xs font-semibold text-white">{pending === item.id ? "Đang xử lý…" : "Xác nhận gửi mua"}</button></div>}</div></div>)}</div> : <p className="px-5 py-6 text-sm text-slate-500">Chưa có đề xuất bổ sung.</p>}</section>; }
function Form({ serials, setSerials, mode, rows, sku, qty, reason, destination, setSku, setQty, setReason, setDestination, submit, close }: { serials:string; setSerials:(value:string)=>void; mode: string; rows: StockRow[]; sku: string; qty: string; reason: string; destination: string; setSku: (value: string) => void; setQty: (value: string) => void; setReason: (value: string) => void; setDestination: (value: string) => void; submit: () => void; close: () => void }) { return <div className="mb-5 grid gap-3 rounded-xl border border-brand-200 bg-brand-50 p-4 md:grid-cols-5"><select value={sku} onChange={e => setSku(e.target.value)}>{rows.map(row => <option key={stockKey(row)} value={stockKey(row)}>{row.sku} · {row.location}</option>)}</select><input type="number" value={qty} onChange={e => setQty(e.target.value)} placeholder={mode === "count" ? "Số đếm thực tế" : "Số lượng"} />{mode === "transfer" ? <input value={destination} onChange={e => setDestination(e.target.value)} placeholder="Vị trí đích" /> : <input value={reason} onChange={e => setReason(e.target.value)} placeholder="Lý do bắt buộc" />}<label className="text-sm md:col-span-5">Serial thực chuyển (nếu SKU quản lý serial)<textarea value={serials} onChange={e=>setSerials(e.target.value)} className="mt-1 block w-full" placeholder="Mỗi mã một dòng"/></label><button onClick={submit} className="rounded bg-brand-700 px-4 py-2 text-sm font-semibold text-white">Ghi nhận</button><button onClick={close} className="rounded border border-brand-200 px-3 py-2 text-sm">Đóng</button></div>; }
function Action({ children, icon, primary, onClick, permission }: { permission:string; children: ReactNode; icon?: ReactNode; primary?: boolean; onClick: () => void }) { const can = useWmsCan(); return <button disabled={!can(permission)} title={!can(permission)?"Chưa được cấp quyền":undefined} onClick={onClick} className={`flex items-center gap-2 rounded-md px-4 py-2.5 text-sm font-semibold ${primary ? "bg-brand-700 text-white" : "border border-slate-200 bg-white text-slate-700"}`}>{icon}{children}</button>; }
