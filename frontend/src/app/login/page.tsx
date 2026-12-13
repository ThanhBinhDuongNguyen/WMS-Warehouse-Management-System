"use client";

import { useEffect, useState, type FormEvent } from "react";
import { useRouter } from "next/navigation";
import { useQueryClient } from "@tanstack/react-query";
import { Boxes } from "lucide-react";
import { isAxiosError } from "axios";
import { http } from "@/services/http";

type DemoAccount = {
  username: string;
  displayName: string;
  role: string;
  warehouseId: string;
  note: string;
};

const FALLBACK_ACCOUNTS: DemoAccount[] = [
  { username: "supervisor", displayName: "Giám sát kho HCM", role: "Supervisor", warehouseId: "WH-DEMO", note: "Duyệt điều chỉnh tồn, chuyển kho, chính sách & bổ sung" },
  { username: "supervisor2", displayName: "Giám sát kho HCM 2", role: "Supervisor", warehouseId: "WH-DEMO", note: "Duyệt độc lập sửa QC, chuyển nguồn và đóng RMA" },
  { username: "operator", displayName: "Vận hành kho 1", role: "Operator", warehouseId: "WH-DEMO", note: "Tạo/nhập/soạn/QC phiếu kho (ID riêng)" },
  { username: "operator2", displayName: "Vận hành kho 2", role: "Operator", warehouseId: "WH-DEMO", note: "Cùng vai trò Operator; kiểm thử maker/checker QC & RMA" },
  { username: "hanoi", displayName: "Thủ kho Hà Nội", role: "Operator", warehouseId: "WH-B", note: "Chỉ thao tác và xem dữ liệu tại kho WH-B" },
  { username: "viewer", displayName: "Chỉ xem kho", role: "Viewer", warehouseId: "WH-DEMO", note: "Chỉ xem tồn kho và nhật ký, không ghi" },
];

function safeReturnUrl(raw: string | null): string {
  if (!raw || !raw.startsWith("/") || raw.startsWith("//") || raw.startsWith("/login")) return "/";
  return raw;
}

export default function WmsLoginPage() {
  const router = useRouter();
  const client = useQueryClient();
  const [username, setUsername] = useState("supervisor");
  const [password, setPassword] = useState("");
  const [error, setError] = useState("");
  const [notice] = useState(() => {
    if (typeof window === "undefined") return "";
    const params = new URLSearchParams(window.location.search);
    if (params.get("expired") === "1") return "Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.";
    if (params.get("loggedOut") === "1") return "Đã đăng xuất khỏi phiên làm việc.";
    return "";
  });
  const [busy, setBusy] = useState(false);
  const [accounts, setAccounts] = useState<DemoAccount[]>(FALLBACK_ACCOUNTS);

  useEffect(() => {
    const params = new URLSearchParams(window.location.search);
    void http
      .get("/wms/auth/me")
      .then(() => {
        router.replace(safeReturnUrl(params.get("returnUrl")));
      })
      .catch(() => {});

    void http
      .get<DemoAccount[]>("/wms/auth/demo-accounts")
      .then((res) => {
        if (Array.isArray(res.data) && res.data.length > 0) setAccounts(res.data);
      })
      .catch(() => {});
  }, [router]);

  async function submit(e: FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      await http.post("/wms/auth/login", { username: username.trim(), password });
      await client.invalidateQueries({ queryKey: ["wms-session"] });
      const params = new URLSearchParams(window.location.search);
      router.replace(safeReturnUrl(params.get("returnUrl")));
    } catch (err) {
      if (isAxiosError(err) && err.response?.status === 401) {
        setError("Sai tài khoản hoặc mật khẩu.");
      } else if (isAxiosError(err) && err.response?.status === 429) {
        setError("Bạn đã thử quá nhiều lần. Vui lòng thử lại sau.");
      } else {
        setError("Không kết nối được WMS API tại cổng 5114.");
      }
    } finally {
      setBusy(false);
    }
  }

  function fillDemo(id: string) {
    setUsername(id);
    setPassword("WmsDemo!2026");
    setError("");
  }

  return (
    <main className="min-h-screen grid place-items-center p-6 bg-[var(--canvas)]">
      <div className="w-full max-w-4xl grid gap-6 md:grid-cols-[1fr_1.1fr] items-start">
        <form onSubmit={submit} className="rounded-xl border border-slate-200 bg-white p-8 w-full space-y-5 shadow-sm">
          <div className="flex items-center gap-3">
            <div className="w-11 h-11 rounded-xl bg-[var(--brand)] text-white grid place-items-center shrink-0">
              <Boxes size={24} />
            </div>
            <div>
              <h1 className="text-xl font-semibold text-slate-900">NexusOMS · Kho & RMA</h1>
              <p className="text-sm text-slate-500">Đăng nhập độc lập · Phân kho theo tài khoản</p>
            </div>
          </div>
          {notice && (
            <div role="status" className="rounded-lg bg-blue-50 border border-blue-200 p-3 text-sm text-blue-700">
              {notice}
            </div>
          )}
          <label className="block text-sm font-medium text-slate-700">
            Tài khoản
            <input
              className="mt-1.5 w-full rounded-lg border border-slate-200 bg-white px-3.5 py-2.5 text-sm text-slate-800 focus:outline-none focus:ring-2 focus:ring-[var(--focus)]"
              autoComplete="username"
              value={username}
              onChange={(e) => setUsername(e.target.value)}
              required
            />
          </label>
          <label className="block text-sm font-medium text-slate-700">
            Mật khẩu
            <input
              type="password"
              className="mt-1.5 w-full rounded-lg border border-slate-200 bg-white px-3.5 py-2.5 text-sm text-slate-800 focus:outline-none focus:ring-2 focus:ring-[var(--focus)]"
              autoComplete="current-password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
            />
          </label>
          {error && (
            <p role="alert" className="rounded-lg bg-rose-50 border border-rose-200 p-3 text-sm text-rose-700">
              {error}
            </p>
          )}
          <button
            className="w-full rounded-lg bg-[var(--brand)] px-4 py-2.5 text-sm font-medium text-white hover:bg-[var(--brand-hover)] disabled:opacity-50"
            disabled={busy}
          >
            {busy ? "Đang đăng nhập…" : "Đăng nhập"}
          </button>
        </form>

        <section className="rounded-xl border border-slate-200 bg-white p-6 w-full space-y-4 shadow-sm">
          <div>
            <h2 className="text-base font-semibold text-slate-900">Tài khoản demo (Local)</h2>
            <p className="text-xs text-slate-500 mt-1">
              Mật khẩu chung: <code className="font-mono font-semibold text-slate-800 select-all">WmsDemo!2026</code>
            </p>
          </div>
          <div className="space-y-2">
            {accounts.map((acc) => (
              <div
                key={acc.username}
                className="flex items-center justify-between gap-3 rounded-lg border border-slate-200 bg-slate-50/60 px-3.5 py-2.5"
              >
                <div className="min-w-0">
                  <div className="flex items-center gap-2 flex-wrap">
                    <span className="font-mono text-sm font-semibold text-slate-900">{acc.username}</span>
                    <span className="rounded-full bg-white border border-slate-200 px-2 py-0.5 text-[11px] font-medium text-slate-600">
                      {acc.role}
                    </span>
                    <span className="rounded-full bg-blue-50 border border-blue-200 px-2 py-0.5 text-[11px] font-medium text-blue-700">
                      {acc.warehouseId}
                    </span>
                  </div>
                  <p className="text-xs text-slate-500 truncate mt-0.5">
                    {acc.displayName} · {acc.note}
                  </p>
                </div>
                <button
                  type="button"
                  onClick={() => fillDemo(acc.username)}
                  className="shrink-0 rounded-lg border border-slate-200 bg-white px-3 py-1.5 text-xs font-medium text-slate-700 hover:bg-slate-50"
                >
                  Điền
                </button>
              </div>
            ))}
          </div>
        </section>
      </div>
    </main>
  );
}
