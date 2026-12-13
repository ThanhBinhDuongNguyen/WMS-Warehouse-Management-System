"use client";
import { useWmsCan } from "../lib/permissions";
export function InventoryExport(){const can=useWmsCan();const style="rounded border border-slate-300 bg-white px-3 py-2 text-sm font-semibold disabled:opacity-40";return can("wms.reports.export")?<a className={style} href="/api/wms/reports/inventory" download>Xuất CSV tồn kho</a>:<button className={style} disabled>Xuất CSV tồn kho</button>;}
