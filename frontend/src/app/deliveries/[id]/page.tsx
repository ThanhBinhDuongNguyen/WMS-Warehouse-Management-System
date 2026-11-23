import { WmsWorkspace } from "@/features/wms/components/WmsWorkspace";
export default async function DeliveryDetailPage({ params }: { params: Promise<{ id: string }> }) { const { id } = await params; return <WmsWorkspace section="operations" recordId={decodeURIComponent(id)} />; }
