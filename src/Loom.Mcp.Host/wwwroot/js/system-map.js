// The 3D map of systems on the dashboard. It draws only when something changes: it does not move on its own.
const palette = ['#8f6bff', '#ff4fa3', '#36a3ff', '#3ddc97', '#ff9f43', '#d86bff', '#ffd166', '#4fd8e0', '#ff7a7a', '#9be15d'];
const teamShown = 6;
const namedDots = 40;
const tau = Math.PI * 2;

export function mount(root, map) {
  const canvas = root.querySelector('canvas');
  const caption = root.querySelector('[data-caption]');
  const personList = root.querySelector('[data-person]');
  const systemList = root.querySelector('[data-system]');
  const g = canvas.getContext('2d');
  const W = canvas.width, H = canvas.height;
  const events = new AbortController();
  const calm = window.matchMedia('(prefers-reduced-motion: reduce)');

  const systems = new Map(map.systems.map((s, i) => [s.name, { ...s, colour: palette[i % palette.length] }]));
  const people = new Map(map.people.map((p) => [p.name, p.systems]));
  const teams = new Map(map.systems.map((s) => [s.name, map.people.filter((p) => p.systems.includes(s.name)).map((p) => p.name)]));
  const firstNames = map.people.map((p) => p.name.split(' ')[0]);
  const shortName = (name) => {
    const first = name.split(' ')[0];
    return firstNames.filter((f) => f === first).length > 1 ? name : first;
  };
  const strongest = Math.max(1, ...map.links.map((l) => l.count));
  const mostLinks = Math.max(1, ...map.systems.map((s) => s.links));
  const homeView = { rot: 0.5, tilt: 0.3 };
  const homes = frame3d(map.systems);

  let person = null, chosen = null, hover = null, drag = null, raf = 0;
  let rot = homeView.rot, tilt = homeView.tilt, turn = null, move = null;
  let hits = [];
  let nodes = layout();

  // Where everything belongs: the whole map, or one developer in the middle with their systems around them.
  function layout() {
    const at = {};
    const mine = person ? people.get(person) : null;
    for (const s of systems.values()) {
      const home = homes(s);
      let p = { ...home, a: s.shown || s.name === chosen ? 1 : 0, r: 1 };
      if (mine) {
        const k = mine.indexOf(s.name);
        if (k >= 0) {
          const angle = k * tau / mine.length - Math.PI / 2 + (mine.length === 2 ? Math.PI / 2 : 0);
          p = { x: Math.cos(angle) * 0.68, y: Math.sin(angle) * 0.55, z: 0, a: 1, r: mine.length > 6 ? 0.8 : 1.15 };
        } else {
          p = { x: home.x * 1.7, y: home.y * 1.5, z: home.z - 0.5, a: s.shown ? 0.1 : 0, r: 0.6 };
        }
      }
      at['s:' + s.name] = p;
    }
    for (const s of systems.values()) {
      const c = at['s:' + s.name];
      const team = teams.get(s.name);
      // The chosen person always appears, even in a team too big to draw in full.
      const drawn = team.slice(0, teamShown);
      if (person && team.includes(person) && !drawn.includes(person)) drawn[drawn.length - 1] = person;
      drawn.forEach((name, i) => {
        const angle = i * tau / drawn.length + systems.size + s.name.length;
        const d = 0.17 * c.r;
        const p = name === person
          ? { x: 0, y: 0, z: 0, a: 1, r: 3.4 }
          : { x: c.x + Math.cos(angle) * d, y: c.y + Math.sin(angle) * d * 0.75, z: c.z + Math.sin(angle * 2 + 1) * d * 0.8, a: c.a, r: 1 };
        at['p:' + s.name + '|' + name] = p;
      });
    }
    return at;
  }

  // Centres the busiest systems in the frame and opens up the tight middle, so one far-off system does not
  // squash the rest into a corner.
  function frame3d(all) {
    const shown = all.filter((s) => s.shown);
    const fitted = shown.length ? shown : all;
    const axes = ['x', 'y', 'z'];
    const mean = Object.fromEntries(axes.map((k) => [k, fitted.reduce((sum, s) => sum + s[k], 0) / (fitted.length || 1)]));
    const far = Math.max(0.001, ...fitted.map((s) => Math.hypot(...axes.map((k) => s[k] - mean[k]))));
    const open = (s) => {
      const d = axes.map((k) => s[k] - mean[k]);
      const length = Math.hypot(...d);
      const stretch = length ? Math.pow(length / far, 0.6) / length : 0;
      return d.map((v) => v * stretch);
    };
    const placed = fitted.map(open);
    const bounds = axes.map((_, i) => {
      const values = placed.map((p) => p[i]);
      const low = Math.min(0, ...values), high = Math.max(0, ...values);
      return { mid: (low + high) / 2, half: Math.max(0.3, (high - low) / 2) };
    });
    const size = [0.8, 0.6, 0.55];
    return (s) => {
      const p = open(s);
      return Object.fromEntries(axes.map((k, i) => [k, (p[i] - bounds[i].mid) / bounds[i].half * size[i]]));
    };
  }

  function say() {
    if (person) caption.textContent = `${person} is working on ${people.get(person).join(', ')}.`;
    else if (chosen) {
      const team = teams.get(chosen);
      const who = team.length ? `Working on it: ${team.join(', ')}.` : 'Nobody has merged work there lately.';
      caption.textContent = `${chosen}: ${systems.get(chosen).repos} repos. ${who} The numbers on the lines count its links to each neighbour.`;
    } else {
      const hidden = map.systems.filter((s) => !s.shown).length;
      caption.textContent = 'Thicker lines mean more links between two systems. Drag to rotate; click a person or a system.'
        + (hidden ? ` ${hidden} quieter systems are in the lists below.` : '');
    }
  }

  function show(nextPerson, nextSystem) {
    person = nextPerson;
    chosen = nextSystem;
    if (personList) personList.value = person ?? '';
    if (systemList) systemList.value = chosen ?? '';
    const from = nodes, to = layout();
    move = { from, to, started: performance.now() - (calm.matches ? 2000 : 0) };
    turn = person ? { rot, tilt } : null;
    say();
    schedule();
  }

  function schedule() {
    if (!raf) raf = requestAnimationFrame(frame);
  }

  function frame() {
    raf = 0;
    if (move) {
      const t = Math.min(1, Math.max(0, (performance.now() - move.started) / 900));
      const e = t < 0.5 ? 4 * t * t * t : 1 - Math.pow(-2 * t + 2, 3) / 2;
      const next = {};
      for (const key in move.to) {
        const b = move.to[key], a = move.from[key] ?? { ...b, a: 0 }, o = {};
        for (const f in b) o[f] = a[f] + (b[f] - a[f]) * e;
        next[key] = o;
      }
      nodes = next;
      // A developer's systems are laid out flat, so turn to face them.
      if (turn) { rot = turn.rot * (1 - e); tilt = turn.tilt + (0.12 - turn.tilt) * e; }
      if (t >= 1) { move = null; turn = null; }
    }
    draw();
    if (move) schedule();
  }

  function draw() {
    const cr = Math.cos(rot), sr = Math.sin(rot), ct = Math.cos(tilt), st = Math.sin(tilt);
    const project = (p) => {
      const x = p.x * cr + p.z * sr, z = p.z * cr - p.x * sr, y = p.y * ct - z * st, depth = p.y * st + z * ct, f = 3.2 / (3.2 - depth);
      return { x: W / 2 + x * 1150 * f, y: H / 2 + y * 920 * f, z: depth, f };
    };
    const near = (z) => Math.max(0.45, Math.min(1, 0.75 + z * 0.45));
    g.clearRect(0, 0, W, H);
    g.textAlign = 'center';
    g.textBaseline = 'middle';
    g.lineCap = 'round';
    const q = {};
    for (const key in nodes) q[key] = project(nodes[key]);
    const neighbours = new Set(chosen ? map.links.filter((l) => l.from === chosen || l.to === chosen).flatMap((l) => [l.from, l.to]).concat(chosen) : []);
    const labels = [];

    for (const link of map.links) {
      const a = 's:' + link.from, b = 's:' + link.to, A = q[a], B = q[b];
      const on = !chosen || link.from === chosen || link.to === chosen;
      const weight = link.count / strongest;
      const alpha = Math.min(nodes[a].a, nodes[b].a) * (on ? 0.3 + weight * 0.6 : 0.06) * near((A.z + B.z) / 2);
      if (alpha <= 0.01) continue;
      const gradient = g.createLinearGradient(A.x, A.y, B.x, B.y);
      gradient.addColorStop(0, systems.get(link.from).colour);
      gradient.addColorStop(1, systems.get(link.to).colour);
      g.globalAlpha = alpha;
      g.strokeStyle = gradient;
      g.lineWidth = (2 + weight * 22) * (A.f + B.f) / 2;
      g.beginPath(); g.moveTo(A.x, A.y); g.lineTo(B.x, B.y); g.stroke();
      if (chosen && on && !person) labels.push({ x: (A.x + B.x) / 2, y: (A.y + B.y) / 2, text: link.count });
    }

    if (person) {
      for (const s of people.get(person)) {
        const A = q['p:' + s + '|' + person], B = q['s:' + s];
        if (!A || !B) continue;
        g.globalAlpha = 0.8; g.strokeStyle = '#ffffff'; g.lineWidth = 3; g.setLineDash([4, 14]);
        g.beginPath(); g.moveTo(A.x, A.y); g.lineTo(B.x, B.y); g.stroke(); g.setLineDash([]);
      }
    }

    hits = [];
    const dots = Object.keys(nodes).filter((k) => k[0] === 'p' && nodes[k].a > 0.5).length;
    let drawnMe = false;
    for (const key of Object.keys(nodes).sort((a, b) => q[a].z - q[b].z)) {
      const p = nodes[key], at = q[key], f = at.f;
      if (p.a <= 0.01) continue;
      if (key[0] === 's') {
        const s = systems.get(key.slice(2));
        const R = (34 + Math.sqrt(s.links / mostLinks) * 50) * f * p.r;
        const alpha = p.a * near(at.z) * (chosen && !neighbours.has(s.name) ? 0.3 : 1);
        // A solid backing, so links do not show through a far sphere.
        g.globalAlpha = p.a; g.fillStyle = '#10052f'; g.beginPath(); g.arc(at.x, at.y, R, 0, tau); g.fill();
        g.globalAlpha = alpha;
        const ball = g.createRadialGradient(at.x - R * 0.35, at.y - R * 0.4, R * 0.05, at.x, at.y, R);
        ball.addColorStop(0, '#ffffff'); ball.addColorStop(0.3, s.colour); ball.addColorStop(1, '#1b0b4a');
        g.fillStyle = ball; g.shadowColor = s.colour; g.shadowBlur = 45 * f;
        g.beginPath(); g.arc(at.x, at.y, R, 0, tau); g.fill(); g.shadowBlur = 0;
        const more = teams.get(s.name).length - teamShown;
        const label = more > 0 ? `${s.name} (+${more} people)` : s.name;
        g.font = `900 ${Math.round(30 * f * Math.min(1.2, p.r))}px system-ui, sans-serif`;
        g.lineWidth = 7; g.strokeStyle = '#10052f'; g.strokeText(label, at.x, at.y + R + 24 * f);
        g.fillStyle = '#ffffff'; g.fillText(label, at.x, at.y + R + 24 * f);
        if (p.a > 0.5) hits.push({ x: at.x, y: at.y, r: R, system: s.name });
      } else {
        const [system, name] = key.slice(2).split('|');
        const me = name === person;
        if (me && drawnMe && !move) continue;
        const lit = me || hover === name, R = 13 * f * p.r;
        g.globalAlpha = lit ? 1 : p.a * near(at.z) * (chosen && chosen !== system ? 0.25 : 0.95);
        g.fillStyle = lit ? '#ffffff' : '#e9e2ff';
        g.shadowColor = lit ? '#ff6fb8' : '#ffffff'; g.shadowBlur = lit ? 36 : 12;
        g.beginPath(); g.arc(at.x, at.y, R, 0, tau); g.fill(); g.shadowBlur = 0;
        if (me) {
          drawnMe = true;
          g.fillStyle = '#280071'; g.font = `900 ${Math.round(R * 0.8)}px system-ui, sans-serif`;
          g.fillText(name.split(' ').map((w) => w[0]).join('').slice(0, 3), at.x, at.y + 2);
          g.font = '900 34px system-ui, sans-serif'; g.fillStyle = '#ffffff'; g.fillText(name, at.x, at.y + R + 30);
        } else if (p.a > 0.5 && (lit || dots <= namedDots)) {
          g.font = `${lit ? '900 26px' : '700 20px'} system-ui, sans-serif`;
          g.lineWidth = 5; g.strokeStyle = '#10052f';
          g.strokeText(shortName(name), at.x, at.y - R - 14); g.fillText(shortName(name), at.x, at.y - R - 14);
        }
        if (p.a > 0.5) hits.push({ x: at.x, y: at.y, r: Math.max(R + 10, 26), person: name });
      }
    }

    g.globalAlpha = 1;
    for (const l of labels) {
      g.fillStyle = '#10052f'; g.beginPath(); g.arc(l.x, l.y, 26, 0, tau); g.fill();
      g.fillStyle = '#ffffff'; g.font = '900 24px system-ui, sans-serif'; g.fillText(l.text, l.x, l.y + 1);
    }
  }

  // The topmost thing under the pointer; people win over the system behind them.
  function under(e) {
    const box = canvas.getBoundingClientRect();
    const x = (e.clientX - box.left) * W / box.width, y = (e.clientY - box.top) * H / box.height;
    const found = hits.filter((h) => Math.hypot(h.x - x, h.y - y) <= h.r).reverse();
    return found.find((h) => h.person) ?? found[0] ?? null;
  }

  const on = (node, type, handler) => node?.addEventListener(type, handler, { signal: events.signal });
  on(canvas, 'pointerdown', (e) => {
    drag = { x: e.clientX, y: e.clientY, x0: e.clientX, y0: e.clientY, moved: 0 };
    canvas.setPointerCapture(e.pointerId);
  });
  on(canvas, 'pointermove', (e) => {
    if (!drag) {
      const hit = under(e);
      canvas.style.cursor = hit ? 'pointer' : 'grab';
      if ((hit?.person ?? null) !== hover) { hover = hit?.person ?? null; schedule(); }
      return;
    }
    const dx = e.clientX - drag.x, dy = e.clientY - drag.y;
    // Small wobbles are still a click: the map only turns once the pointer has really moved.
    drag.moved = Math.max(drag.moved, Math.hypot(e.clientX - drag.x0, e.clientY - drag.y0));
    drag.x = e.clientX;
    drag.y = e.clientY;
    if (drag.moved < 8) return;
    rot += dx * 0.006;
    tilt = Math.max(-1.1, Math.min(1.1, tilt - dy * 0.006));
    turn = null;
    schedule();
  });
  on(canvas, 'pointercancel', () => { drag = null; });
  on(canvas, 'pointerup', (e) => {
    const clicked = drag && drag.moved < 8;
    drag = null;
    if (!clicked) return;
    const hit = under(e);
    if (hit?.person) show(hit.person === person ? null : hit.person, null);
    else if (hit?.system) show(null, chosen === hit.system ? null : hit.system);
    else if (person || chosen) show(null, null);
  });
  on(personList, 'change', () => show(personList.value || null, null));
  on(systemList, 'change', () => show(null, systemList.value || null));
  on(root.querySelector('[data-all]'), 'click', () => { rot = homeView.rot; tilt = homeView.tilt; show(null, null); });

  say();
  draw();

  return {
    dispose() {
      events.abort();
      cancelAnimationFrame(raf);
    },
  };
}
