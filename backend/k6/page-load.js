// Page-load test: measures how fast the API answers the requests the frontend makes when a researcher opens
// its pages, with a realistic amount of data and a handful of users at once.
//
// Setup imports a few hundred traces into a disposable project (or uses an existing project, see below),
// then every virtual user keeps opening pages with a short pause in between. Teardown deletes the project.
//
//   k6 run backend/k6/page-load.js
//
// Environment variables (all optional):
//   K6_BASE_URL          API address                                  (default http://localhost:8080)
//   K6_PAGE_VUS          users opening pages at the same time         (default 5)
//   K6_PAGE_DURATION     how long they keep doing it                  (default 1m)
//   (not K6_VUS / K6_DURATION: k6 reads those itself and they would replace the scenario)
//   K6_SEED_TRACES       traces to import into the seeded project     (default 300)
//   K6_SEED_COLLECTIONS  trace collections the traces are spread over (default 3)
//   K6_PROJECT_ID + K6_VERSION_ID
//                        measure an existing project instead of seeding one (e.g. a local copy with judge runs);
//                        nothing is created or deleted then.
//   K6_P95_MS            p95 limit per endpoint in milliseconds       (default 1000)
import http from "k6/http";
import { check, group, sleep } from "k6";
import { Trend } from "k6/metrics";

const baseUrl = (__ENV.K6_BASE_URL || "http://localhost:8080").replace(/\/+$/, "");
const vus = Number(__ENV.K6_PAGE_VUS || 5);
const duration = __ENV.K6_PAGE_DURATION || "1m";
const seedTraces = Number(__ENV.K6_SEED_TRACES || 300);
const seedCollections = Number(__ENV.K6_SEED_COLLECTIONS || 3);
const p95LimitMs = Number(__ENV.K6_P95_MS || 1000);
const fixture = open("../../frontend/webapp/cypress/testData/opentelemetry_traces_example 3.jsonl");

// Every request the pages make, by the name used in the report and the thresholds.
const endpoints = {
  projects_list: "List projects",
  project_get: "Get project",
  version_statistics: "Version statistics",
  project_statistics: "Project statistics",
  trace_groups_list: "List trace groups (open code page)",
  trace_group_get: "Get trace group",
  trace_get: "Get trace",
  trace_collections_list: "List trace collections",
  collection_traces_list: "List traces of a collection",
  open_codes_list: "List open codes",
  axial_codes_get: "Get axial codes",
  judge_templates_list: "List judge templates",
  judge_collections_list: "List judge collections",
  judge_runs_list: "List judge runs",
  judge_run_get: "Get judge run",
};

const durations = Object.fromEntries(
  Object.keys(endpoints).map((id) => [id, new Trend(`page_${id}_duration`, true)]),
);

export const options = {
  setupTimeout: "10m",
  summaryTrendStats: ["count", "avg", "min", "med", "max", "p(95)"],
  teardownTimeout: "5m",
  scenarios: {
    page_loads: { executor: "constant-vus", vus, duration, exec: "openPages" },
  },
  thresholds: {
    http_req_failed: ["rate<0.01"],
    checks: ["rate>0.99"],
    ...Object.fromEntries(
      Object.keys(endpoints).map((id) => [`page_${id}_duration`, [`p(95)<${p95LimitMs}`]]),
    ),
  },
};

function get(id, path) {
  const response = http.get(`${baseUrl}${path}`, { tags: { name: id }, timeout: "60s" });
  durations[id].add(response.timings.duration);
  check(response, { [`${id} succeeds`]: (r) => r.status >= 200 && r.status < 300 });
  if (response.status < 200 || response.status >= 300) {
    console.error(`GET ${path} returned HTTP ${response.status}: ${(response.body || "").slice(0, 300)}`);
    return null;
  }
  return response.json();
}

function send(method, path, body, params = {}) {
  const response = http.request(method, `${baseUrl}${path}`, body, { timeout: "10m", ...params });
  if (response.status < 200 || response.status >= 300) {
    throw new Error(`${method} ${path} returned HTTP ${response.status}: ${(response.body || "").slice(0, 300)}`);
  }
  return response.body ? response.json() : null;
}

function hex(length) {
  let value = "";
  for (let i = 0; i < length; i++) value += Math.floor(Math.random() * 16).toString(16);
  return value;
}

// A JSONL file with `count` traces: copies of the fixture's traces, each with its own trace ID and a
// slightly different user question, so they are stored and grouped as separate traces.
function traceFile(count) {
  const lines = fixture.trim().split("\n");
  const out = [];
  for (let i = 0; i < count; i++) {
    const traceId = hex(32);
    out.push(
      lines[i % lines.length]
        .replace(/"traceId":"[0-9a-f]+"/g, `"traceId":"${traceId}"`)
        .replace("What is the capital of France?", `What is the capital of France? (k6 question ${i})`),
    );
  }
  return out.join("\n");
}

function pick(items) {
  return items && items.length ? items[Math.floor(Math.random() * items.length)] : null;
}

export function setup() {
  if (__ENV.K6_PROJECT_ID && __ENV.K6_VERSION_ID) {
    return { projectId: __ENV.K6_PROJECT_ID, versionId: __ENV.K6_VERSION_ID, seeded: false };
  }

  const json = { headers: { "Content-Type": "application/json" } };
  const project = send(
    "POST",
    "/v1/projects",
    JSON.stringify({ name: `k6 page load ${Date.now()}`, description: "Disposable project for the k6 page-load test." }),
    json,
  );
  const version = send(
    "POST",
    `/v1/projects/${project.projectId}/versions`,
    JSON.stringify({ name: "k6 version", description: "Disposable version for the k6 page-load test." }),
    json,
  );
  const versionId = version.versionId;

  const perCollection = Math.ceil(seedTraces / seedCollections);
  for (let c = 0; c < seedCollections; c++) {
    const started = Date.now();
    send("POST", `/v1/projects/${project.projectId}/versions/${versionId}/traces`, {
      name: `k6 page load ${c + 1}`,
      file: http.file(traceFile(perCollection), `k6-page-load-${c}.jsonl`, "application/json"),
    });
    console.log(`Imported collection ${c + 1}/${seedCollections} (${perCollection} traces) in ${Date.now() - started} ms`);
  }
  return { projectId: project.projectId, versionId, seeded: true };
}

// One user session: the pages a researcher typically opens, with a short pause on each.
export function openPages({ projectId, versionId }) {
  const project = `/v1/projects/${projectId}`;
  const version = `${project}/versions/${versionId}`;

  group("Home and project", () => {
    get("projects_list", "/v1/projects");
    get("project_get", project);
    get("project_statistics", `${project}/statistics`);
  });
  sleep(1);

  group("Version overview", () => {
    get("version_statistics", `${version}/statistics`);
    get("trace_collections_list", `${version}/traces/collections`);
  });
  sleep(1);

  group("Open code", () => {
    const groups = get("trace_groups_list", `${version}/traces?page=1&pageSize=20`);
    const traceGroup = pick(groups && groups.items);
    if (traceGroup) {
      const detail = get("trace_group_get", `${version}/traceGroup/${traceGroup.traceGroupId}`);
      const trace = pick(detail && detail.traces);
      if (trace) get("trace_get", `${version}/traces/${trace.traceId}`);
    }
    get("open_codes_list", `${version}/opencodes`);
  });
  sleep(1);

  group("Trace collection", () => {
    const collections = get("trace_collections_list", `${version}/traces/collections`);
    const collection = pick(collections && collections.traceCollections);
    if (collection) get("collection_traces_list", `${version}/traces/collections/${collection.traceCollectionId}/traces`);
  });
  sleep(1);

  group("Axial code and judge", () => {
    get("axial_codes_get", `${version}/axial-coding-results/current`);
    get("judge_templates_list", `${version}/judge-templates`);
    for (const isEvaluation of [false, true]) {
      const collections = get("judge_collections_list", `${version}/judgecollection?isEvaluation=${isEvaluation}`);
      const collection = pick(collections && collections.judgeCollections);
      if (!collection) continue;
      const runs = get("judge_runs_list", `${version}/judgecollections/${collection.judgeCollectionId}/judge-runs?limit=20&offset=0`);
      const run = pick(runs && runs.judgeRuns);
      if (run) get("judge_run_get", `${version}/judgecollection/${collection.judgeCollectionId}/judge-runs/${run.judgeRunId}`);
    }
  });
  sleep(1);
}

export function teardown({ projectId, seeded }) {
  if (seeded) send("DELETE", `/v1/projects/${projectId}`, null);
}

function ms(value) {
  return value === undefined || value === null ? "-" : `${value.toFixed(0)} ms`;
}

export function handleSummary(data) {
  const rows = Object.entries(endpoints)
    .map(([id, label]) => {
      const metric = data.metrics[`page_${id}_duration`];
      if (!metric || !metric.values.count) return null;
      const v = metric.values;
      const ok = v["p(95)"] < p95LimitMs;
      return `| ${label} | ${v.count} | ${ms(v.avg)} | ${ms(v.med)} | ${ms(v["p(95)"])} | ${ms(v.max)} | ${ok ? "pass" : "FAIL"} |`;
    })
    .filter(Boolean);
  const failed = data.metrics.http_req_failed ? data.metrics.http_req_failed.values.rate : 0;
  const markdown = [
    "## Backend k6 page-load test",
    "",
    `${vus} users for ${duration}; ${__ENV.K6_PROJECT_ID ? "existing project" : `${seedTraces} seeded traces in ${seedCollections} collections`}; ` +
      `failed requests ${(failed * 100).toFixed(2)}%; p95 limit ${p95LimitMs} ms per endpoint.`,
    "",
    "| Endpoint | Requests | Average | Median | p95 | Slowest | Status |",
    "| --- | ---: | ---: | ---: | ---: | ---: | --- |",
    ...rows,
    "",
  ].join("\n");
  return {
    stdout: `\n${markdown}\n`,
    "backend/k6/page-load-summary.md": markdown,
    "backend/k6/page-load-summary.json": JSON.stringify(data, null, 2),
  };
}
