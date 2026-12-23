window.loom = (() => {
  let counter = 0;
  let ready = false;

  function init() {
    if (ready || !window.mermaid) { return ready; }
    window.mermaid.initialize({ startOnLoad: false, securityLevel: 'strict', theme: 'default' });
    ready = true;
    return true;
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

  // Wheel zooms around the pointer, drag pans, the buttons zoom and reset.
  function enablePanZoom(node) {
    const svg = node.querySelector('svg');
    if (!svg || node.dataset.pz) { return; }
    node.dataset.pz = '1';
    svg.style.maxWidth = 'none';
    svg.style.transformOrigin = '0 0';
    node.classList.add('pannable');
    let scale = 1, x = 0, y = 0, drag = null;
    const apply = () => { svg.style.transform = `translate(${x}px, ${y}px) scale(${scale})`; };
    const zoomAt = (factor, cx, cy) => {
      const next = Math.min(8, Math.max(0.15, scale * factor));
      x = cx - (cx - x) * (next / scale);
      y = cy - (cy - y) * (next / scale);
      scale = next;
      apply();
    };
    node.addEventListener('wheel', (e) => {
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
    const mid = () => { const r = node.getBoundingClientRect(); return [r.width / 2, r.height / 2]; };
    add('+', 'Zoom in', () => zoomAt(1.3, ...mid()));
    add('−', 'Zoom out', () => zoomAt(1 / 1.3, ...mid()));
    add('Fit', 'Reset view', () => { scale = 1; x = 0; y = 0; apply(); });
    node.appendChild(bar);
    apply();
  }

  return {
    drawMermaid: async (node, code, pan) => { await draw(node, code); if (pan) { enablePanZoom(node); } },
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
