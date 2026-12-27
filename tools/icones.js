// Dessine les icônes des applications du dock : node tools/icones.js [planche.png]
// Il faut Playwright. Écrit src/icones/*.png (256 px, au même format que les carrés de Plate.cs).
const { chromium } = require('playwright'), fs = require('fs'), path = require('path');
const lin = (id, a, b, x2 = 0, y2 = 1, mid = '') => `<linearGradient id="${id}" x1="0" y1="0" x2="${x2}" y2="${y2}"><stop stop-color="${a}"/>${mid}<stop offset="1" stop-color="${b}"/></linearGradient>`;
const white = lin('w', '#ffffff', '#e9e9f4');
const R = 62, box = 'x="9" y="9" width="238" height="238" rx="62"';
// Une roue dentée : n dents, rayons du creux et du sommet
const gear = (cx, cy, n, r1, r2, w1, w2) => { let d = ''; for (let i = 0; i < n; i++) { const a = 2 * Math.PI * i / n; for (const [r, o] of [[r1, -w1], [r2, -w2], [r2, w2], [r1, w1]]) d += (d ? 'L' : 'M') + (cx + r * Math.sin(a + o)).toFixed(2) + ',' + (cy - r * Math.cos(a + o)).toFixed(2); } return d + 'Z'; };
const icons = {
  paroles: { bg: ['#ff6aa2', '#7b3ff2'], defs: lin('q', '#ff5c9a', '#7a40f0', .6, 1) + lin('bk', 'rgba(255,255,255,.55)', 'rgba(255,255,255,.18)'),
    art: `<path d="M104,66 H176 A34,34 0 0 1 210,100 V122 A34,34 0 0 1 194,151 V170 C194,176 187,179 183,175 L164,156 H104 A34,34 0 0 1 70,122 V100 A34,34 0 0 1 104,66 Z" fill="url(#bk)" transform="translate(4,-10)"/>
      <g filter="url(#s)"><path d="M82,82 H168 A36,36 0 0 1 204,118 V144 A36,36 0 0 1 168,180 H124 L92,206 C87,210 80,207 80,200 V180 A36,36 0 0 1 46,144 V118 A36,36 0 0 1 82,82 Z" fill="url(#w)"/></g>
      ${[92, 142].map(x => `<path d="M${x + 14},106 A16.5,16.5 0 1 0 ${x + 18},138.4 C${x + 16},147 ${x + 11},152 ${x + 5},155 L${x + 11},162 C${x + 24},155 ${x + 31},142 ${x + 31},123 A17,17 0 0 0 ${x + 14},106 Z" fill="url(#q)" transform="translate(-6,-3)"/>`).join('')}` },
  clips: { bg: ['#ffb347', '#ff2d55'], defs: lin('p', '#ff8a3c', '#ff2d55', .4, 1) + lin('d', '#3a3140', '#1d1822'),
    art: `<g filter="url(#s)"><rect x="44" y="66" width="168" height="124" rx="26" fill="url(#d)"/></g>
      ${[0, 1, 2, 3, 4].map(i => `<rect x="${58 + i * 30.2}" y="75" width="19" height="13" rx="4.5" fill="#fff" opacity=".9"/><rect x="${58 + i * 30.2}" y="168" width="19" height="13" rx="4.5" fill="#fff" opacity=".9"/>`).join('')}
      <rect x="54" y="97" width="148" height="62" rx="11" fill="url(#p)"/><g filter="url(#s2)"><path d="M113,108.5 C113,104 118,101.4 122,103.8 L150,122.6 C154,125.2 154,130.8 150,133.4 L122,152.2 C118,154.6 113,152 113,147.5 Z" fill="url(#w)"/></g>` },
  temps: { bg: ['#8f8cff', '#3b2fd0'], defs: lin('sa', '#ffd55a', '#ff9f1c') + lin('gl', 'rgba(255,255,255,.62)', 'rgba(255,255,255,.26)', 1, 1) + lin('ba', '#ffffff', '#cfcdf5'),
    art: `<g filter="url(#s)"><path d="M83,72 H173 V84 C173,112 141,116 141,128 C141,140 173,144 173,172 V184 H83 V172 C83,144 115,140 115,128 C115,116 83,112 83,84 Z" fill="url(#gl)" stroke="#fff" stroke-opacity=".75" stroke-width="3"/></g>
      <path d="M94,97 H162 C156,112 134,117 129.500,129 H126.500 C122,117 100,112 94,97 Z" fill="url(#sa)"/><rect x="126.600" y="126" width="2.800" height="34" fill="#ffb52e"/><path d="M93,181 C93,166 113,152 128,152 C143,152 163,166 163,181 Z" fill="url(#sa)"/>
      <path d="M95,84 C95,104 114,111 119,121" fill="none" stroke="#fff" stroke-opacity=".7" stroke-width="4" stroke-linecap="round"/>
      <g filter="url(#s2)"><rect x="68" y="54" width="120" height="22" rx="11" fill="url(#ba)"/><rect x="68" y="180" width="120" height="22" rx="11" fill="url(#ba)"/></g>` },
  notes: { bg: ['#ffffff', '#eceaf0'], defs: lin('t', '#ffdc5e', '#ffb300') + lin('pe', '#ffcf3f', '#ff9500', 1, 0) + lin('bo', '#ffe08a', '#f3b84a', 1, 0),
    art: `<path d="M9,71 A62,62 0 0 1 71,9 H185 A62,62 0 0 1 247,71 V80 H9 Z" fill="url(#t)" clip-path="url(#c)"/><rect x="9" y="80" width="238" height="2" fill="#000" opacity=".1"/>
      ${[0, 1, 2, 3, 4, 5, 6, 7, 8].map(i => `<circle cx="${32 + i * 24}" cy="95" r="3.200" fill="#b9b6c2"/>`).join('')}
      ${[[124, 160], [155, 118], [186, 84]].map(([y, w]) => `<rect x="42" y="${y}" width="${w}" height="8" rx="4" fill="#c9c6d2"/>`).join('')}
      <g filter="url(#s)" transform="translate(-9,3) rotate(45 176 166)"><path d="M163,96 A13,10 0 0 1 189,96 V108 H163 Z" fill="#ff6b81"/><rect x="163" y="106" width="26" height="12" fill="#d8d8e0"/><rect x="163" y="118" width="26" height="80" fill="url(#pe)"/><rect x="171.500" y="118" width="9" height="80" fill="#fff" opacity=".28"/><path d="M163,198 H189 L178,223 C177,225.500 175,225.500 174,223 Z" fill="#ffe3b8"/><path d="M171.200,215 H180.800 L178,223 C177,225.500 175,225.500 174,223 Z" fill="#3a3a44"/></g>` },
  fichiers: { bg: ['#ffffff', '#dfe7f2'], defs: lin('f1', '#3aa0f5', '#1672d8') + lin('f2', '#7fd0ff', '#2f97f2') + lin('pa', '#ffffff', '#e6eaf2'),
    art: `<path d="M46,84 A18,18 0 0 1 64,66 H102 C108,66 112,68 116,72 L125,81 H192 A18,18 0 0 1 210,99 V170 H46 Z" fill="url(#f1)"/>
      <g filter="url(#s2)"><rect x="60" y="92" width="136" height="70" rx="9" fill="url(#pa)"/></g>
      <g filter="url(#s)"><path d="M44,122 A16,16 0 0 1 60,106 H196 A16,16 0 0 1 212,122 V176 A20,20 0 0 1 192,196 H64 A20,20 0 0 1 44,176 Z" fill="url(#f2)"/></g><path d="M46,122 A14.500,14.500 0 0 1 60,107.500 H196 A14.500,14.500 0 0 1 210,122" fill="none" stroke="#fff" stroke-opacity=".6" stroke-width="2.500"/>
      <g fill="none" stroke="#fff" stroke-width="8" stroke-linecap="round" filter="url(#s3)"><path d="M101,129 V142 M155,129 V142"/><path d="M92,161 C109,179 147,179 164,161"/></g>` },
  reglages: { bg: ['#a9adb8', '#5b5f6b'], defs: lin('g1', '#f7f8fb', '#c3c7d2') + lin('g2', '#6d7280', '#474b57'),
    art: `<g filter="url(#s)"><path d="${gear(128, 128, 16, 72, 86, .115, .07)}" fill="url(#g1)" stroke="url(#g1)" stroke-width="6" stroke-linejoin="round"/></g><circle cx="128" cy="128" r="60" fill="url(#g2)"/>
      <g filter="url(#s2)">${[0, 120, 240].map(a => `<rect x="120.500" y="66" width="15" height="54" fill="url(#g1)" transform="rotate(${a} 128 128)"/>`).join('')}<circle cx="128" cy="128" r="60" fill="none" stroke="url(#g1)" stroke-width="9"/><circle cx="128" cy="128" r="21" fill="url(#g1)"/></g><circle cx="128" cy="128" r="9.500" fill="#4c505c"/>` },
  fenetres: { bg: ['#3ec6e0', '#0a5fd8'], defs: lin('a1', 'rgba(255,255,255,.6)', 'rgba(255,255,255,.3)') + lin('ti', '#eef1f7', '#d9deea'),
    art: `<g filter="url(#s2)"><rect x="98" y="54" width="112" height="80" rx="14" fill="url(#a1)"/></g><g filter="url(#s2)"><rect x="112" y="138" width="98" height="66" rx="14" fill="url(#a1)"/></g>
      <g filter="url(#s)"><rect x="44" y="78" width="124" height="100" rx="16" fill="url(#w)"/></g><path d="M44,94 A16,16 0 0 1 60,78 H152 A16,16 0 0 1 168,94 V102 H44 Z" fill="url(#ti)"/>${['#ff5f57', '#febc2e', '#28c840'].map((c, i) => `<circle cx="${60 + i * 15}" cy="90" r="5" fill="${c}"/>`).join('')}
      <rect x="57" y="114" width="42" height="50" rx="8" fill="#8fc4ff"/><rect x="108" y="116" width="46" height="8" rx="4" fill="#c5cbd9"/><rect x="108" y="133" width="46" height="8" rx="4" fill="#c5cbd9"/><rect x="108" y="150" width="30" height="8" rx="4" fill="#c5cbd9"/>` },
  rechercher: { bg: ['#ffffff', '#dcdfe8'], defs: lin('ri', '#7c8294', '#3d4252', 1, 1) + lin('le', '#d9f1ff', '#7cc4ff', .6, 1),
    art: `<g filter="url(#s)"><path d="M160,160 L198,198" stroke="url(#ri)" stroke-width="27" stroke-linecap="round"/><circle cx="112" cy="112" r="58" fill="url(#le)" stroke="url(#ri)" stroke-width="16"/></g><path d="M76,104 A38,38 0 0 1 106,75" fill="none" stroke="#fff" stroke-opacity=".9" stroke-width="9" stroke-linecap="round"/>` },
};
const svg = i => `<svg xmlns="http://www.w3.org/2000/svg" width="256" height="256" viewBox="0 0 256 256"><defs>${white}${i.defs}${lin('bg', i.bg[0], i.bg[1])}${lin('rim', 'rgba(255,255,255,.75)', 'rgba(255,255,255,.12)')}
  <radialGradient id="sh" cx=".5" cy="0" r=".9"><stop stop-color="#fff" stop-opacity=".28"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient><clipPath id="c"><rect ${box}/></clipPath>
  <filter id="s" x="-30%" y="-30%" width="160%" height="170%"><feDropShadow dx="0" dy="6" stdDeviation="7" flood-color="#0a0520" flood-opacity=".34"/></filter><filter id="s3" x="-20%" y="-20%" width="140%" height="150%"><feDropShadow dx="0" dy="1.5" stdDeviation="1.500" flood-color="#0a3a80" flood-opacity=".35"/></filter><filter id="s2" x="-40%" y="-40%" width="180%" height="190%"><feDropShadow dx="0" dy="3" stdDeviation="3.500" flood-color="#0a0520" flood-opacity=".3"/></filter></defs>
  <rect ${box} fill="url(#bg)"/><rect ${box} fill="url(#sh)"/><g clip-path="url(#c)">${i.art}</g><rect x="10.200" y="10.200" width="235.600" height="235.600" rx="60.800" fill="none" stroke="${i.bg[0] === '#ffffff' ? 'rgba(20,20,40,.13)' : 'url(#rim)'}" stroke-width="2.400"/></svg>`;
(async () => {
  const b = await chromium.launch(), p = await b.newPage({ viewport: { width: 256, height: 256 } }), out = path.join(__dirname, '../src/icones'); fs.mkdirSync(out, { recursive: true });
  for (const n in icons) { await p.setContent(`<body style="margin:0">${svg(icons[n])}`); await p.screenshot({ path: path.join(out, n + '.png'), omitBackground: true }); }
  if (process.argv[2]) {
    const img = (n, s) => `<img src="data:image/png;base64,${fs.readFileSync(path.join(out, n + '.png')).toString('base64')}" width=${s} height=${s} style="margin:6px">`; await p.setViewportSize({ width: 1090, height: 760 });
    await p.setContent(`<body style="margin:0;background:#2a2a2e"><div>${Object.keys(icons).map(n => img(n, 256)).join('').replace(/margin:6px/g, 'margin:4px')}</div><div style="padding:8px">${Object.keys(icons).map(n => img(n, 50)).join('')}</div><div style="padding:8px;background:#f2f2f5">${Object.keys(icons).map(n => img(n, 50)).join('')}</div></body>`); await p.screenshot({ path: process.argv[2] });
  }
  await b.close();
})();
