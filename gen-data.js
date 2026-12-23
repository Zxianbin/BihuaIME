const fs = require('fs');
const cnchar = require('cnchar');
cnchar.use(require('cnchar-order'));
const freqData = require('subtlex-ch-chr/SUBTLEX-CH-CHR.json');
const freq = new Map();
for (const row of freqData.data) freq.set(row.Character, row.CHRCount || 0);

function mapStroke(name) {
  switch (name) {
    case '横': case '提': return '1';
    case '竖': case '竖钩': return '2';
    case '撇': return '3';
    case '点': case '点2': case '捺': return '4';
    default: return '5';
  }
}

const unknown = new Set();
const lines = [];
let noFreq = 0;
for (let cp = 0x4E00; cp <= 0x9FFF; cp++) {
  const ch = String.fromCodePoint(cp);
  let names;
  try { names = cnchar.stroke(ch, 'order', 'name'); } catch (e) { continue; }
  if (!names || !names[0] || !names[0].length) continue;
  const code = names[0].map(n => {
    if (!['横','提','竖','竖钩','撇','点','捺'].includes(n)) unknown.add(n);
    return mapStroke(n);
  }).join('');
  let py = '';
  try { py = cnchar.spell(ch, 'low') || ''; } catch (e) {}
  let f = freq.get(ch);
  if (f === undefined) { f = 0; noFreq++; }
  lines.push([ch, code, String(f), py].join('\t'));
}
fs.writeFileSync('bihua-data.txt', lines.join('\n') + '\n', 'utf8');
console.log('entries:', lines.length, 'noFreq:', noFreq);
console.log('unknown stroke names:', [...unknown].join(' / '));
for (const ch of ['一','二','三','人','你','好','鲸','大','了','是','的','我']) {
  const e = lines.find(l => l[0] === ch);
  console.log(ch, e ? e.split('\t').slice(1).join(' ') : 'MISSING');
}

