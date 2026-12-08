import axios from "axios";

export const http = axios.create({ baseURL: process.env.NEXT_PUBLIC_API_URL ?? "/api", timeout: 10_000 });

http.interceptors.request.use(async config => {
  const method = config.method?.toLowerCase() ?? "get";
  if (["get", "head", "options"].includes(method)) return config;
  const { data } = await http.get<{ requestToken: string }>("/wms/auth/csrf");
  config.headers.set("X-CSRF-TOKEN", data.requestToken);
  return config;
});
