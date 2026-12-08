import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { mkdtemp } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";

const dll = process.argv[2] && resolve(process.argv[2]);
if (!dll) throw new Error("Pass the path to NexusOms.WmsRma.Api.dll.");
const data = await mkdtemp(join(tmpdir(), "wms-operator-test-"));
const origin = "http://127.0.0.1:65119";
const machineToken = crypto.randomUUID();
const child = spawn("dotnet", [dll, "--urls", origin], {
  cwd: dirname(dll), windowsHide: true, stdio: ["ignore", "pipe", "pipe"],
  env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development", DOTNET_ENVIRONMENT: "Development",
    ConnectionStrings__WmsDb: "Data Source=" + join(data, "wms.db"),
    WmsSecurity__DataProtectionPath: join(data, "keys"), OmsIntegration__WarehouseId: "WH-DEMO",
    OmsIntegration__Token: machineToken },
});
let logs = "";
for (const stream of [child.stdout, child.stderr]) stream.on("data", value => { logs = (logs + value).slice(-6000); });
let checks = 0;

async function call(path, status, { method = "GET", body, session = new Map(), token, bearer } = {}) {
  const result = await fetch(origin + path, { method, signal: AbortSignal.timeout(8000),
    headers: { ...(session.size ? { Cookie: [...session].map(pair => pair.join("=")).join("; ") } : {}),
      ...(token ? { "X-CSRF-TOKEN": token } : {}), ...(bearer ? { Authorization: "Bearer " + bearer } : {}),
      ...(body ? { "Content-Type": "application/json" } : {}) },
    body: body ? JSON.stringify(body) : undefined,
  });
  assert.equal(result.status, status, method + " " + path);
  for (const header of result.headers.getSetCookie()) {
    const [name, ...value] = header.split(";")[0].split("=");
    if (value.join("=")) session.set(name, value.join("="));
    else session.delete(name);
  }
  checks++;
  return result;
}

const auth = "/api/wms/auth";
const inventory = "/api/wms/inventory";
const proposal = "/api/wms/replenishments";
async function login(username, role) {
  const session = new Map();
  const { requestToken: token } = await (await call(auth + "/csrf", 200, { session })).json();
  const response = await call(auth + "/login", 200, { method: "POST", session, token,
    body: { username, password: "WmsDemo!2026" } });
  assert.match(response.headers.getSetCookie().find(value => value.startsWith("Wms.Operator=")), /HttpOnly/i);
  assert.deepEqual(await response.json(), { username, role });
  const { requestToken } = await (await call(auth + "/csrf", 200, { session })).json();
  return { session, token: requestToken };
}

try {
  let ready = false;
  for (let attempt = 0; attempt < 100 && child.exitCode === null; attempt++) {
    const response = await fetch(origin + "/health", { signal: AbortSignal.timeout(600) }).catch(() => null);
    if (response?.ok) { ready = true; break; }
    await new Promise(resolve => setTimeout(resolve, 200));
  }
  assert.ok(ready, "WMS startup");
  await call("/health", 200);
  await call(inventory, 401);
  await call(auth + "/login", 400, { method: "POST", body: { username: "viewer", password: "WmsDemo!2026" } });
  const viewer = await login("viewer", "Viewer");
  await call(inventory, 200, viewer);
  await call(proposal, 403, { ...viewer, method: "POST", body: { sku: "NXS-CBL-008", location: "A-02-04", quantity: 2 } });
  const operator = await login("operator", "Operator");
  await call(proposal, 400, { session: operator.session, method: "POST",
    body: { sku: "NXS-CBL-008", location: "A-02-04", quantity: 2 } });
  await call(proposal, 200, { ...operator, method: "POST", body: { sku: "NXS-CBL-008", location: "A-02-04", quantity: 2 } });
  const change = { sku: "NXS-CBL-008", location: "A-02-04", quantity: 1, reason: "QA operator access" };
  await call(inventory + "/adjustments", 403, { ...operator, method: "POST", body: change });
  const supervisor = await login("supervisor", "Supervisor");
  await call(inventory + "/adjustments", 204, { ...supervisor, method: "POST", body: change });
  const audit = await (await call("/api/wms/audit-events", 200, supervisor)).json();
  assert.ok(audit.some(item => item.actor === "supervisor"));
  await call(inventory, 401, { bearer: machineToken });
  const release = "/api/wms/integrations/oms/releases/" + crypto.randomUUID();
  await call(release, 401, supervisor);
  await call(release, 404, { bearer: machineToken });
  await call(auth + "/logout", 204, { ...supervisor, method: "POST" });
  await call(auth + "/me", 401, supervisor);
  console.log(`WMS operator access passed ${checks} HTTP checks on isolated SQLite.`);
} catch (error) {
  console.error(logs);
  throw error;
} finally {
  if (child.pid && child.exitCode === null) {
    const stopped = once(child, "exit");
    child.kill();
    await stopped;
  }
}
