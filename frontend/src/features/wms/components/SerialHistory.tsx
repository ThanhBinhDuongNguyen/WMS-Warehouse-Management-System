"use client";
import { useQuery } from "@tanstack/react-query";
import { http } from "@/services/http";
import { workError } from "./WorkOrderDetails";
type Source={required:boolean;issue:string|null;serials:string[];scanned:string[];units:Array<{serialKey:string;state:string;location:string;lastDeliveryReference:string|null}>;history:Array<{id:string;serialKey:string;reference:string;action:string;actor:string;detail:string;at:string}>};
const states:Record<string,string>={Receiving:"Đang nhận",InStock:"Trong kho",Reserved:"Giữ cho phiếu xuất",Shipped:"Đã xuất",Quarantined:"Cách ly",Disposed:"Đã xử lý khỏi kho"};
export function SerialHistory({id}:{id:string}){
 const source=useQuery({queryKey:["wms-serial-history",id],queryFn:()=>http.get<Source>(`/wms/work-orders/${id}/serial-history`).then(r=>r.data)});
 if(source.isPending)return <p role="status" className="mt-4 text-sm">Đang kiểm tra chuỗi serial…</p>;
 if(source.isError)return <p role="alert" className="mt-4 text-sm text-red-700">{workError(source.error)}</p>;
 if(!source.data.required&&!source.data.history.length)return null;
 const data=source.data;
 return <section aria-label="Chuỗi serial" className="mt-5 min-w-0 space-y-3 rounded-xl border border-slate-200 bg-white p-5"><div className="flex flex-wrap justify-between gap-3"><h2 className="font-semibold">Chuỗi serial</h2><button type="button" className="rounded border px-3 py-2 text-sm" disabled={source.isFetching} onClick={()=>void source.refetch()}>Tải lại chuỗi serial</button></div>{data.issue&&<p role="alert" className="rounded bg-rose-50 p-3 text-sm text-rose-700">{data.issue}</p>}<p className="text-sm text-slate-500">{data.serials.length} serial khai báo · {data.scanned.length} mã đã quét trên phiếu. Đổi trạng thái và tồn kho được ghi cùng giao dịch.</p><ul className="space-y-2 text-sm">{data.units.map(unit=><li className="break-all rounded bg-slate-50 p-3" key={unit.serialKey}><b>{unit.serialKey}</b> · {states[unit.state]??unit.state} · {unit.location}{unit.lastDeliveryReference&&<p>Đơn xuất gần nhất: {unit.lastDeliveryReference}</p>}</li>)}</ul><details><summary className="cursor-pointer text-sm">Lịch sử nhận / xuất / hoàn ({data.history.length})</summary><ol className="mt-3 space-y-3">{data.history.map(event=><li key={event.id} className="break-words border-t pt-2 text-sm"><b className="break-all">{event.serialKey} · {event.action}</b><p>{event.reference} · {event.actor}</p><p>{event.detail}</p><time className="text-xs text-slate-500" dateTime={event.at}>{new Date(event.at).toLocaleString("vi-VN",{timeZone:"Asia/Ho_Chi_Minh"})}</time></li>)}</ol></details></section>;
}
