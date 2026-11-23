import { WmsWorkspace } from "@/features/wms/components/WmsWorkspace";
export default async function RmaDetailPage({ params }: { params: Promise<{ id: string }> }) { const { id } = await params; return <WmsWorkspace section="rma" recordId={decodeURIComponent(id)} />; }
