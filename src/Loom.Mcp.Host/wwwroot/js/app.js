window.loom = (() => {
  let counter = 0;
  let ready = false;

  function init() {
    if (ready || !window.mermaid) { return ready; }
    window.mermaid.initialize({ startOnLoad: false, securityLevel: 'strict', theme: 'default' });
    ready = true;
    return true;
  }

  // Diagram styles, offered on the zoomable diagrams and remembered in this browser.
  const styleKey = 'loom-diagram-style';
  const styles = [['lr', 'Left to right'], ['compact', 'Compact'], ['tb', 'Top down']];
  const wrapAbove = 12;

  function savedStyle() {
    try {
      const saved = window.localStorage.getItem(styleKey);
      return styles.some(([id]) => id === saved) ? saved : 'lr';
    } catch { return 'lr'; }
  }

  function restyle(code, style) {
    if (style === 'tb') { return code.replace(/^flowchart LR/, 'flowchart TB'); }
    return style === 'compact' ? compact(code) : code;
  }

  // A hub with dozens of neighbours draws as one very tall column. Those that connect to nothing else, in the same
  // way, are boxed into a grid with one line to the hub. Invisible links between them make the grid's columns.
  function compact(code) {
    if (!code.startsWith('flowchart')) { return code; }
    const lines = code.split('\n');
    const edge = /^\s*([ng]\d+) (-->|-\.->)(\|"[^"]*"\|)? ([ng]\d+)\s*$/;
    const edges = [];
    const grouped = new Set();
    let depth = 0;
    lines.forEach((line, index) => {
      if (/^\s*subgraph /.test(line)) { depth++; return; }
      if (/^\s*end\s*$/.test(line)) { depth--; return; }
      const declared = depth > 0 && /^\s*(n\d+)\[/.exec(line);
      if (declared) { grouped.add(declared[1]); }
      const m = edge.exec(line);
      if (m) { edges.push({ index, from: m[1], arrow: m[2], label: m[3] || '', to: m[4] }); }
    });
    const degree = new Map();
    edges.forEach(e => [e.from, e.to].forEach(id => degree.set(id, (degree.get(id) || 0) + 1)));
    const alone = id => id[0] === 'n' && degree.get(id) === 1 && !grouped.has(id);
    const fans = new Map();
    edges.forEach(e => {
      const inward = alone(e.from);
      if (!inward && !alone(e.to)) { return; }
      const hub = inward ? e.to : e.from;
      const key = [hub, inward, e.arrow, e.label].join(' ');
      if (!fans.has(key)) { fans.set(key, { hub, inward, arrow: e.arrow, label: e.label, members: [] }); }
      fans.get(key).members.push({ leaf: inward ? e.from : e.to, index: e.index });
    });
    const drop = new Set();
    const added = [];
    [...fans.values()].filter(fan => fan.members.length > wrapAbove).forEach((fan, n) => {
      const { members, hub, inward, arrow, label } = fan;
      // Boxes are about three times as wide as they are tall, so there are more rows than columns.
      const rows = Math.ceil(members.length / Math.max(2, Math.round(Math.sqrt(members.length * 0.75))));
      added.push(`  subgraph w${n}["${members.length} together"]`);
      added.push('    direction LR');
      members.forEach(({ leaf, index }, i) => {
        drop.add(index);
        added.push(i + rows < members.length ? `    ${leaf} ~~~ ${members[i + rows].leaf}` : `    ${leaf}`);
      });
      added.push('  end');
      added.push(inward ? `  w${n} ${arrow}${label} ${hub}` : `  ${hub} ${arrow}${label} w${n}`);
    });
    return lines.filter((_, index) => !drop.has(index)).concat(added).join('\n');
  }

  async function draw(node, code) {
    if (!init()) {
      node.textContent = code;
      return;
    }
    try {
      const { svg } = await window.mermaid.render('loom-mermaid-' + (counter++), code);
      node.innerHTML = svg;
      node.setAttribute('data-processed', 'true');
    } catch (e) {
      node.classList.add('diagram-error');
      node.textContent = 'Could not draw diagram:\n' + code;
    }
  }

  // Wheel zooms around the pointer, drag pans, the buttons zoom and fit. The listeners are added once per box; a
  // redraw replaces the drawing inside it, so the drawing and buttons are looked up and set up again each time.
  function enablePanZoom(node) {
    const svg = node.querySelector('svg');
    if (!svg) { return; }
    const view = node.loomView || (node.loomView = attachPanZoom(node));
    const size = svg.viewBox && svg.viewBox.baseVal;
    if (size && size.width) {
      svg.style.width = size.width + 'px';
      svg.style.height = size.height + 'px';
    }
    svg.style.maxWidth = 'none';
    svg.style.transformOrigin = '0 0';
    node.appendChild(view.bar);
    view.fit();
  }

  function attachPanZoom(node) {
    node.classList.add('pannable');
    let scale = 1, x = 0, y = 0, drag = null;
    const apply = () => {
      const svg = node.querySelector('svg');
      if (svg) { svg.style.transform = `translate(${x}px, ${y}px) scale(${scale})`; }
    };
    // The whole drawing, centred, and never larger than life.
    const fit = () => {
      const svg = node.querySelector('svg');
      const w = svg ? parseFloat(svg.style.width) : 0, h = svg ? parseFloat(svg.style.height) : 0;
      scale = w && h ? Math.min(1, (node.clientWidth - 16) / w, (node.clientHeight - 16) / h) : 1;
      x = w ? Math.max(0, (node.clientWidth - 16 - w * scale) / 2) : 0;
      y = 0;
      apply();
    };
    const zoomAt = (factor, cx, cy) => {
      const next = Math.min(8, Math.max(0.05, scale * factor));
      x = cx - (cx - x) * (next / scale);
      y = cy - (cy - y) * (next / scale);
      scale = next;
      apply();
    };
    node.addEventListener('wheel', (e) => {
      if (e.target.closest('.pzbar')) { return; }
      e.preventDefault();
      const r = node.getBoundingClientRect();
      zoomAt(e.deltaY < 0 ? 1.15 : 1 / 1.15, e.clientX - r.left, e.clientY - r.top);
    }, { passive: false });
    node.addEventListener('pointerdown', (e) => {
      if (e.target.closest('.pzbar') || e.target.closest('a')) { return; }
      drag = { px: e.clientX, py: e.clientY, x, y };
      node.setPointerCapture(e.pointerId);
      node.classList.add('dragging');
    });
    node.addEventListener('pointermove', (e) => {
      if (!drag) { return; }
      x = drag.x + e.clientX - drag.px;
      y = drag.y + e.clientY - drag.py;
      apply();
    });
    const end = () => { drag = null; node.classList.remove('dragging'); };
    node.addEventListener('pointerup', end);
    node.addEventListener('pointercancel', end);
    const bar = document.createElement('div');
    bar.className = 'pzbar';
    const add = (label, title, fn) => {
      const b = document.createElement('button');
      b.type = 'button'; b.textContent = label; b.title = title;
      b.addEventListener('click', (e) => { e.stopPropagation(); fn(); });
      bar.appendChild(b);
    };
    const select = document.createElement('select');
    select.title = 'Diagram style';
    select.setAttribute('aria-label', 'Diagram style');
    styles.forEach(([id, label]) => select.add(new Option(label, id)));
    select.value = savedStyle();
    select.addEventListener('change', async () => {
      try { window.localStorage.setItem(styleKey, select.value); } catch { /* storage blocked */ }
      await draw(node, restyle(node.loomCode, select.value));
      enablePanZoom(node);
    });
    bar.appendChild(select);
    const mid = () => { const r = node.getBoundingClientRect(); return [r.width / 2, r.height / 2]; };
    add('+', 'Zoom in', () => zoomAt(1.3, ...mid()));
    add('−', 'Zoom out', () => zoomAt(1 / 1.3, ...mid()));
    add('Fit', 'Show the whole diagram', fit);
    return { bar, fit };
  }

  return {
    drawMermaid: async (node, code, pan) => {
      node.loomCode = code;
      await draw(node, pan ? restyle(code, savedStyle()) : code);
      if (pan) {
        // Another diagram on the page may have changed the style since this box was first drawn.
        enablePanZoom(node);
        const select = node.querySelector('.pzbar select');
        if (select) { select.value = savedStyle(); }
      }
    },
    drawMermaidIn: async (root) => {
      const nodes = root.querySelectorAll('.mermaid:not([data-processed])');
      for (const node of nodes) {
        await draw(node, node.textContent);
      }
    },
    copyText: async (text) => {
      try {
        await navigator.clipboard.writeText(text);
      } catch {
        const area = document.createElement('textarea');
        area.value = text;
        document.body.appendChild(area);
        area.select();
        document.execCommand('copy');
        area.remove();
      }
    },
    micSupported: () => !!(window.SpeechRecognition || window.webkitSpeechRecognition),
    startDictation: (ref) => {
      const Recognition = window.SpeechRecognition || window.webkitSpeechRecognition;
      if (!Recognition) { return false; }
      window.loom.stopDictation();
      const recognition = new Recognition();
      recognition.lang = navigator.language || 'en-GB';
      recognition.interimResults = true;
      recognition.continuous = true;
      recognition.onresult = (event) => {
        let text = '';
        for (let i = 0; i < event.results.length; i++) { text += event.results[i][0].transcript; }
        ref.invokeMethodAsync('OnSpeech', text);
      };
      recognition.onerror = (event) => ref.invokeMethodAsync('OnSpeechError', event.error);
      recognition.onend = () => { window.loom.recognition = null; ref.invokeMethodAsync('OnSpeechEnd'); };
      window.loom.recognition = recognition;
      recognition.start();
      return true;
    },
    stopDictation: () => { if (window.loom.recognition) { window.loom.recognition.stop(); } },
    getPref: (key) => { try { return window.localStorage.getItem(key); } catch { return null; } },
    setPref: (key, value) => { try { window.localStorage.setItem(key, value); } catch { /* storage blocked */ } },
    scrollChat: (force) => {
      const last = document.querySelector(".chat .turn:last-child");
      if (!last) { return; }
      const doc = document.documentElement;
      const nearBottom = doc.scrollHeight - (window.scrollY + window.innerHeight) < 260;
      if (force || nearBottom) { last.scrollIntoView({ block: "end", behavior: force ? "smooth" : "auto" }); }
    },
    downloadText: (name, text) => {
      const url = URL.createObjectURL(new Blob([text], { type: "text/markdown" }));
      const a = document.createElement("a");
      a.href = url; a.download = name; a.click();
      URL.revokeObjectURL(url);
    },
    scrollToEnd: (node) => { if (node) { node.scrollTop = node.scrollHeight; } }
  };
})();

window.loomTheme = {
  key: 'loom-theme',
  get() { return document.documentElement.getAttribute('data-theme') || 'default'; },
  set(name) {
    if (name === 'default') { document.documentElement.removeAttribute('data-theme'); } else { document.documentElement.setAttribute('data-theme', name); }
    try { localStorage.setItem('loom-theme', name); } catch (e) { /* storage blocked: theme lasts for this tab only */ }
  }
};
