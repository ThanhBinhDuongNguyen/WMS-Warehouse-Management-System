import type { Middleware, UnknownAction } from "@reduxjs/toolkit";
import { wmsService } from "@/features/wms/api/wms.service";
import type { WorkItem } from "@/features/wms/types/wms";
import { hydrateFromApi } from "@/stores/wms.slice";
import { notify } from "@/stores/workspace.slice";

type SyncState = { wms: { workItems: WorkItem[] } };
const refresh = async (dispatch: (action: UnknownAction) => unknown) => { const data = await wmsService.dashboard(); dispatch(hydrateFromApi(data)); };
export const apiSyncMiddleware: Middleware = store => next => action => {
  const result = next(action); if (typeof action !== "object" || action === null || !("type" in action) || !("payload" in action)) return result;
  const typed = action as { type: string; payload: unknown }; const state = store.getState() as SyncState; let request: Promise<unknown> | undefined;
  if (typed.type === "wms/createWorkItem") request = wmsService.createWorkOrder(typed.payload as never);
  if (typed.type === "wms/updateWorkItem") { const item = state.wms.workItems.find(x => x.id === (typed.payload as { id: string }).id); if (item?.apiId) request = wmsService.updateWorkOrder(item); }
  if (typed.type === "wms/transitionWorkItem" || typed.type === "wms/cancelWorkItem") { const data = typed.payload as { id: string; reason?: string }; const item = state.wms.workItems.find(x => x.id === data.id); if (item?.apiId) request = wmsService.transition(item, data.reason); }
  if (typed.type === "wms/verifyScan") { const item = state.wms.workItems.find(x => x.id === (typed.payload as { id: string }).id); if (item?.apiId) request = wmsService.scan(item); }
  if (typed.type === "wms/adjustInventory") { const p = typed.payload as { sku: string; quantity: number; reason: string }; request = wmsService.adjust(p.sku, p.quantity, p.reason); }
  if (typed.type === "wms/countInventory") { const p = typed.payload as { sku: string; counted: number; reason: string }; request = wmsService.count(p.sku, p.counted, p.reason); }
  if (typed.type === "wms/transferStock") { const p = typed.payload as { sku: string; from: string; to: string; quantity: number }; request = wmsService.transfer(p.sku, p.from, p.to, p.quantity); }
  if (typed.type === "wms/updateInventoryPolicy") { const p = typed.payload as { safetyBuffer: number; sku?: string; reorder?: number }; request = wmsService.policy(p.safetyBuffer, p.sku, p.reorder); }
  if (typed.type === "wms/createReplenishment") { const p = typed.payload as { sku: string; quantity: number }; request = wmsService.createReplenishment(p.sku, p.quantity); }
  if (typed.type === "wms/submitReplenishment") request = wmsService.submitReplenishment(typed.payload as string);
  if (typed.type === "wms/cancelReplenishment") request = wmsService.cancelReplenishment(typed.payload as string);
  if (request) void request.then(async () => { await refresh(store.dispatch); store.dispatch(notify("Thành công: dữ liệu đã được lưu.")); }).catch(async error => { try { await refresh(store.dispatch); } catch { /* API unavailable: retain visible error only. */ } store.dispatch(notify(`Lỗi: ${error.response?.data?.error ?? "API từ chối thao tác; dữ liệu đã được khôi phục."}`)); });
  return result;
};
