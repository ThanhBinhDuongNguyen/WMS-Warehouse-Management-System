"use client";

import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Provider } from "react-redux";
import { useState, type ReactNode } from "react";
import { store } from "@/stores/store";
import { WmsSessionGate } from "@/features/wms/components/WmsSession";

export function Providers({ children }: { children: ReactNode }) {
  const [queryClient] = useState(() => new QueryClient());
  return <Provider store={store}><QueryClientProvider client={queryClient}><WmsSessionGate>{children}</WmsSessionGate></QueryClientProvider></Provider>;
}
