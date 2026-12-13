"use client";
import {accessCanWrite} from "@/access/AccessShell";

import { useWmsSession, type WmsSessionData } from "@/features/wms/components/WmsSession";

const ROLE_PERMISSIONS: Record<WmsSessionData["role"], Set<string>> = {
  Viewer: new Set(["wms.read", "wms.reports.read"]),
  Operator: new Set([
    "wms.read",
    "wms.reports.read",
    "wms.reports.export",
    "wms.receipts.write",
    "wms.deliveries.write",
    "wms.returns.write",
    "wms.returns.propose",
    "wms.returns.receive",
    "wms.returns.qc",
    "wms.returns.approve",
    "wms.inventory.count",
    "wms.inventory.adjust",
    "wms.replenishments.propose",
  ]),
  Supervisor: new Set([
    "wms.read",
    "wms.reports.read",
    "wms.reports.export",
    "wms.receipts.write",
    "wms.deliveries.write",
    "wms.returns.write",
    "wms.returns.propose",
    "wms.returns.receive",
    "wms.returns.qc",
    "wms.returns.approve",
    "wms.inventory.count",
    "wms.inventory.adjust",
    "wms.inventory.transfer",
    "wms.replenishments.propose",
    "wms.replenishments.approve",
    "wms.policy.write",
  ]),
};

export function useWmsCan() {
  const session = useWmsSession(true);
  const role = session.data?.role;
  return (permission: string) => (role ? ROLE_PERMISSIONS[role].has(permission) && (permission.endsWith(".read")||permission==="wms.read"||accessCanWrite()) : false);
}
