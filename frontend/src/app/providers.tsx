"use client";
import { LazyMotion, domAnimation, MotionConfig } from "motion/react";

import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { Provider } from "react-redux";
import { useState, type ReactNode } from "react";
import { store } from "@/stores/store";


export function Providers({ children }: { children: ReactNode }) {
  const [queryClient] = useState(() => new QueryClient());
  return <Provider store={store}><QueryClientProvider client={queryClient}><MotionConfig reducedMotion="user"><LazyMotion features={domAnimation}>{children}</LazyMotion></MotionConfig></QueryClientProvider></Provider>;
}
