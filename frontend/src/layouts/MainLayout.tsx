"use client";
import { m } from "motion/react";
import { trapDialogFocus } from "@/lib/dialog-focus";
import { useRef, useState, type ReactNode } from "react";
import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { BarChart3, Boxes, ChevronLeft, ChevronRight, FileInput, Menu, PackageCheck, Search, Settings, Truck, Wrench, X } from "lucide-react";
import { wmsService } from "@/features/wms/api/wms.service";
import { useWmsSession, WmsAccountMenu } from "@/features/wms/components/WmsSession";
const navigation = [
  { href: "/", label: "Tổng quan", icon: Boxes },
  { href: "/receipts", label: "Phiếu nhập kho", icon: FileInput },
  { href: "/deliveries", label: "Lệnh giao hàng", icon: Truck },
  { href: "/rma", label: "Sửa chữa & RMA", icon: Wrench },
  { href: "/inventory", label: "Sản phẩm & tồn kho", icon: PackageCheck },
  { href: "/imports", label: "Nhập dữ liệu", icon: FileInput },
  { href: "/exceptions", label: "Ngoại lệ", icon: Wrench },
  { href: "/sources", label: "Chuyển nguồn", icon: Settings },
  { href: "/reports", label: "Báo cáo", icon: BarChart3 },
  { href: "/settings", label: "Cấu hình", icon: Settings },
];
const workPaths = { Receipt: "/receipts", Pick: "/deliveries", RMA: "/rma" };

function WarehouseSearch() {
  const [input, setInput] = useState("");
  const [query, setQuery] = useState("");
  const dashboard = useQuery({ queryKey: ["wms-dashboard"], queryFn: wmsService.dashboard, retry: false, enabled: Boolean(query) });
  const term = query.toLocaleLowerCase("vi");
  const records = dashboard.data?.workItems.filter(item =>
    [item.id, item.reference, item.partner, item.sku].join(" ").toLocaleLowerCase("vi").includes(term),
  ).slice(0, 6) ?? [];
  const stock = dashboard.data?.stockRows.filter(row =>
    [row.sku, row.product, row.location].join(" ").toLocaleLowerCase("vi").includes(term),
  ).slice(0, 6) ?? [];

  return <div className="relative min-w-0 flex-1">
    <form role="search" className="flex max-w-xl items-center gap-2 text-slate-600" onSubmit={event => { event.preventDefault(); setQuery(input.trim()); }} onKeyDown={event => { if (event.key === "Escape") setQuery(""); }}>
      <button type="submit" className="shrink-0" aria-label="Tìm trong kho"><Search size={18} aria-hidden="true" /></button>
      <input aria-label="Tìm kiếm trong kho" className="min-w-0" value={input} onChange={event => setInput(event.target.value)} placeholder="Tìm chứng từ, SKU, đối tác..." />
    </form>
    {query && <section aria-label="Kết quả tìm kiếm kho" className="absolute left-0 top-full z-20 mt-3 max-h-80 w-full max-w-xl overflow-auto rounded-lg border border-line bg-surface p-3 shadow-lg">
      <div className="flex items-center justify-between gap-3">
        <h2 className="break-all text-sm font-semibold">Kết quả cho “{query}”</h2>
        <button type="button" className="shrink-0 p-1" aria-label="Đóng kết quả tìm kiếm" onClick={() => setQuery("")}><X size={16} /></button>
      </div>
      {dashboard.isError ? <p role="alert" className="mt-2 text-sm text-rose-800">Không tải được dữ liệu kho.</p>
        : dashboard.isPending ? <p role="status" className="mt-2 text-sm">Đang tìm…</p>
        : records.length + stock.length === 0 ? <p role="status" className="mt-2 text-sm">Không tìm thấy chứng từ hoặc SKU.</p>
        : <ul className="mt-2 divide-y divide-slate-100">
          {records.map(item => <li key={item.id}><Link onClick={() => setQuery("")} className="block rounded p-2 text-sm hover:bg-brand-50" href={`${workPaths[item.kind]}/${encodeURIComponent(item.id)}`}><strong>{item.id}</strong> · {item.reference} · {item.partner}</Link></li>)}
          {stock.map(row => <li key={`${row.sku}:${row.location}`}><Link onClick={() => setQuery("")} className="block rounded p-2 text-sm hover:bg-brand-50" href={`/inventory?sku=${encodeURIComponent(row.sku)}`}><strong>{row.sku}</strong> · {row.product} · {row.location}</Link></li>)}
        </ul>}
    </section>}
  </div>;
}

export function MainLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const session=useWmsSession(pathname!=="/login");
  const [collapsed, setCollapsed] = useState(false);
  const drawer = useRef<HTMLDialogElement>(null);
  if (pathname === "/login") return <>{children}</>;
  const nav = (mobile = false) => <nav className="wms-navigation" aria-label={mobile ? "Điều hướng di động" : "Điều hướng chính"}>
    {navigation.filter(x=>x.href!=="/sources"||session.data?.role==="Supervisor").map(({ href, label, icon: Icon }) => <Link key={href} href={href} aria-label={label} title={collapsed && !mobile ? label : undefined}
      aria-current={(href === "/" ? pathname === "/" : pathname.startsWith(href)) ? "page" : undefined}
      onClick={() => drawer.current?.close()}><Icon size={20} strokeWidth={1.75} /><span className={collapsed && !mobile ? "sr-only" : ""}>{label}</span></Link>)}
  </nav>;
  return <div className={`wms-shell ${collapsed ? "is-collapsed" : ""}`}>
    <a href="#main-content" className="nexus-skip">Đến nội dung chính</a>
    <aside className="wms-sidebar">
      <div className="nexus-brand"><span className="nexus-brand-mark"><Boxes size={22} /></span><span className={collapsed ? "sr-only" : "nexus-brand-copy"}>NexusOMS<small>Kho & hàng hoàn</small></span></div>
      {nav()}
      <div className="nexus-sidebar-footer"><button onClick={() => setCollapsed(!collapsed)} aria-label={collapsed ? "Mở sidebar" : "Thu gọn sidebar"} aria-expanded={!collapsed}>{collapsed ? <ChevronRight size={18} /> : <ChevronLeft size={18} />}<span className={collapsed ? "sr-only" : ""}>Thu gọn menu</span></button></div>
    </aside>
    <div className="wms-column">
      <header className="wms-topbar">
        <button className="nexus-icon-button wms-mobile-toggle" aria-label="Mở menu điều hướng" onClick={() => drawer.current?.showModal()}><Menu size={20} /></button>
        <div className="oms-shell-heading"><strong>Kho & hàng hoàn</strong><span>Nhập kho, giao hàng và xử lý RMA</span></div>
        <div className="wms-header-search"><WarehouseSearch /></div>
        <div className="wms-topbar-actions"><span className="hidden rounded border border-line px-2 py-1 text-sm text-brand-700 md:inline">{session.data?.warehouseId==="WH-DEMO"?"Kho HCM-01":session.data?.warehouseId==="WH-B"?"Kho Hà Nội":session.data?.warehouseId??"Kho hiện tại"}</span><WmsAccountMenu /></div>
      </header>
      <m.main key={pathname} initial={{ opacity: 0 }} animate={{ opacity: 1 }} transition={{ duration: 0.18 }} id="main-content" tabIndex={-1} className="wms-main">{children}</m.main>
    </div>
    <dialog onKeyDown={trapDialogFocus} ref={drawer} className="nexus-drawer" aria-label="Menu điều hướng" onClick={event => { if (event.target === drawer.current) drawer.current.close(); }}>
      <div className="nexus-drawer-heading"><span className="nexus-brand-copy">NexusOMS<small>Kho & hàng hoàn</small></span><button aria-label="Đóng menu điều hướng" onClick={() => drawer.current?.close()}><X size={20} /></button></div>
      {nav(true)}
    </dialog>
  </div>;
}
