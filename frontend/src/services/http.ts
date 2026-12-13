import axios from "axios";

export const http = axios.create({ baseURL: process.env.NEXT_PUBLIC_API_URL ?? "/api", timeout: 10_000 });

http.interceptors.request.use(async config => {
  const method = config.method?.toLowerCase() ?? "get";
  if (["get", "head", "options"].includes(method)) return config;
  const { data } = await http.get<{ requestToken: string }>("/wms/auth/csrf");
  config.headers.set("X-CSRF-TOKEN", data.requestToken);
  return config;
});

http.interceptors.response.use(
  response => response,
  error => {
    const url = String(error.config?.url ?? "");
    if (error.response?.status === 401 && typeof window !== "undefined" && !url.includes("/wms/auth/") && window.location.pathname !== "/login") {
      const ret = window.location.pathname + window.location.search;
      window.location.assign(`/login?expired=1&returnUrl=${encodeURIComponent(ret)}`);
    }
    return Promise.reject(error);
  }
);
