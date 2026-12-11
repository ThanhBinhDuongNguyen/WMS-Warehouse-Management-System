import assert from "node:assert/strict";
import { spawn } from "node:child_process";
import { once } from "node:events";
import { createServer } from "node:http";
import { mkdtemp } from "node:fs/promises";
import { tmpdir } from "node:os";
import { dirname, join, resolve } from "node:path";
import { DatabaseSync } from "node:sqlite";

const [procurementDll, wmsDll] = process.argv.slice(2).map(path => resolve(path));
if (!procurementDll || !wmsDll) throw new Error("Pass Procurement and WMS API DLL paths.");
const work = await mkdtemp(join(tmpdir(), "purchase-handoff-"));
const procurement = "http://127.0.0.1:65211";
const wms = "http://127.0.0.1:65218";
const inboundToken = crypto.randomUUID();
const outboundToken = crypto.randomUUID();
const sku = "NXS-CBL-008";
const legalEntityId = "LE-DEMO";
const warehouseId = "WH-DEMO";
const bin = "A-02-04";
const children = [];
const output = new Map();
let checks = 0;

async function start(name, dll, origin, settings = {}) {
  const child = spawn("dotnet", [dll, "--urls", origin], {
    cwd: dirname(dll), windowsHide: true, stdio: ["ignore", "pipe", "pipe"],
    env: { ...process.env, ASPNETCORE_ENVIRONMENT: "Development", DOTNET_ENVIRONMENT: "Development",
      Logging__LogLevel__Default: "Warning", ...settings },
  });
  children.push(child);
  for (const stream of [child.stdout, child.stderr]) {
    stream.on("data", text => output.set(name, ((output.get(name) ?? "") + text).slice(-5000)));
  }
  const deadline = Date.now() + 60_000;
  while (Date.now() < deadline && child.exitCode === null) {
    const response = await fetch(origin + "/health", { signal: AbortSignal.timeout(500) }).catch(() => null);
    if (response?.ok && child.exitCode === null) return;
    await new Promise(resolve => setTimeout(resolve, 200));
  }
  throw new Error(name + " did not start.");
}

function client(origin, headers = {}) {
  const jar = new Map();
  return {
    headers,
    async request(path, body, { status, key } = {}) {
      const response = await fetch(origin + path, {
        method: body === undefined ? "GET" : "POST", signal: AbortSignal.timeout(10000),
        headers: { ...headers, ...(jar.size ? { Cookie: [...jar].map(pair => pair.join("=")).join("; ") } : {}),
          ...(body === undefined ? {} : { "Content-Type": "application/json", "Idempotency-Key": key ?? crypto.randomUUID() }) },
        body: body === undefined ? undefined : JSON.stringify(body),
      });
      for (const value of response.headers.getSetCookie()) {
        const [name, ...parts] = value.split(";")[0].split("=");
        if (parts.join("=")) jar.set(name, parts.join("="));
        else jar.delete(name);
      }
      const text = await response.text();
      const problem = path.includes("/auth/") ? "" : text.slice(0, 350);
      if (status === undefined) assert.ok(response.ok, `${path}: ${response.status} ${problem}`);
      else assert.equal(response.status, status, `${path}: ${problem}`);
      checks++;
      return text ? JSON.parse(text) : null;
    },
  };
}

async function procurementUser(userId) {
  const account = client(procurement);
  const csrf = "/api/auth/csrf";
  account.headers["X-CSRF-TOKEN"] = (await account.request(csrf)).token;
  await account.request("/api/auth/development-login", { userId, password: "uat-purchase-only" });
  account.headers["X-CSRF-TOKEN"] = (await account.request(csrf)).token;
  return (route, body, opts) => account.request("/api/procurement" + route, body, opts);
}

async function warehouseUser() {
  const account = client(wms);
  const csrf = "/api/wms/auth/csrf";
  account.headers["X-CSRF-TOKEN"] = (await account.request(csrf)).requestToken;
  await account.request("/api/wms/auth/login", { username: "operator", password: "WmsDemo!2026" });
  account.headers["X-CSRF-TOKEN"] = (await account.request(csrf)).requestToken;
  return (route, body, opts) => account.request("/api/wms" + route, body, opts);
}

function developmentAccounts() {
  const accounts = { admin: ["Admin"], buyer: ["Buyer", "Requester", "WarehouseQc", "Ap"], reviewer: ["Approver"] };
  const settings = {};
  for (const [name, roles] of Object.entries(accounts)) {
    const key = "DevelopmentAccounts__" + name + "__";
    settings[key + "Password"] = "uat-purchase-only";
    settings[key + "LegalEntities__0"] = legalEntityId;
    settings[key + "Warehouses__0"] = name === "buyer" ? warehouseId : "*";
    for (const [index, role] of roles.entries()) settings[key + "Roles__" + index] = role;
  }
  return settings;
}

const operations = {
  h01: { port: 65219, target: wms + "/internal/contracts/H01/commands", calls: [], dropped: false, enabled: true },
  h02: { port: 65220, target: procurement + "/internal/contracts/H02/events", calls: [], dropped: false, enabled: false },
  changes: { port: 65221, target: wms + "/internal/contracts/H01/changes", calls: [], droppedPhases: new Set(), enabled: true,
    holdCommit: false, holdPrepareAck: false, preparedWithoutAck: false },
};
const proxies = [];
const address = key => "http://127.0.0.1:" + operations[key].port;

async function startProxy(op) {
  const server = createServer(async (request, response) => {
    const chunks = [];
    for await (const chunk of request) chunks.push(chunk);
    const body = Buffer.concat(chunks).toString("utf8");
    op.calls.push(body);
    const phase = op.droppedPhases ? JSON.parse(body).phase : null;
    if (!op.enabled || phase === "commit" && op.holdCommit) { response.writeHead(503).end(); return; }
    try {
      const upstream = await fetch(op.target, { method: "POST", body, headers: {
        Authorization: request.headers.authorization,
        "Content-Type": "application/json",
        ...(request.headers["idempotency-key"] && { "Idempotency-Key": request.headers["idempotency-key"] }),
      }, signal: AbortSignal.timeout(8000) });
      const reply = await upstream.text();
      if (upstream.ok && phase === "prepare" && op.holdPrepareAck && JSON.parse(reply).outcome === "ACCEPTED") {
        op.preparedWithoutAck = true;
        response.writeHead(503).end();
        return;
      }
      if (upstream.ok && (phase ? !op.droppedPhases.has(phase) : !op.dropped)) {
        // The real receiver committed, but the sender lost the first acknowledgement.
        op.dropped = true;
        if (phase) op.droppedPhases.add(phase);
        response.destroy();
        return;
      }
      response.writeHead(upstream.status, { "Content-Type": "application/json" }).end(reply);
    } catch {
      response.writeHead(503).end();
    }
  });
  proxies.push(server);
  await new Promise((ready, reject) => server.once("error", reject).listen(op.port, "127.0.0.1", ready));
}

async function waitFor(check, label) {
  const deadline = Date.now() + 55_000;
  while (Date.now() < deadline) {
    const result = await check();
    if (result) return result;
    await new Promise(ready => setTimeout(ready, 300));
  }
  throw new Error("Timed out waiting for " + label);
}

try {
  await Promise.all(Object.values(operations).map(startProxy));
  await start("Procurement", procurementDll, procurement, {
    ...developmentAccounts(),
    Outbox__Enabled: "true", Outbox__H01Endpoint: address("h01"), Outbox__BearerToken: inboundToken,
    Outbox__LegalEntities__0: legalEntityId, Outbox__ConnectedWarehouseId: warehouseId,
    Outbox__H01ChangesEndpoint: address("changes"),
    IntegrationClients__wms__Token: outboundToken, IntegrationClients__wms__Source: "WMS",
    IntegrationClients__wms__LegalEntities__0: legalEntityId, IntegrationClients__wms__Warehouses__0: warehouseId,
    ConnectionStrings__ProcurementDb: "Data Source=" + join(work, "procurement.db"),
    DataProtection__Path: join(work, "procurement-keys"),
  });
  const [admin, buyer, reviewer] = await Promise.all([
    procurementUser("admin"), procurementUser("buyer"), procurementUser("reviewer"),
  ]);
  const authority = await admin("/sources/authority", { legalEntityId, warehouseId, mode: "Standalone",
    writer: "Procurement", checkpoint: "UAT new warehouse", expectedVersion: 0 });
  const proposal = await admin("/sources/" + authority.id + "/switch-proposals", {
    expectedVersion: authority.version, checkpoint: "UAT clean cutover",
    mapping: { [warehouseId]: warehouseId },
  });
  const advance = (stage, version, user = admin) =>
    user("/sources/switch-proposals/" + proposal.id + "/" + stage, { expectedVersion: version, evidence: "UAT empty receipt history" });
  const drained = await advance("drain", proposal.version);
  const reconciled = await advance("reconcile", drained.version);
  assert.equal((await advance("approve", reconciled.version, reviewer)).mode, "Connected");

  const nextMonth = new Date();
  nextMonth.setUTCDate(15);
  nextMonth.setUTCMonth(nextMonth.getUTCMonth() + 1);
  const currency = "VND";
  const unitPriceMinor = 10000;
  const ordered = 10;
  const vendor = "NCC-UAT";
  const preview = await admin("/imports/sku-csv/preview", { legalEntityId,
    csv: ["legalEntityId,skuId,name,uom,serialRequired", [legalEntityId, sku, "UAT cable", "EA", false].join(",")].join("\n"),
    quantityStep: "1" });
  await admin("/imports/" + preview.id + "/commit", { expectedVersion: 1, checksum: preview.checksum });
  await admin("/policies/budgets", { legalEntityId, costCenter: "OPS", currency, period: nextMonth.toISOString().slice(0, 7), limitMinor: 1000000 });
  const supplier = await buyer("/suppliers", { legalEntityId, code: vendor, name: "UAT supplier", countryCode: "VN", taxIdentity: "UAT-TAX" });
  await buyer("/suppliers/" + supplier.id + "/verify", { expectedVersion: 1 });
  const request = await buyer("/requests", { legalEntityId, code: "PR-PURCHASE-UAT", costCenter: "OPS", currency,
    needByUtc: nextMonth.toISOString(), lines: [{ skuId: sku, uom: "EA", quantity: ordered, unitPriceMinor }] });
  await buyer("/requests/" + request.id + "/submit", { expectedVersion: 1 });
  await reviewer("/requests/" + request.id + "/approve", { expectedVersion: 2, reason: "Independent UAT review" });
  const detail = await buyer("/requests/" + request.id);
  const poCode = "PO-PURCHASE-UAT";
  const orderImport = await buyer("/imports/po-csv/preview", { legalEntityId,
    csv: ["legalEntityId,vendorId,poId,poVersion,poLineId,warehouseId,skuId,qty,unitPriceMinor,currency",
      [legalEntityId, vendor, poCode, 1, "L1", warehouseId, sku, ordered, unitPriceMinor, currency].join(",")].join("\n"),
    paymentTerms: "DueOnReceipt", approvedRequestLines: { L1: detail.lines[0].id },
  });
  assert.equal(orderImport.accepted, 1);
  await buyer("/imports/" + orderImport.id + "/commit", { expectedVersion: 1, checksum: orderImport.checksum });
  const po = (await buyer("/orders?legalEntityId=" + legalEntityId)).items.find(item => item.code === poCode);
  await buyer("/orders/" + po.id + "/issue", { expectedVersion: 1 });

  const h01Status = async status => (await admin("/outbox?legalEntityId=" + legalEntityId))
    .find(item => item.contractId === "H01" && item.deliveryStatus === status);
  await waitFor(() => h01Status("Retry"), "H01 retry with WMS stopped");

  await start("WMS", wmsDll, wms, {
    WmsSecurity__DataProtectionPath: join(work, "wms-keys"), ConnectionStrings__WmsDb: "Data Source=" + join(work, "wms.db"),
    ProcurementIntegration__Enabled: "true", ProcurementIntegration__InboundToken: inboundToken,
    ProcurementIntegration__OutboundToken: outboundToken, ProcurementIntegration__H02Endpoint: address("h02"),
    ProcurementIntegration__LegalEntityId: legalEntityId, ProcurementIntegration__WarehouseId: warehouseId,
    ProcurementIntegration__ReceivingLocation: bin,
  });
  const warehouse = await warehouseUser();
  await waitFor(() => h01Status("Acknowledged"), "H01 acknowledged after a lost ACK");
  assert.equal(new Set(operations.h01.calls).size, 1);
  assert.ok(operations.h01.dropped);
  const h01 = JSON.parse(operations.h01.calls[0]);
  await client(wms).request("/internal/contracts/H01/commands", h01, { status: 401 });
  await client(wms, { Authorization: "Bearer " + inboundToken }).request("/internal/contracts/H01/commands",
    { ...h01, data: { ...h01.data, lines: h01.data.lines.map(line => ({ ...line, qty: "12" })) } }, { status: 409 });

  const receipts = async () => (await warehouse("/work-orders")).filter(row => row.reference === poCode);
  assert.equal((await receipts()).length, 1);
  const [first] = await receipts();
  assert.equal(first.fromProcurement, true);
  assert.equal(first.quantity, 0, "blind count must not expose the expected quantity");
  const stock = async () => (await warehouse("/inventory")).find(row => row.sku === sku && row.location === bin);
  const before = await stock();
  const line = (await buyer("/orders/" + po.id)).lines[0];
  await buyer("/receipts/qc-confirm", { legalEntityId, purchaseOrderId: po.id, grnId: "MANUAL",
    qcId: "MANUAL-QC", lines: [{ purchaseOrderLineId: line.id, counted: 1, accepted: 1, rejected: 0 }] }, { status: 409 });

  async function qc(receipt, countedQuantity, rejectedQuantity) {
    const path = "/work-orders/" + receipt.id;
    await warehouse(path + "/transition", { status: "QcPending" });
    await warehouse(path + "/scan", { code: sku });
    const input = { status: "ReadyToPutAway", countedQuantity, rejectedQuantity };
    const confirmed = await warehouse(path + "/transition", input);
    assert.equal(confirmed.quantity, countedQuantity - rejectedQuantity);
    assert.equal((await warehouse(path + "/transition", input)).id, receipt.id);
    await warehouse(path + "/transition", { ...input, countedQuantity: countedQuantity - 1 }, { status: 400 });
    return path;
  }
  const firstPath = await qc(first, 9, 1);
  await waitFor(async () => (await warehouse(firstPath)).procurementQcDelivery === "Retry", "H02 waits for Procurement");
  assert.equal((await stock()).onHand, before.onHand);
  await warehouse(firstPath + "/transition", { status: "PutAway" }, { status: 400 });
  operations.h02.enabled = true;
  await waitFor(async () => (await warehouse(firstPath)).procurementQcDelivery === "Acknowledged", "H02 first receipt acknowledgement");
  assert.ok(operations.h02.dropped);
  assert.equal(new Set(operations.h02.calls).size, 1);
  const afterPartial = (await buyer("/orders/" + po.id)).lines[0];
  assert.equal(Number(afterPartial.openQuantity), 2);
  assert.equal(Number(afterPartial.acceptedQuantity), 8);
  await warehouse(firstPath + "/transition", { status: "PutAway" });
  await warehouse(firstPath + "/transition", { status: "PutAway" });
  assert.equal((await stock()).onHand, before.onHand + 8);

  const all = await receipts();
  assert.equal(all.length, 2);
  const second = all.find(item => item.id !== first.id);
  const secondPath = await qc(second, 2, 0);
  await waitFor(async () => (await warehouse(secondPath)).procurementQcDelivery === "Acknowledged", "H02 second receipt acknowledgement");
  await warehouse(secondPath + "/transition", { status: "PutAway" });
  const finalLine = (await buyer("/orders/" + po.id)).lines[0];
  assert.equal(Number(finalLine.openQuantity), 0);
  assert.equal(Number(finalLine.acceptedQuantity), ordered);
  assert.equal((await stock()).onHand, before.onHand + ordered);

  async function issueTestPo(suffix, quantity) {
    const pr = await buyer("/requests", { legalEntityId, code: "PR-" + suffix, costCenter: "OPS", currency,
      needByUtc: nextMonth.toISOString(), lines: [{ skuId: sku, uom: "EA", quantity, unitPriceMinor }] });
    await buyer("/requests/" + pr.id + "/submit", { expectedVersion: 1 });
    await reviewer("/requests/" + pr.id + "/approve", { expectedVersion: 2, reason: "Independent PO change test" });
    const source = (await buyer("/requests/" + pr.id)).lines[0];
    const code = "PO-" + suffix;
    const staged = await buyer("/imports/po-csv/preview", { legalEntityId,
      csv: ["legalEntityId,vendorId,poId,poVersion,poLineId,warehouseId,skuId,qty,unitPriceMinor,currency",
        [legalEntityId, vendor, code, 1, "L1", warehouseId, sku, quantity, unitPriceMinor, currency].join(",")].join("\n"),
      paymentTerms: "DueOnReceipt", approvedRequestLines: { L1: source.id },
    });
    await buyer("/imports/" + staged.id + "/commit", { expectedVersion: 1, checksum: staged.checksum });
    const item = (await buyer("/orders?legalEntityId=" + legalEntityId)).items.find(x => x.code === code);
    await buyer("/orders/" + item.id + "/issue", { expectedVersion: 1 });
    await waitFor(async () => (await admin("/outbox?legalEntityId=" + legalEntityId))
      .find(x => x.contractId === "H01" && x.businessKey.startsWith(item.id + ":") && x.deliveryStatus === "Acknowledged"), "new PO handoff");
    return { item, source, code };
  }

  const related = async code => (await warehouse("/work-orders")).filter(item => item.reference === code);
  const poDetail = item => buyer("/orders/" + item.id);
  async function cancelQuantity(item, quantity) {
    const latest = await poDetail(item);
    const cancellation = await buyer("/orders/" + item.id + "/cancel-open", {
      expectedVersion: latest.version, reason: "Cancel unused commitment", evidenceReference: "Warehouse change UAT",
      lines: [{ purchaseOrderLineId: latest.lines[0].id, quantity }],
    });
    const pending = await reviewer("/orders/cancellations/" + cancellation.id + "/approve",
      { expectedVersion: cancellation.version, evidenceReference: "Independent approval" }, { status: 202 });
    assert.equal(pending.status, "PendingWarehouse");
    return cancellation;
  }
  const changeStatus = async (item, kind, id) =>
    (await buyer("/orders/" + item.id + "/" + kind)).find(row => row.id === id)?.status;
  const waitChange = (item, kind, id, status) =>
    waitFor(async () => await changeStatus(item, kind, id) === status, kind + " " + status);

  const amend = await issueTestPo("CHANGE-UAT", 10);
  const [oldReceipt] = await related(amend.code);
  const prior = await poDetail(amend.item);
  const proposed = await buyer("/orders/" + amend.item.id + "/amend", {
    expectedVersion: prior.version, supplierId: supplier.id, paymentTerms: "Net30", allowsAdvance: false,
    reason: "Reduce before warehouse handling", evidenceReference: "Amendment UAT",
    lines: [{ purchaseRequestLineId: amend.source.id, quantity: 9, unitPriceMinor }],
  });
  operations.changes.enabled = false;
  operations.changes.holdCommit = true;
  const queued = await reviewer("/orders/amendments/" + proposed.id + "/approve",
    { expectedVersion: proposed.version, evidenceReference: "Independent amendment approval" }, { status: 202 });
  assert.equal(queued.status, "PendingWarehouse");
  await waitFor(() => operations.changes.calls.length > 0, "offline WMS change attempt");
  assert.equal(Number((await poDetail(amend.item)).lines[0].openQuantity), 10);
  assert.equal((await warehouse("/work-orders/" + oldReceipt.id)).status, "Scheduled");
  operations.changes.enabled = true;
  await waitChange(amend.item, "amendments", proposed.id, "PendingWarehouseCommit");
  await warehouse("/work-orders/" + oldReceipt.id + "/transition", { status: "QcPending" }, { status: 400 });
  operations.changes.holdCommit = false;
  await waitChange(amend.item, "amendments", proposed.id, "Approved");
  assert.equal(Number((await poDetail(amend.item)).lines[0].openQuantity), 9);
  assert.equal((await warehouse("/work-orders/" + oldReceipt.id)).status, "Cancelled");
  assert.ok(operations.changes.droppedPhases.has("prepare") && operations.changes.droppedPhases.has("commit"));
  const amendWire = operations.changes.calls.map(body => JSON.parse(body)).find(x => x.phase === "commit" && x.change.id === proposed.id);
  const warehouseApi = client(wms, { Authorization: "Bearer " + inboundToken });
  await warehouseApi.request("/internal/contracts/H01/changes", { ...amendWire, change: {
    ...amendWire.change, lines: amendWire.change.lines.map(line => ({ ...line, quantity: 3 })),
  } }, { status: 409 });
  const currentReceipt = (await related(amend.code)).find(row => row.status === "Scheduled");
  assert.equal(currentReceipt.quantity, 0);
  const oldWire = operations.h01.calls.map(body => JSON.parse(body)).find(x => x.data.poId === amend.code);
  await warehouseApi.request("/internal/contracts/H01/commands", oldWire);
  assert.equal((await related(amend.code)).length, 2);

  const currentPath = "/work-orders/" + currentReceipt.id;
  await warehouse(currentPath + "/transition", { status: "QcPending" });
  const busyCancellation = await cancelQuantity(amend.item, 1);
  await waitChange(amend.item, "cancellations", busyCancellation.id, "WarehouseRejected");
  assert.equal(Number((await poDetail(amend.item)).lines[0].openQuantity), 9);
  await warehouse(currentPath + "/scan", { code: sku });
  await warehouse(currentPath + "/transition", { status: "ReadyToPutAway", countedQuantity: 8, rejectedQuantity: 0 });
  await waitFor(async () => (await warehouse(currentPath)).procurementQcDelivery === "Acknowledged", "QC on amended revision");
  const remainder = (await related(amend.code)).find(row => row.status === "Scheduled");
  const partialCancellation = await cancelQuantity(amend.item, 1);
  await waitChange(amend.item, "cancellations", partialCancellation.id, "Approved");
  assert.equal((await warehouse("/work-orders/" + remainder.id)).status, "Cancelled");
  const partialLine = (await poDetail(amend.item)).lines[0];
  assert.equal(Number(partialLine.openQuantity), 0);
  assert.equal(Number(partialLine.acceptedQuantity), 8);
  assert.equal(Number(partialLine.cancelledQuantity), 1);
  await warehouse(currentPath + "/transition", { status: "PutAway" });
  assert.equal((await stock()).onHand, before.onHand + ordered + 8);

  const whole = await issueTestPo("CANCEL-UAT", 2);
  const cancelAll = await cancelQuantity(whole.item, 2);
  await waitChange(whole.item, "cancellations", cancelAll.id, "Approved");
  assert.equal((await poDetail(whole.item)).status, "Cancelled");
  assert.equal((await related(whole.code))[0].status, "Cancelled");
  assert.equal((await stock()).onHand, before.onHand + ordered + 8);

  const stale = await issueTestPo("ABORT-UAT", 2);
  const [releasedReceipt] = await related(stale.code);
  operations.changes.holdPrepareAck = true;
  const staleCancellation = await cancelQuantity(stale.item, 2);
  await waitFor(() => operations.changes.preparedWithoutAck, "WMS holds the original revision");
  const procurementDb = new DatabaseSync(join(work, "procurement.db"), { timeout: 5000 });
  try {
    // Inject a competing local revision after the real WMS hold and before its acknowledgement.
    const versionBump = procurementDb.prepare("UPDATE PurchaseOrders SET Version = Version + 1 WHERE Code = ? AND LegalEntityId = ?");
    assert.equal(versionBump.run(stale.code, legalEntityId).changes, 1);
  } finally {
    procurementDb.close();
  }
  operations.changes.holdPrepareAck = false;
  await waitChange(stale.item, "cancellations", staleCancellation.id, "WarehouseRejected");
  assert.ok(operations.changes.calls.map(body => JSON.parse(body))
    .some(x => x.phase === "abort" && x.change.id === staleCancellation.id));
  assert.equal(Number((await poDetail(stale.item)).lines[0].openQuantity), 2);
  await warehouse("/work-orders/" + releasedReceipt.id + "/transition", { status: "QcPending" });
  assert.equal((await stock()).onHand, before.onHand + ordered + 8);
  console.log("Procurement ↔ WMS passed " + checks + " HTTP checks with isolated data, retries, blind QC, partial receipts and rollback.");
} catch (error) {
  for (const [app, logs] of output) console.error(app + "\n" + logs);
  throw error;
} finally {
  for (const server of proxies) server.close();
  await Promise.all(children.map(async child => {
    if (child.pid && child.exitCode === null) {
      const stopped = once(child, "exit");
      child.kill();
      await stopped;
    }
  }));
}
