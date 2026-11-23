"use client";

import type { ReactNode } from "react";
import Link from "next/link";
import { usePathname } from "next/navigation";
import { BarChart3, Boxes, FileInput, PackageCheck, Search, Settings, Truck, Wrench } from "lucide-react";

const navigation = [
  { href: "/", label: "Tổng quan", icon: Boxes },
  { href: "/receipts", label: "Phiếu nhập kho", icon: FileInput, group: "HOẠT ĐỘNG" },
  { href: "/deliveries", label: "Lệnh giao hàng", icon: Truck, group: "HOẠT ĐỘNG" },
  { href: "/rma", label: "Sửa chữa & RMA", icon: Wrench, group: "HOẠT ĐỘNG" },
  { href: "/inventory", label: "Sản phẩm & tồn kho", icon: PackageCheck },
  { href: "/reports", label: "Báo cáo", icon: BarChart3 },
  { href: "/settings", label: "Cấu hình", icon: Settings },
];

export function MainLayout({ children }: { children: ReactNode }) {
  const pathname = usePathname();
  return <div className="min-h-screen bg-[#f8fafc] text-[#0f172a]"><aside className="fixed inset-y-0 left-0 z-20 hidden w-64 border-r border-slate-200 bg-white lg:flex lg:flex-col"><div className="flex h-16 items-center gap-3 border-b border-slate-200 px-5"><div className="grid h-8 w-8 place-items-center rounded bg-gradient-to-br from-amber-400 to-fuchsia-600 font-bold text-white">N</div><div><p className="font-semibold">Tồn kho</p><p className="text-xs text-slate-500">NexusOMS</p></div></div><nav className="flex-1 p-3">{navigation.map(entry => { const Icon = entry.icon; const active = entry.href === "/" ? pathname === "/" : pathname.startsWith(entry.href); return <div key={entry.href}>{entry.href === "/receipts" && <p className="mb-2 mt-5 px-3 text-[11px] font-bold tracking-[.16em] text-slate-400">HOẠT ĐỘNG</p>}<Link href={entry.href} className={`mb-1 flex items-center gap-3 rounded-md px-3 py-2.5 text-sm transition ${active ? "bg-violet-100 font-medium text-violet-700" : "text-slate-700 hover:bg-slate-50"}`}><Icon size={17} />{entry.label}</Link></div>; })}</nav><div className="border-t border-slate-200 p-4 text-xs text-slate-500">Kho HCM-01 <span className="float-right text-teal-600">● Online</span></div></aside><div className="lg:pl-64"><header className="app-header sticky top-0 z-10 flex h-16 items-center justify-between border-b px-5"><label className="app-search hidden w-full max-w-xl items-center gap-3 rounded-full border px-4 py-2 text-sm md:flex"><Search size={18} /><input className="w-full outline-none" placeholder="Tìm kiếm chứng từ, SKU, đối tác..." /></label><div className="ml-auto flex items-center gap-3"><button className="warehouse-switch rounded-md border px-3 py-2 text-sm">Kho HCM-01</button><span className="grid h-8 w-8 place-items-center rounded-full bg-rose-500 text-sm font-semibold text-white">TB</span></div></header><main className="min-w-0 p-5 md:p-8">{children}</main></div></div>;
}
