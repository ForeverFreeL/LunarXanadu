#!/usr/bin/env node
/*
 * LunarXanadu lightweight HTTP load test.
 * Usage: node scripts/load-test.cjs --api http://localhost:5080 --concurrency 10 --requests 200
 * Optional: --path /api/system/users?pageIndex=1&pageSize=10 --max-p95 500
 */
const args = process.argv.slice(2);
function arg(name, fallback) {
  const index = args.indexOf(`--${name}`);
  return index >= 0 && index + 1 < args.length ? args[index + 1] : fallback;
}

const api = arg('api', 'http://localhost:5080').replace(/\/+$/, '');
const concurrency = Math.max(1, Number(arg('concurrency', '10')));
const totalRequests = Math.max(1, Number(arg('requests', '200')));
const targetPath = arg('path', '/api/system/users?pageIndex=1&pageSize=10');
const account = arg('user', 'admin');
const password = arg('password', 'Admin@123456');
const maxP95 = Number(arg('max-p95', '0'));

function percentile(sorted, p) {
  if (!sorted.length) return 0;
  const index = Math.min(sorted.length - 1, Math.ceil((p / 100) * sorted.length) - 1);
  return sorted[Math.max(0, index)];
}

async function main() {
  const loginResponse = await fetch(`${api}/api/auth/login`, {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify({ account, password }),
  });
  const loginJson = await loginResponse.json().catch(() => null);
  const token = loginJson?.data?.accessToken;
  if (!loginResponse.ok || !token) {
    throw new Error(`login failed: status=${loginResponse.status} body=${JSON.stringify(loginJson)}`);
  }

  const latencies = [];
  let failed = 0;
  let nextIndex = 0;
  const startedAt = Date.now();

  async function worker() {
    while (true) {
      const current = nextIndex++;
      if (current >= totalRequests) return;
      const requestStarted = performance.now();
      try {
        const response = await fetch(`${api}${targetPath}`, {
          method: 'GET',
          headers: { Authorization: `Bearer ${token}` },
        });
        const text = await response.text();
        let body = null;
        try {
          body = JSON.parse(text);
        } catch {
          body = null;
        }
        if (!response.ok || !body || body.code !== 200) {
          failed++;
        }
      } catch (error) {
        failed++;
      } finally {
        latencies.push(performance.now() - requestStarted);
      }
    }
  }

  await Promise.all(Array.from({ length: concurrency }, () => worker()));
  const elapsedMs = Math.max(1, Date.now() - startedAt);
  const sorted = [...latencies].sort((a, b) => a - b);
  const sum = sorted.reduce((acc, value) => acc + value, 0);
  const avg = sorted.length ? sum / sorted.length : 0;
  const p50 = percentile(sorted, 50);
  const p90 = percentile(sorted, 90);
  const p95 = percentile(sorted, 95);
  const p99 = percentile(sorted, 99);
  const qps = (totalRequests / elapsedMs) * 1000;

  console.log(`[load-test] api=${api} path=${targetPath}`);
  console.log(`[load-test] concurrency=${concurrency} requests=${totalRequests} durationMs=${elapsedMs}`);
  console.log(
    `[load-test] success=${totalRequests - failed} failed=${failed} qps=${qps.toFixed(1)} avgMs=${avg.toFixed(1)} p50Ms=${p50.toFixed(1)} p90Ms=${p90.toFixed(1)} p95Ms=${p95.toFixed(1)} p99Ms=${p99.toFixed(1)} maxMs=${sorted[sorted.length - 1].toFixed(1)}`,
  );

  if (failed > 0) {
    throw new Error(`load test failed requests: ${failed}`);
  }
  if (maxP95 > 0 && p95 > maxP95) {
    throw new Error(`p95 latency ${p95.toFixed(1)}ms exceeds threshold ${maxP95}ms`);
  }
}

main().catch((error) => {
  console.error(`[load-test] failed: ${error.message}`);
  process.exit(1);
});
