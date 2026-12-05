(() => {
  const REPO = 'theshubzworld/SliceRing';
  const FALLBACK_VERSION = 'v1.0.0';

  // 1. 4-Theme Studio Switcher (Warm Paper, Matcha Cream, Carbon Dark, Midnight Espresso)
  const THEMES = [
    { id: 'paper', name: 'Warm Paper', swatch: 'linear-gradient(135deg, #fbf8f3 50%, #0d9488 50%)' },
    { id: 'matcha', name: 'Matcha Cream', swatch: 'linear-gradient(135deg, #f5f9f3 50%, #10b981 50%)' },
    { id: 'dark', name: 'Carbon Dark', swatch: 'linear-gradient(135deg, #0c0d12 50%, #14b8a6 50%)' },
    { id: 'espresso', name: 'Midnight Espresso', swatch: 'linear-gradient(135deg, #1c1612 50%, #2dd4bf 50%)' },
  ];

  const root = document.documentElement;
  const themeBadge = document.getElementById('shot-theme-badge');

  function applyTheme(id) {
    const valid = THEMES.find((t) => t.id === id) || THEMES[0];
    root.dataset.theme = valid.id;
    localStorage.setItem('slicering-site-theme', valid.id);

    document.querySelectorAll('.theme-dot').forEach((dot) => {
      dot.classList.toggle('active', dot.dataset.setTheme === valid.id);
    });
    document.querySelectorAll('#theme-grid .swatch-btn').forEach((btn) => {
      btn.classList.toggle('active', btn.dataset.setTheme === valid.id);
    });
    if (themeBadge) themeBadge.textContent = `Site · ${valid.name}`;
  }

  document.querySelectorAll('.theme-dot').forEach((dot) => {
    dot.addEventListener('click', () => applyTheme(dot.dataset.setTheme));
  });

  const themeGrid = document.getElementById('theme-grid');
  if (themeGrid) {
    THEMES.forEach((t) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'swatch-btn';
      btn.dataset.setTheme = t.id;
      btn.innerHTML = `<span class="swatch-dot" style="background:${t.swatch}"></span><span>${t.name}</span>`;
      btn.addEventListener('click', () => applyTheme(t.id));
      themeGrid.appendChild(btn);
    });
  }

  applyTheme(localStorage.getItem('slicering-site-theme') || 'paper');

  // 2. Interactive Hero Radial Wheel inside Studio Monitor
  const WHEEL_MODES = {
    mp4: {
      monitorTitle: 'SliceRing · Explorer Selection · demo_clip.mp4',
      leftBadge: 'Trigger · Tap + Hold Space',
      rightBadge: 'MP4 · 6 Slices Ready',
      status: 'Hold Space · Hover & Release',
      hubBadge: 'MP4',
      hubName: 'demo_clip.mp4',
      slices: [
        { label: 'Compress', desc: 'H.264/AAC presets (Small, Balanced, High)', est: '~55% size' },
        { label: 'Target MB', desc: 'Auto-compute exact bitrate for 8 / 25 / 100 MB', est: '≤ 8 MB' },
        { label: 'Trim', desc: 'Dual-handle visual trimmer with live frame preview', est: 'Lossless' },
        { label: 'Partition', desc: '10s / 15s / 30s / custom N parts + overlap', est: 'Multi-clip' },
        { label: 'To GIF', desc: 'Two-pass palette-optimized crisp animated GIF', est: '15 fps' },
        { label: 'To MP3', desc: 'Extract studio-quality 192 kbps MP3 audio', est: 'Audio only' },
      ],
    },
    wav: {
      monitorTitle: 'SliceRing · Audio Studio · vocal_take.wav',
      leftBadge: 'Audio Waveform + Playback',
      rightBadge: 'WAV · Lossless Copy',
      status: 'Waveform Trim · Silence Split',
      hubBadge: 'WAV',
      hubName: 'vocal_take.wav',
      slices: [
        { label: 'Trim Audio', desc: 'Visual waveform trimmer with built-in Play Selection', est: 'Waveform' },
        { label: 'Partition', desc: 'Slice into 10s, 15s, 30s, or custom overlapping chunks', est: 'N parts' },
        { label: 'Silence Cut', desc: 'Auto-detect pauses and export separate vocal phrases', est: 'Auto-cut' },
        { label: 'To MP3', desc: 'Fast VBR MP3 export via bundled FFmpeg', est: '~12% size' },
        { label: 'Normalize', desc: 'EBU R128 broadcast loudness normalization', est: '-16 LUFS' },
        { label: 'Zip', desc: 'Create collision-safe ZIP archive beside original', est: 'Built-in' },
      ],
    },
    png: {
      monitorTitle: 'SliceRing · Live Exact-KB Image Compressor',
      leftBadge: 'Exact Real KB via ImageMagick',
      rightBadge: 'PNG → 184 KB (-89%)',
      status: 'Live KB Slider · Target Auto-Fit',
      hubBadge: 'PNG',
      hubName: 'hero_shot.png',
      slices: [
        { label: 'Live KB...', desc: 'Exact live KB readout, Hold-to-Compare & Target-KB auto-fit', est: '184 KB' },
        { label: 'To WebP', desc: 'Instant modern WebP conversion for web speed', est: '~28% size' },
        { label: 'Resize', desc: 'Cleanly fit within 1920px, 1280px, or 800px', est: 'Aspect lock' },
        { label: 'To ICO', desc: 'Export multi-size Windows app icon (16–256px)', est: 'Multi-res' },
        { label: 'Strip EXIF', desc: 'Scrub camera GPS & private metadata cleanly', est: 'Private' },
        { label: 'Zip', desc: 'Archive selected images without touching originals', est: 'Built-in' },
      ],
    },
    pdf: {
      monitorTitle: 'SliceRing · Ghostscript High-DPI PDF Suite',
      leftBadge: 'Anti-Aliased 300 / 600 DPI',
      rightBadge: 'PDF · 100% Local',
      status: 'No Cloud Uploads · Instant Undo',
      hubBadge: 'PDF',
      hubName: 'deck_final.pdf',
      slices: [
        { label: 'To PNG', desc: 'Render every page as crisp 300 or 600 DPI PNG', est: '600 DPI' },
        { label: 'Compress', desc: 'Screen (72), Ebook (150), or Print (300) presets', est: '~45% size' },
        { label: 'Split Pages', desc: 'Burst every page into its own standalone PDF', est: '1 / page' },
        { label: 'Merge PDFs', desc: 'Combine 2+ selected PDFs into one clean document', est: '2+ files' },
        { label: 'Zip', desc: 'Bundle documents into an auto-numbered ZIP', est: 'Built-in' },
        { label: 'Copy Path', desc: 'Copy full file path(s) straight to clipboard', est: 'Instant' },
      ],
    },
  };

  let activeMode = 'mp4';
  let activeSlice = 0;

  function sectorPath(cx, cy, rIn, rOut, a0, a1) {
    const rad = (d) => (d * Math.PI) / 180;
    const x1 = cx + rOut * Math.cos(rad(a0));
    const y1 = cy + rOut * Math.sin(rad(a0));
    const x2 = cx + rOut * Math.cos(rad(a1));
    const y2 = cy + rOut * Math.sin(rad(a1));
    const x3 = cx + rIn * Math.cos(rad(a1));
    const y3 = cy + rIn * Math.sin(rad(a1));
    const x4 = cx + rIn * Math.cos(rad(a0));
    const y4 = cy + rIn * Math.sin(rad(a0));
    return `M ${x1.toFixed(1)} ${y1.toFixed(1)} A ${rOut} ${rOut} 0 0 1 ${x2.toFixed(1)} ${y2.toFixed(1)} L ${x3.toFixed(1)} ${y3.toFixed(1)} A ${rIn} ${rIn} 0 0 0 ${x4.toFixed(1)} ${y4.toFixed(1)} Z`;
  }

  function renderHeroWheel() {
    const svg = document.getElementById('hero-wheel-svg');
    if (!svg) return;
    const m = WHEEL_MODES[activeMode];
    const cx = 200;
    const cy = 200;
    const rOut = 166;
    const rIn = 72;
    const hubR = 57;
    const gap = 4.6;

    let out = `<circle cx="${cx}" cy="${cy}" r="${rOut + 10}" fill="#0c1119" stroke="#253145" stroke-width="1.5"/>`;

    m.slices.forEach((s, i) => {
      const a0 = -120 + i * 60 + gap / 2;
      const a1 = -120 + (i + 1) * 60 - gap / 2;
      const mid = (((a0 + a1) / 2) * Math.PI) / 180;
      const active = i === activeSlice;
      const lift = active ? 9 : 0;
      const scx = cx + lift * Math.cos(mid);
      const scy = cy + lift * Math.sin(mid);
      const d = sectorPath(scx, scy, rIn, rOut, a0, a1);
      const tx = scx + ((rIn + rOut) / 2) * Math.cos(mid);
      const ty = scy + ((rIn + rOut) / 2) * Math.sin(mid) + 4.5;

      out += `
        <g class="hero-slice-g" data-slice="${i}">
          <path d="${d}" fill="${active ? '#14b8a6' : '#161e2c'}" stroke="${active ? '#99f6e4' : '#2e3c54'}" stroke-width="${active ? 2 : 1.2}"/>
          <text x="${tx.toFixed(1)}" y="${ty.toFixed(1)}" text-anchor="middle" font-family="Plus Jakarta Sans, Segoe UI, sans-serif" font-size="12.5" font-weight="${active ? 800 : 600}" fill="${active ? '#041618' : '#e2e8f0'}">${s.label}</text>
        </g>`;
    });

    out += `
      <circle cx="${cx}" cy="${cy}" r="${hubR}" fill="#090d14" stroke="#5eead4" stroke-width="2.2"/>
      <text x="${cx}" y="${cy - 14}" text-anchor="middle" font-family="JetBrains Mono, monospace" font-size="10.5" font-weight="800" fill="#5eead4">${m.hubBadge}</text>
      <text x="${cx}" y="${cy + 6}" text-anchor="middle" font-family="Plus Jakarta Sans, Segoe UI, sans-serif" font-size="11.5" font-weight="700" fill="#f8fafc">${m.hubName}</text>
      <text x="${cx}" y="${cy + 23}" text-anchor="middle" font-family="JetBrains Mono, monospace" font-size="9" fill="#94a3b8">Release to run</text>
    `;

    svg.innerHTML = out;
    svg.querySelectorAll('.hero-slice-g').forEach((g) => {
      const idx = Number(g.dataset.slice);
      const select = () => {
        if (activeSlice === idx) return;
        activeSlice = idx;
        renderHeroWheel();
      };
      g.addEventListener('mouseenter', select);
      g.addEventListener('click', select);
    });

    const cur = m.slices[activeSlice] || m.slices[0];
    const el = (id) => document.getElementById(id);
    if (el('monitor-title')) el('monitor-title').textContent = m.monitorTitle;
    if (el('wipe-badge-left')) el('wipe-badge-left').textContent = m.leftBadge;
    if (el('wipe-badge-right')) el('wipe-badge-right').textContent = m.rightBadge;
    if (el('dock-status')) el('dock-status').textContent = m.status;
    if (el('wheel-desc-title')) el('wheel-desc-title').textContent = `${cur.label} · ${m.hubName}`;
    if (el('wheel-desc-sub')) el('wheel-desc-sub').textContent = cur.desc;
    if (el('wheel-desc-est')) el('wheel-desc-est').textContent = cur.est;
  }

  document.querySelectorAll('.dock-tab').forEach((btn) => {
    btn.addEventListener('click', () => {
      activeMode = btn.dataset.mode;
      activeSlice = 0;
      document.querySelectorAll('.dock-tab').forEach((b) => b.classList.toggle('active', b.dataset.mode === activeMode));
      renderHeroWheel();
    });
  });
  renderHeroWheel();

  // 3. Real Screenshot Switcher inside Showcase Panel
  const SHOTS = [
    { id: 'Overview', name: 'Control Center', caption: 'Live interactive hero wheel, backend status & one-click Undo.' },
    { id: 'Wheel_Signal', name: 'Neon Orbit Wheel', caption: 'Single opaque radial ring with zero accidental click-through.' },
    { id: 'Wheel_Daylight', name: 'Frosted Daylight', caption: 'Crisp high-contrast light wheel for bright desktop wallpapers.' },
    { id: 'Wheel_Submenu', name: 'Presets Submenu', caption: 'Clean contextual preset list with size estimates.' },
    { id: 'Designs', name: '6 Wheel Themes', caption: 'Switch designs, scale (90–125%), and motion feel live.' },
    { id: 'Actions', name: 'Actions & Plugins', caption: 'Keep/hide any of 35+ actions or create custom JSON plugins.' },
    { id: 'Trim', name: 'Visual Trimmer', caption: 'Dual-handle slider with live video frames or audio waveform.' },
    { id: 'Toast_Done', name: 'Safe Undo Toast', caption: 'Open file, Show in folder, or Delete last result safely.' },
  ];

  const shotPills = document.getElementById('shot-pills');
  const shotImg = document.getElementById('showcase-shot-img');
  const shotBadge = document.getElementById('shot-name-badge');
  const shotCaption = document.getElementById('shot-caption-text');

  if (shotPills && shotImg) {
    SHOTS.forEach((s, idx) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = `cap-pill-btn${idx === 0 ? ' active' : ''}`;
      btn.textContent = s.name;
      btn.addEventListener('click', () => {
        shotPills.querySelectorAll('.cap-pill-btn').forEach((b) => b.classList.remove('active'));
        btn.classList.add('active');
        shotImg.src = `./screenshots/${s.id}.png`;
        shotImg.alt = `SliceRing — ${s.name}`;
        if (shotBadge) shotBadge.textContent = `View · ${s.name}`;
        if (shotCaption) shotCaption.textContent = s.caption;
      });
      shotPills.appendChild(btn);
    });
  }

  // 4. Tabbed Shortcuts & CLI Reference
  const SHORTCUTS = {
    triggers: [
      { action: 'Hold & Flick Radial Wheel', sub: 'Select files in Explorer / Desktop, tap then hold Space (130 ms), hover & release', keys: ['Space'] },
      { action: 'Drag & Drop onto Wheel', sub: 'Start dragging files anywhere and tap Space to drop directly onto a slice', keys: ['Drag', 'Space'] },
      { action: 'Pinned Click-to-Run Hotkey', sub: 'Opens wheel without holding — click any slice (fully customizable)', keys: ['Ctrl', 'Alt', 'Space'] },
      { action: 'Cancel or Close Wheel', sub: 'Closes immediately with zero changes to selected files', keys: ['Esc'] },
      { action: 'Step Back from Submenu / Page', sub: 'Right-click anywhere on the wheel, submenu, or compact grid', keys: ['Right-Click'] },
      { action: 'Next / Primary Wheel Page', sub: 'Hover More / Back slice or click center hub to page through all actions', keys: ['Hub / More'] },
    ],
    dialogs: [
      { action: 'Live Exact-KB Image Compressor', sub: 'Compress → Live Size (KB)… for real-time KB readout & Target-KB auto-fit', keys: ['Image', 'Live KB'] },
      { action: 'Hold to Compare Original', sub: 'Press and hold Compare inside Live Image Compressor to inspect artifacts', keys: ['Hold Click'] },
      { action: 'Visual Audio & Video Trimmer', sub: 'Drag Start/End handles or slide the whole kept window smoothly', keys: ['Trim'] },
      { action: 'Audio Selection Playback', sub: 'Play exactly the trimmed audio range right over the FFmpeg waveform', keys: ['Play'] },
      { action: 'Custom Partition + Overlap', sub: 'Choose fixed seconds or N equal parts with optional overlap', keys: ['Split', 'Custom'] },
      { action: 'One-Click Safe Undo', sub: 'Delete only the exact output(s) SliceRing just created — originals untouched', keys: ['Undo'] },
    ],
    cli: [
      { action: 'List Actions for Any File Type', sub: 'Inspect matching actions and preset option IDs from terminal', keys: ['slicering list mp4'] },
      { action: 'Live Target-KB Image Compress', sub: 'Binary-search quality to fit cleanly under any KB limit', keys: ['--target-kb 200'] },
      { action: 'Custom WebP / JPG Compression', sub: 'Specify exact quality, scale %, and output format', keys: ['--quality 75 --format webp'] },
      { action: 'Custom Audio / Video Partition', sub: 'Slice media into fixed-second chunks with optional overlap', keys: ['--partition-sec 15'] },
      { action: 'Dry-Run Exact Command Preview', sub: 'Print the exact FFmpeg / ImageMagick / GS command without running', keys: ['--print-command'] },
      { action: 'CLI Safe Undo', sub: 'Remove outputs from the most recent SliceRing job', keys: ['slicering undo'] },
    ],
  };

  const shortcutList = document.getElementById('shortcut-list');
  function renderShortcuts(tabKey) {
    if (!shortcutList) return;
    document.querySelectorAll('.shortcut-tab').forEach((t) => {
      t.classList.toggle('active', t.dataset.tab === tabKey);
    });
    const rows = SHORTCUTS[tabKey] || [];
    shortcutList.innerHTML = rows
      .map(
        (r) => `
      <div class="shortcut-row">
        <div>
          <div class="shortcut-action">${r.action}</div>
          <div class="shortcut-sub">${r.sub}</div>
        </div>
        <div class="kbd-group">${r.keys.map((k) => `<kbd class="key">${k}</kbd>`).join('')}</div>
      </div>`
      )
      .join('');
  }

  document.querySelectorAll('.shortcut-tab').forEach((btn) => {
    btn.addEventListener('click', () => renderShortcuts(btn.dataset.tab));
  });
  renderShortcuts('triggers');

  // 5. Live GitHub Repo & Latest Release Hydration
  async function loadGitHubMeta() {
    try {
      const [repoRes, relRes] = await Promise.all([
        fetch(`https://api.github.com/repos/${REPO}`, { headers: { Accept: 'application/vnd.github+json' } }),
        fetch(`https://api.github.com/repos/${REPO}/releases/latest`, { headers: { Accept: 'application/vnd.github+json' } }),
      ]);

      if (repoRes.ok) {
        const repo = await repoRes.json();
        const starsEl = document.getElementById('repo-stars');
        if (starsEl && typeof repo.stargazers_count === 'number') {
          starsEl.textContent = repo.stargazers_count.toLocaleString();
        }
      }

      if (relRes.ok) {
        const latest = await relRes.json();
        const tag = latest.tag_name || FALLBACK_VERSION;
        const assets = latest.assets || [];
        const setupAsset = assets.find((a) => /setup.*\.exe$/i.test(a.name || ''));
        const portableAsset = assets.find((a) => /^slicering\.exe$/i.test(a.name || '')) || assets.find((a) => /\.exe$/i.test(a.name || ''));

        document.querySelectorAll('[data-latest-version]').forEach((el) => {
          el.textContent = tag;
        });
        if (setupAsset?.browser_download_url) {
          document.querySelectorAll('[data-download-setup]').forEach((a) => a.setAttribute('href', setupAsset.browser_download_url));
          const szEl = document.getElementById('latest-size');
          if (szEl && setupAsset.size) szEl.textContent = `${(setupAsset.size / (1024 * 1024)).toFixed(1)} MB`;
        }
        if (portableAsset?.browser_download_url) {
          document.querySelectorAll('[data-download-portable]').forEach((a) => a.setAttribute('href', portableAsset.browser_download_url));
        }
        const dateEl = document.getElementById('latest-date');
        if (dateEl && latest.published_at) {
          dateEl.textContent = new Date(latest.published_at).toLocaleDateString(undefined, {
            year: 'numeric',
            month: 'short',
            day: 'numeric',
          });
        }
      }
    } catch {
      // Keep graceful static fallbacks
    }
  }

  loadGitHubMeta();
})();
