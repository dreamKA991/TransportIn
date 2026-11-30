// Побудова маршруту з об'їздом заборонених ділянок (закриті мости, червоні зони).
// Використовується і картою моніторингу, і картою водія.
const R = 6371000, RAD = Math.PI / 180;

function dist(a, b) {
    const x = (b[1] - a[1]) * Math.cos(((a[0] + b[0]) / 2) * RAD);
    const y = b[0] - a[0];
    return Math.sqrt(x * x + y * y) * RAD * R;
}

function hitsBlock(line, bl) {
    const c = [bl.lat, bl.lng];
    for (let i = 0; i < line.length; i++) {
        if (dist(line[i], c) < bl.radius) return true;
        if (i > 0) {
            const d = dist(line[i - 1], line[i]);
            if (d > 80) {
                const n = Math.ceil(d / 80);
                for (let k = 1; k < n; k++) {
                    const t = k / n;
                    const p = [line[i - 1][0] + (line[i][0] - line[i - 1][0]) * t,
                    line[i - 1][1] + (line[i][1] - line[i - 1][1]) * t];
                    if (dist(p, c) < bl.radius) return true;
                }
            }
        }
    }
    return false;
}

// Відстань від точки p до відрізка a-b, метри (плоске наближення)
function distToSeg(p, a, b) {
    const k = Math.cos(((a[0] + b[0]) / 2) * RAD);
    const ax = a[1] * k, ay = a[0], bx = b[1] * k, by = b[0], px = p[1] * k, py = p[0];
    const dx = bx - ax, dy = by - ay, l2 = dx * dx + dy * dy;
    const t = l2 === 0 ? 0 : Math.max(0, Math.min(1, ((px - ax) * dx + (py - ay) * dy) / l2));
    return Math.hypot(px - (ax + t * dx), py - (ay + t * dy)) * RAD * R;
}

const hitsAny = (line, blocks) => blocks.some(b => hitsBlock(line, b));

// Чи проходить лінія через коло {lat,lng,radius}
export const lineHitsZone = hitsBlock;

// Об'єднує заборони, що торкаються або майже торкаються (проміжок між краями менший за GAP метрів).
// Ланцюжок зон поспіль утворює «стіну»: об'їхати її можна лише з краю, а не між зонами.
const CLUSTER_GAP = 300;
function clusterBlocks(list) {
    let groups = [];
    for (const b of list) {
        const touching = groups.filter(g => g.some(x =>
            dist([x.lat, x.lng], [b.lat, b.lng]) < x.radius + b.radius + CLUSTER_GAP));
        groups = groups.filter(g => !touching.includes(g));
        groups.push([b].concat(...touching));
    }
    return groups;
}

// Кільце точок навколо всієї групи заборон (центр групи, радіус охоплює всі зони плюс запас)
function clusterRing(group) {
    const c = [
        group.reduce((s, b) => s + b.lat, 0) / group.length,
        group.reduce((s, b) => s + b.lng, 0) / group.length
    ];
    const cr = Math.max(...group.map(b => dist(c, [b.lat, b.lng]) + b.radius));
    const rr = Math.max(cr + 400, 600);
    const pts = [];
    for (let a = 0; a < 16; a++) {
        const ang = a * Math.PI / 8;
        pts.push([c[0] + (rr * Math.cos(ang)) / (R * RAD),
        c[1] + (rr * Math.sin(ang)) / (R * RAD * Math.cos(c[0] * RAD))]);
    }
    return pts;
}

async function osrmRaw(coords, alternatives, bearings) {
    const ctrl = new AbortController();
    const t = setTimeout(() => ctrl.abort(), 5000);
    try {
        const r = await fetch(
            `https://router.project-osrm.org/route/v1/driving/${coords}?overview=full&geometries=geojson&alternatives=${alternatives ? 'true' : 'false'}${bearings ? '&bearings=' + bearings : ''}`,
            { signal: ctrl.signal });
        if (!r.ok) {
            console.warn('OSRM HTTP', r.status, coords);
            // 400: точку не вдалося прив'язати до дороги, маршруту немає (не збій);
            // 429 і 5xx: ліміт запитів або помилка сервера
            return r.status === 400 ? [] : null;
        }
        const j = await r.json();
        if (j.code !== 'Ok' || !j.routes) return [];
        return j.routes.map(x => ({
            line: x.geometry.coordinates.map(c => [c[1], c[0]]),
            km: x.distance / 1000,
            min: x.duration / 60
        }));
    } catch (e) {
        console.warn('OSRM fetch', e);
        return null;              // немає зв'язку або таймаут
    } finally {
        clearTimeout(t);
    }
}

// Запити до OSRM: по одному, не частіше ніж раз на секунду, з одним повтором і кешем на 5 хв
const osrmCache = new Map();
let osrmEpoch = 0;
// Скасовує всі запити, що чекають у черзі (заборони змінились, вони вже застарілі)
export function cancelPending() { osrmEpoch++; }
let osrmChain = Promise.resolve();
let osrmLastAt = 0;

async function osrm(pts, alternatives, bearings) {
    const coords = pts.map(p => `${p[1].toFixed(5)},${p[0].toFixed(5)}`).join(';');
    const key = coords + '|' + alternatives + '|' + (bearings || '');
    const cached = osrmCache.get(key);
    if (cached && Date.now() - cached.t < 300000) return cached.v;

    const epoch = osrmEpoch;
    const task = osrmChain.then(async () => {
        for (let attempt = 0; attempt < 2; attempt++) {
            if (epoch !== osrmEpoch) return [];   // застарілий запит: не чекаємо й не відправляємо
            const wait = 1000 - (Date.now() - osrmLastAt);
            if (wait > 0) await new Promise(r => setTimeout(r, wait));
            osrmLastAt = Date.now();
            const res = await osrmRaw(coords, alternatives, bearings);
            if (res) return res;                          // сервіс відповів (навіть «маршруту немає»)
            await new Promise(r => setTimeout(r, 800));   // немає відповіді: один повтор
        }
        return Object.assign([], { failed: true });       // зв'язку немає
    });
    osrmChain = task.catch(() => { });
    const v = await task;
    if (v.length) osrmCache.set(key, { t: Date.now(), v });
    return v;
}

// points: [[lat,lng],[lat,lng]] (початок і кінець ділянки)
// blocks: [{lat,lng,radius,kind:'bridge'|'zone',name}], vias: [[lat,lng]] (відкриті мости для проїзду через річку)
// Повертає { ok, rerouted, line, km, min } або { ok:false, reason:'nodata'|'blocked', blocker }
async function routeAvoidingInner(points, blocks, vias, runId) {
    blocks = blocks || []; vias = vias || [];
    const epoch0 = osrmEpoch;
    const start = points[0], end = points[points.length - 1];

    // Якщо початок або кінець усередині зони, обійти її неможливо: таку заборону пропускаємо
    const active = blocks.filter(b =>
        dist(start, [b.lat, b.lng]) > b.radius && dist(end, [b.lat, b.lng]) > b.radius);
    if (active.length !== blocks.length)
        console.info(`ROUTE #${runId}: пропущено заборон (початок або кінець усередині зони): ${blocks.length - active.length}`);

    const base = await osrm(points, active.length > 0);
    if (epoch0 !== osrmEpoch) return { ok: false, reason: 'cancelled' };
    if (!base.length) return { ok: false, reason: 'nodata' };
    if (!active.length) return { ...base[0], ok: true, rerouted: false };

    const clean = base.findIndex(r => !hitsAny(r.line, active));
    if (clean >= 0) return { ...base[clean], ok: true, rerouted: clean > 0 };

    // Усі стандартні варіанти зачіпають заборону: шукаємо об'їзд через проміжну точку
    const hit = active.filter(b => hitsBlock(base[0].line, b));

    // Кандидати на проміжну точку навколо перешкод. Беремо всі заборони поблизу прямої «початок-кінець»,
    // а не лише ті, що зачепив перший маршрут: об'їзд однієї зони не повинен вести через сусідню.
    const near = active.filter(b => hit.includes(b) || distToSeg([b.lat, b.lng], start, end) < 5000);
    const ring = [];
    for (const b of near) {
        const rr = Math.max(b.radius * 2, 600);
        for (let a = 0; a < 12; a++) {
            const ang = a * Math.PI / 6;
            ring.push([b.lat + (rr * Math.cos(ang)) / (R * RAD),
            b.lng + (rr * Math.sin(ang)) / (R * RAD * Math.cos(b.lat * RAD))]);
        }
    }

    // Групи зон, що утворюють «стіну». Кільце навколо всієї групи дає точки на її краях,
    // звідки об'їзд справді можливий, а не на «лобі» стіни, де кожна проміжна точка потрапляє в сусідню зону.
    const groups = clusterBlocks(near).filter(g => g.length > 1);
    const groupRing = groups.flatMap(g => clusterRing(g));

    // Точки всередині будь-якої заборони не годяться
    const freeRing = ring.filter(p => !active.some(b => dist(p, [b.lat, b.lng]) < b.radius));
    const freeGroupRing = groupRing.filter(p => !active.some(b => dist(p, [b.lat, b.lng]) < b.radius + 50));
    const byDetour = (arr) => arr
        .map(v => ({ p: v, d: dist(start, v) + dist(v, end) }))
        .sort((a, b) => a.d - b.d)
        .map(c => c.p);

    // Окремо з кожного боку від прямої «початок-кінець» (праворуч і ліворуч), по черзі:
    // інакше всі кандидати лежали б з одного боку, де вже стоїть інша заборона
    const side = (p) => {
        const k = Math.cos(((start[0] + end[0]) / 2) * RAD);
        return ((end[1] - start[1]) * k) * (p[0] - start[0]) - (end[0] - start[0]) * ((p[1] - start[1]) * k);
    };
    // Розріджуємо: сусідні точки (ближче 800 м) дають майже той самий маршрут, пробувати їх марно
    const spread = (arr) => {
        const out = [];
        for (const p of arr) {
            if (out.every(q => dist(p, q) > 800)) out.push(p);
            if (out.length === 3) break;
        }
        return out;
    };
    const interleave = (pts) => {
        const sorted = byDetour(pts);
        const left = spread(sorted.filter(p => side(p) >= 0));
        const right = spread(sorted.filter(p => side(p) < 0));
        const list = [];
        for (let i = 0; i < 3; i++) { if (left[i]) list.push(left[i]); if (right[i]) list.push(right[i]); }
        return list;
    };
    const groupList = interleave(freeGroupRing);
    const ringList = interleave(freeRing).filter(p => groupList.every(q => dist(p, q) > 400));

    // Міст має дві односмугові проїжджі частини. Точка на полотні прив'язується до однієї з них, і маршрут
    // «приїжджає» до неї з протилежного боку через інший міст. Тому задаємо напрям руху через міст (bearings):
    // зі сходу на захід, якщо початок лівіше за міст, і навпаки.
    const BEARING_RANGE = 70;
    const bridgeCands = byDetour(vias).slice(0, 3).flatMap(v => {
        const dir = start[1] <= v[1] ? 90 : 270;
        const BANK = 0.02;   // запасний варіант: дві точки на берегах (~1,4 км від центру мосту)
        const w = [v[0], v[1] - BANK], e = [v[0], v[1] + BANK];
        return [
            { mid: [v], bearings: `;${dir},${BEARING_RANGE};` },
            { mid: dir === 90 ? [w, e] : [e, w] }
        ];
    });
    // Спершу кільця навколо груп (стіни зон), потім кільця навколо окремих зон
    const ringCands = [...groupList, ...ringList].map(p => ({ mid: [p] }));
    // Якщо заважає міст, спершу пробуємо інші мости; якщо зона, спершу об'їзд навколо неї
    const cands = hit.some(b => b.kind === 'bridge')
        ? [...bridgeCands, ...ringCands]
        : [...ringCands, ...bridgeCands];

    let failed = 0;
    for (const c of cands) {
        const rs = await osrm([start, ...c.mid, end], false, c.bearings);
        if (epoch0 !== osrmEpoch) return { ok: false, reason: 'cancelled' };
        if (rs.failed) { failed++; break; }   // сервіс не відповідає: далі пробувати марно
        if (!rs.length) continue;             // для цієї точки маршруту немає, беремо наступну
        const hits = active.filter(b => hitsBlock(rs[0].line, b)).map(b => b.name);
        console.info(`OSRM #${runId} кандидат ` + JSON.stringify({ mid: c.mid, bearings: c.bearings || null, hits }));
        if (!hits.length)
            return { ...rs[0], ok: true, rerouted: true };
    }
    // Хоч один запит не отримав відповіді: невідомо, чи є проїзд. Це «немає даних», а не «проїзду немає».
    if (failed > 0) return { ok: false, reason: 'nodata' };

    // Усі кандидати перевірені, об'їзду немає: проїзд заблоковано
    return { ok: false, reason: 'blocked', blocker: hit.map(b => b.name).filter(Boolean).join(', ') };
}

// Обгортка: нумерує запуски й пише в консоль початок, кінець і результат кожного перерахунку,
// щоб у логах було видно, який кандидат до якого запуску належить
let runCounter = 0;
export async function routeAvoiding(points, blocks, vias) {
    const id = ++runCounter;
    const s = points[0], e = points[points.length - 1];
    console.info(`ROUTE #${id} start=${s.map(v => v.toFixed(4))} end=${e.map(v => v.toFixed(4))} заборон=${(blocks || []).length}`);
    const res = await routeAvoidingInner(points, blocks, vias, id);
    console.info(`ROUTE #${id} результат: ok=${res.ok} reason=${res.reason || ''} rerouted=${!!res.rerouted}${res.blocker ? ' blocker=' + res.blocker : ''}`);
    return res;
}