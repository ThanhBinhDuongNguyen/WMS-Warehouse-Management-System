import AccessShell from "../access/AccessShell";
import type { Metadata } from "next";
import "@/styles/globals.css";
import { Providers } from "./providers";
import { WmsSessionGate } from "@/features/wms/components/WmsSession";
import { MainLayout } from "@/layouts/MainLayout";

export const metadata: Metadata = {
  icons: { icon: "/favicon.svg" },
  title: "NexusOMS WMS & RMA",
  description: "Warehouse Management System and return workflow prototype",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return <html lang="vi"><body><AccessShell><Providers><WmsSessionGate><MainLayout>{children}</MainLayout></WmsSessionGate></Providers></AccessShell></body></html>;
}
