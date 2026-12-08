import { WmsWorkspace } from "@/features/wms/components/WmsWorkspace";
export default async function InventoryPage({ searchParams }: { searchParams: Promise<{ sku?: string | string[] }> }) {
  const { sku } = await searchParams;
  return <WmsWorkspace section="inventory" inventoryQuery={typeof sku === "string" ? sku : ""} />;
}
