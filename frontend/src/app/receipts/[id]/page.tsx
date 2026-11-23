import { WmsWorkspace } from "@/features/wms/components/WmsWorkspace";
export default async function ReceiptDetailPage({ params }: { params: Promise<{ id: string }> }) { const { id } = await params; return <WmsWorkspace section="receipts" recordId={decodeURIComponent(id)} />; }
