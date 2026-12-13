"use client";
import { useEffect,useRef,type ReactNode } from "react";
import { motion,useReducedMotion } from "motion/react";
import { isAxiosError } from "axios";
export const opButton="rounded-lg border border-slate-300 bg-white px-3 py-2 text-sm disabled:opacity-40";
export const opField="mt-1 block w-full rounded border border-slate-300 p-2";
export const datasets={ReceiptPlans:"Kế hoạch nhận",DeliveryPlans:"Kế hoạch giao",ReturnPlans:"Kế hoạch hoàn",Catalog:"Danh mục SKU"};
export type Dataset=keyof typeof datasets;
export const opState=(value:string)=>({Previewed:"Đã xem trước",Ready:"Sẵn sàng",Accepted:"Đã ghi nhận",Committed:"Đã ghi nhận",Partial:"Ghi nhận một phần",Rejected:"Bị từ chối",Duplicate:"Trùng, không ghi thêm",Open:"Mới",Investigating:"Đang điều tra",WaitingExternal:"Chờ bên ngoài",Resolved:"Đã xác minh kết quả",Closed:"Đã đóng",Frozen:"Đã giữ writer",Reconciled:"Đã đối chiếu",Approved:"Đã duyệt",Activated:"Đã chuyển nguồn",Cancelled:"Đã hủy"}[value]??value);
export const opError=(error:unknown)=>isAxiosError<{error?:string}>(error)?error.response?.data?.error??"Không kết nối được API. Giữ nội dung và thử lại.":error instanceof Error?error.message:"Không hoàn tất được thao tác.";
export const localInput=(value:string|number)=>{const d=new Date(value);return new Date(d.getTime()-d.getTimezoneOffset()*60000).toISOString().slice(0,16);};
export function OperationsDialog({title,busy,close,children}:{title:string;busy:boolean;close:()=>void;children:ReactNode}){
 const ref=useRef<HTMLDialogElement>(null),reduced=useReducedMotion();
 useEffect(()=>{const dialog=ref.current!,previous=document.activeElement as HTMLElement|null,overflow=document.body.style.overflow;dialog.showModal();document.body.style.overflow="hidden";return()=>{dialog.close();document.body.style.overflow=overflow;previous?.focus();};},[]);
 return <motion.dialog ref={ref} initial={{opacity:0,y:8}} animate={{opacity:1,y:0}} transition={{duration:reduced?0:.16}} aria-label={title} onCancel={e=>{e.preventDefault();if(!busy)close();}} className="m-auto max-h-[90dvh] w-[calc(100%_-_2rem)] max-w-4xl overflow-y-auto rounded-xl border border-slate-200 bg-white p-5 backdrop:bg-slate-950/40"><div className="mb-5 flex items-start justify-between gap-3"><h2 className="font-semibold">{title}</h2><button className={opButton} disabled={busy} onClick={close}>Đóng</button></div><div className="min-w-0 space-y-4">{children}</div></motion.dialog>;
}
