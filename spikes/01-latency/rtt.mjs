const url = process.argv[2], n = +(process.argv[3] || 1000);
const ws = new WebSocket(url);
await new Promise((res, rej) => { ws.onopen = res; ws.onerror = rej; });
const pending = new Map(); let seq = 0; const rtts = [], server = [];
ws.onmessage = (e) => { const m = JSON.parse(e.data); const p = pending.get(m.seq); if (p) { pending.delete(m.seq); p(m); } };
const press = () => new Promise((res) => { const s = ++seq, t = performance.now(); pending.set(s, (m) => res([performance.now() - t, m.us])); ws.send(JSON.stringify({ t: 'press', id: 'k1', seq: s })); });
for (let i = 0; i < n; i++) { const [r, us] = await press(); rtts.push(r); server.push(us / 1000); await new Promise((r) => setTimeout(r, 5)); }
const pct = (a, q) => { const s = [...a].sort((x, y) => x - y); return +s[Math.min(s.length - 1, Math.ceil(q * s.length) - 1)].toFixed(2); };
console.log(JSON.stringify({ url, n, rtt: { p50: pct(rtts, .5), p95: pct(rtts, .95), p99: pct(rtts, .99), max: pct(rtts, 1) }, serverMs: { p50: pct(server, .5), p95: pct(server, .95), p99: pct(server, .99) } }));
ws.close();
