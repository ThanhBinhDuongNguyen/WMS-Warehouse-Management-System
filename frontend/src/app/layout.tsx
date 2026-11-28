import type { Metadata } from "next";
import "@/styles/globals.css";
import { Providers } from "./providers";
import { MainLayout } from "@/layouts/MainLayout";

export const metadata: Metadata = {
  icons: { icon: "/favicon.svg" },
  title: "NexusOMS WMS & RMA",
  description: "Warehouse Management System and return workflow prototype",
};

export default function RootLayout({ children }: Readonly<{ children: React.ReactNode }>) {
  return <html lang="vi"><body><Providers><MainLayout>{children}</MainLayout></Providers></body></html>;
}
