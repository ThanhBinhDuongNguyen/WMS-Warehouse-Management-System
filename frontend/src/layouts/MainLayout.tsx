"use client";
import { trapDialogFocus } from "@/lib/dialog-focus";
import { useRef, useState, type ReactNode } from "react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { BarChart3, Boxes, ChevronLeft, ChevronRight, FileInput, Menu, PackageCheck, Search, Settings, Truck, Wrench, X } from "lucide-react";
const navigation = [
  { href: "/", label: "Tổng quan", icon: Boxes },
  { href: "/receipts", label: "Phiếu nhập kho", icon: FileInput },
  { href: "/deliveries", label: "Lệnh giao hàng", icon: Truck },
  { href: "/rma", label: "Sửa chữa & RMA", icon: Wrench },
  { href: "/inventory", label: "Sản phẩm & tồn kho", icon: PackageCheck },
  { href: "/reports", label: "Báo cáo", icon: BarChart3 },
  { href: "/settings", label: "Cấu hình", icon: Settings },
];
export function MainLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  const [collapsed, setCollapsed] = useState(false);
  const drawer = useRef<HTMLDialogElement>(null);
  const nav = (mobile = false) => <nav className="wms-navigation" aria-label={mobile ? "Điều hướng di động" : "Điều hướng chính"}>
    {navigation.map(({ href, label, icon: Icon }) => <Link key={href} href={href} aria-label={label} title={collapsed && !mobile ? label : undefined}
      aria-current={(href === "/" ? pathname === "/" : pathname.startsWith(href)) ? "page" : undefined}
      onClick={() => drawer.current?.close()}><Icon size={20} strokeWidth={1.75} /><span className={collapsed && !mobile ? "sr-only" : ""}>{label}</span></Link>)}
  </nav>;
  return <div className={`wms-shell ${collapsed ? "is-collapsed" : ""}`}>
    <a href="#main-content" className="nexus-skip">Đến nội dung chính</a>
    <aside className="wms-sidebar">
      <div className="nexus-brand"><span className="nexus-brand-mark">N</span><span className={collapsed ? "sr-only" : "nexus-brand-copy"}>NexusOMS<small>Kho & hàng hoàn</small></span></div>
      {nav()}
      <div className="nexus-sidebar-footer"><button onClick={() => setCollapsed(!collapsed)} aria-label={collapsed ? "Mở sidebar" : "Thu gọn sidebar"} aria-expanded={!collapsed}>{collapsed ? <ChevronRight size={18} /> : <ChevronLeft size={18} />}<span className={collapsed ? "sr-only" : ""}>Thu gọn menu</span></button></div>
    </aside>
    <div className="wms-column">
      <header className="wms-topbar">
        <button className="nexus-icon-button wms-mobile-toggle" aria-label="Mở menu điều hướng" onClick={() => drawer.current?.showModal()}><Menu size={20} /></button>
        <label><Search size={18} /><input aria-label="Tìm kiếm trong kho" placeholder="Tìm chứng từ, SKU, đối tác..." /></label>
        <div className="wms-topbar-actions"><button className="h-10 rounded-md border border-line bg-surface px-3 text-sm text-brand-700">Kho HCM-01</button><span className="grid h-9 w-9 place-items-center rounded-md bg-brand-50 text-sm font-semibold text-brand-700" aria-label="Tài khoản Thanh Bình">TB</span></div>
      </header>
      <main id="main-content" tabIndex={-1} className="wms-main">{children}</main>
    </div>
    <dialog onKeyDown={trapDialogFocus} ref={drawer} className="nexus-drawer" aria-label="Menu điều hướng" onClick={event => { if (event.target === drawer.current) drawer.current.close(); }}>
      <div className="nexus-drawer-heading"><span className="nexus-brand-copy">NexusOMS<small>Kho & hàng hoàn</small></span><button aria-label="Đóng menu điều hướng" onClick={() => drawer.current?.close()}><X size={20} /></button></div>
      {nav(true)}
    </dialog>
  </div>;
}
