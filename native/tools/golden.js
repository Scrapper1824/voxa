// Generates native/Voxa.Tests/golden.json by running the real JS pipeline from
// the repo-root index.html over a fixed list of inputs. Run: node native/tools/golden.js
'use strict';
const fs = require('fs');
const path = require('path');

const root = path.resolve(__dirname, '..', '..');
const src = fs.readFileSync(path.join(root, 'index.html'), 'utf8').replace(/\r\n/g, '\n');
const lines = src.split('\n');

// A definition starts at column 0 and runs until the next line that starts a
// new top-level statement (continuation lines in index.html are indented).
const TOP = /^(async function |function |const |let |var |\/\*|<\/script)/;
function grab(startRe) {
  const i = lines.findIndex(l => startRe.test(l));
  if (i < 0) throw new Error('not found: ' + startRe);
  let j = i + 1;
  while (j < lines.length && !TOP.test(lines[j]) && lines[j].trim() !== '') j++;
  return lines.slice(i, j).join('\n');
}
const fnDef = n => grab(new RegExp('^(async )?function ' + n + '\\('));
const constDef = n => grab(new RegExp('^const ' + n + '='));

const pieces = [
  constDef('MODES'), constDef('FILL'), constDef('SMART'), constDef('NEEDAI'),
  fnDef('words'), fnDef('applyDict'), fnDef('applySnips'), fnDef('basic'),
  fnDef('voiceCmds'), fnDef('fixTokens'), fnDef('finish'),
  fnDef('wavPcm'), grab(/^const FRAME=/), fnDef('frameRms'), fnDef('speechStats'), fnDef('pcmWav'),
  constDef('SILENCE_PHRASES'), constDef('hnorm'), fnDef('isHintEcho'), fnDef('isJunk'), fnDef('stripTrailingEcho'),
];
// st defaults exactly as declared in index.html (the line starting "let st=").
const stDecl = grab(/^let st=/);

const harness = `
${stDecl}
const DEFAULT_ST=JSON.parse(JSON.stringify(st));
let phase='idle',full=false,watcher=null,D={};
const performance={now:()=>0};
function setState(){} function ui(){} function toast(m){__toast=m} function save(){} function renderRecent(){} function log(){}
const $=()=>({});
let __sel='',__reply=null,__calls=[],__toast=null;
async function grabSelection(){return __sel}
async function ai(prompt,big){__calls.push({prompt,big});return __reply}
async function paste(){return true}
${pieces.join('\n')}
return {
  reset(){st=JSON.parse(JSON.stringify(DEFAULT_ST))},
  get st(){return st},
  setSel(v){__sel=v}, setReply(v){__reply=v}, takeCalls(){const c=__calls;__calls=[];return c},
  MODES,FILL,SMART,NEEDAI,words,applyDict,applySnips,basic,voiceCmds,fixTokens,finish,
  wavPcm,speechStats,pcmWav,hnorm,isJunk,stripTrailingEcho,isHintEcho
};`;
const J = new Function(harness)();
J.reset();
const DEFAULT_DICT = J.st.dict.map(d => ({ from: d.from, to: d.to }));
const DEFAULT_SNIPS = J.st.snips.map(n => ({ trigger: n.trigger, text: n.text }));

const cases = [];
const add = (fn, args, expected) => cases.push({ fn, args, expected });

// ---------- phrases ----------
const phrases = [
  '', '   ', 'hello', 'hello there', 'um hello there', 'uh, so I was thinking',
  'ummm I mean we should go', 'erm, sort of maybe kind of yes', 'you know what, uhm, fine',
  'hello , world ! how are you ?', 'this  has   many    spaces', 'already ends with a period.',
  'question?', 'wow!', 'um', 'um uh erm', 'send it tomorrow umbrella', 'the album is great',
  'sounds good new line thanks press enter', 'first line new line second line',
  'first paragraph new paragraph second paragraph', 'next line please', 'dear sam, new paragraph, thanks.',
  'call me later. New Line. ok', 'hit enter', 'say hi press enter.', 'please press enter now',
  'type this then press   Enter!!', 'end with new line', 'end with new paragraph', 'end new line new paragraph',
  'coffee at 2, actually 3', 'meet at noon no wait at one', 'scratch that, send it friday',
  'i would rather not', 'one eggs two milk', 'first buy bread second buy milk', 'one thing only',
  'two then one', 'the first and the second', 'factually correct', 'someone has two cats',
  'use claude code and n eight n', 'Claude Code is great', 'CLAUDE CODE', 'claude coder', 'go high level crm',
  'here is my booking link.', 'here is my booking link!', 'here is My Booking Link', 'my booking links',
  'café and naïve', 'über cool', 'é start', 'ß strasse', 'ñandú runs', 'i think so',
  'hey voxa make this shorter', 'okay Voxa, write a haiku about rain', 'ok voxa. reply yes', 'hey, voxa! translate to french',
  'hey voxanna do it', 'hey there voxa', 'Hey Voxa', 'hey voxa new line test',
  'this is a fairly long sentence that has many words in it', 'um this is a fairly long sentence that has many words in it',
  'please send the quarterly report to the team about claude code', 'line one\nline two', 'tab\there',
  'it costs $5 and $& more', 'Thanks for watching!', 'you', 'so',
  "don't stop believing", 'e.g. this, i.e. that', '[[NL]] starts with token', 'a [[NP]] b [[NL]] c',
];
const dicts = [
  DEFAULT_DICT,
  [{ from: 'c sharp', to: 'C#' }, { from: '', to: 'ignored' }, { from: 'dot net', to: '.NET' }],
  [{ from: 'price', to: '$5 off' }, { from: 'wrap', to: '<$&>' }, { from: 'pre', to: "[$`|$']" }, { from: 'dd', to: '$$ $1 $<x>' }],
  [{ from: 'café', to: 'Cafe' }, { from: 'a.b', to: 'AB' }, { from: '(x)', to: 'X' }, { from: 'c++', to: 'CPP' }],
];
const dictInputs = [
  'use claude code and n eight n', 'I love c sharp and dot net', 'the price is right, wrap it, prefer pre', 'add dd here',
  'café time', 'café', 'a.b and axb', 'call (x) now', 'i like c++ a lot', 'GO HIGH LEVEL', 'claude codes',
];
const snipSets = [
  DEFAULT_SNIPS,
  [{ trigger: 'sig', text: 'Best, Sam' }, { trigger: '', text: 'nope' }, { trigger: 'price', text: 'It is $20 ($& incl.)' }],
];
const snipInputs = ['here is my booking link.', 'my booking link! thanks', 'sig.', 'sign here sig', 'the price. ok', 'My Booking Link!!'];

for (const p of phrases) {
  add('words', [p], J.words(p));
  add('basic', [p], J.basic(p));
  add('fixTokens', [p], J.fixTokens(p));
  const v = J.voiceCmds(p); add('voiceCmds', [p], { text: v.s, enter: v.enter });
  add('needsAi', [p], J.NEEDAI.test(p));
  add('fixTokens', [v.s], J.fixTokens(v.s));
  J.reset(); add('applyDict', [p, DEFAULT_DICT], J.applyDict(p));
  J.reset(); add('applySnips', [p, DEFAULT_SNIPS], J.applySnips(p));
}
for (const d of dicts) for (const s of dictInputs.concat(phrases.slice(40, 50))) {
  J.reset(); J.st.dict = d; add('applyDict', [s, d], J.applyDict(s));
}
for (const n of snipSets) for (const s of snipInputs) {
  J.reset(); J.st.snips = n; add('applySnips', [s, n], J.applySnips(s));
}

// ---------- finish: modes, wake, selection, AI reply ----------
const finishRuns = [];
const modes = J.MODES.map(m => m.id);
const finishPhrases = [
  'um hello there', 'sounds good new line press enter', 'end with new paragraph',
  'this is a fairly long sentence that has many words in it', 'coffee at 2, actually 3',
  'please send the quarterly report to the team about claude code', 'here is my booking link.',
  'one eggs two milk', 'dear sam new paragraph thanks for the help with claude code new line press enter',
  'hey voxa make this shorter', 'okay Voxa, write a haiku about rain', 'hey there voxa',
];
const replies = [null, 'use claude code [[NL]] ok', '  Polished text.  '];
for (const mode of modes) for (const raw of finishPhrases) for (const reply of replies) {
  finishRuns.push({ raw, cfg: { mode, aiClean: true, custom: 'Be a pirate.', wake: 'Voxa' }, sel: '', reply });
}
for (const raw of ['hey voxa make this shorter', 'ok voxa. reply yes', 'Hey Voxa']) for (const sel of ['', 'Some selected text.']) for (const reply of [null, 'Rewritten.']) {
  finishRuns.push({ raw, cfg: { mode: 'clean', aiClean: true, custom: '', wake: 'Voxa' }, sel, reply });
}
for (const raw of ['this is a fairly long sentence that has many words in it', 'coffee at 2, actually 3']) {
  finishRuns.push({ raw, cfg: { mode: 'clean', aiClean: false, custom: '', wake: 'Voxa' }, sel: '', reply: 'x' });
  finishRuns.push({ raw, cfg: { mode: 'email', aiClean: false, custom: '', wake: 'Voxa' }, sel: '', reply: 'x' });
}
for (const wake of ['Jarvis', 'Hey-Bot!', '']) for (const raw of ['hey jarvis do it', 'hey heybot do it', 'hey do it', 'hey  do it please now']) {
  finishRuns.push({ raw, cfg: { mode: 'clean', aiClean: true, custom: '', wake }, sel: '', reply: 'R' });
}
// empty dict -> "(none)"; dict with empty "to"
finishRuns.push({ raw: 'please write a long enough message for the email mode now', cfg: { mode: 'email', aiClean: true, custom: '', wake: 'Voxa' }, dict: [], sel: '', reply: 'x' });
finishRuns.push({ raw: 'please write a long enough message for the custom mode now', cfg: { mode: 'custom', aiClean: true, custom: 'Rhyme.', wake: 'Voxa' }, dict: [{ from: '', to: 'Zed' }, { from: 'q', to: '' }], sel: '', reply: 'x' });

(async () => {
  for (const r of finishRuns) {
    J.reset();
    Object.assign(J.st.cfg, r.cfg);
    if (r.dict) J.st.dict = r.dict;
    J.setSel(r.sel); J.setReply(r.reply);
    await J.finish(r.raw, 1);
    const calls = J.takeCalls();
    const h = J.st.hist[0];
    // dict/snips are omitted when they are the defaults from index.html's st (the test supplies those).
    add('finish', [{ raw: r.raw, cfg: r.cfg, dict: r.dict || null, sel: r.sel, reply: r.reply }], {
      prompt: calls.length ? calls[0].prompt : null,
      big: calls.length ? calls[0].big : null,
      out: h ? h.out : null,
    });
  }

  // ---------- hallucination ----------
  const hints = ['Claude Code', 'n8n', 'GoHighLevel'];
  const junk = [
    'Claude Code. Claude Code. Claude Code. C 12', 'Claude Code. Claude Code. Claude Code. Claude Code. Claude Code. C 12',
    'Thank you.', 'Okay', 'Thanks', '好', 'Thanks for watching!', 'you', '', 'Thank you so much for the help.',
    'Send the Claude Code update to n8n tomorrow.', 'Cora on the.', 'n8n', 'n8n GoHighLevel', 'Claude Code. Claude Code.',
    'Subtitles by the Amara.org community.', '...', '  You.  ', 'So!', 'Please subscribe', 'thank you for watching.',
    'n8n n8n abcd', 'n8n n8n abcde', 'GoHighLevel, GoHighLevel', 'Claude Code Claude Codex', 'Ünïcödé ok',
  ];
  for (const s of junk) { add('isJunk', [s, hints], J.isJunk(s, hints)); add('isJunk', [s, []], J.isJunk(s, [])); add('hnorm', [s], J.hnorm(s)); }
  const echo = [
    'It needs something to make it look cleaner, if you know what I mean. Claude Code. Claude Code. Claude Code. Claude Code. Claude Code. C 12',
    'Send it to Claude Code.', 'Hello. n8n. n8n. n8n.', 'Hello there. Hello there.', 'Ping Claude Code n8n',
    'Hi\tn8n n8n', 'Done.   GoHighLevel GoHighLevel x', 'n8n n8n', 'A. n8n. n8n. abcde',
  ];
  for (const s of echo) { add('stripTrailingEcho', [s, hints], J.stripTrailingEcho(s, hints)); add('stripTrailingEcho', [s, []], J.stripTrailingEcho(s, [])); }

  // ---------- speech gate ----------
  const sine = (amp, n, phase0 = 0) => Array.from({ length: n }, (_, i) => Math.trunc(amp * Math.sin(2 * Math.PI * 440 * (i + phase0) / 16000)));
  const sigs = {
    zeros: new Array(16000).fill(0),
    tone: sine(3000, 16000),
    quiet: sine(500, 16000),
    click: (() => { const a = new Array(16000).fill(0); for (let i = 8000; i < 8480; i++) a[i] = 20000; return a; })(),
    padded: new Array(16000).fill(0).concat(sine(3000, 16000), new Array(32000).fill(0)),
    short: sine(3000, 479),
    ragged: sine(3000, 16000 + 123),
    edge: new Array(480).fill(600).concat(new Array(480 * 7).fill(400)),
  };
  for (const [name, a] of Object.entries(sigs)) {
    const pcm = Int16Array.from(a);
    const s = J.speechStats(pcm);
    const b64 = Buffer.from(pcm.buffer).toString('base64'); // Int16 little-endian
    // trim: the [from, to) range transcribe() sends, only when there is speech (as in transcribe()).
    const trim = s.speech ? [Math.max(0, s.first - 4800), Math.min(pcm.length, s.last + 4800)] : null;
    add('speechStats', [name, b64], { ...s, trim });
  }
  const small = Int16Array.from([0, 1, -1, 32767, -32768, 1234, -4321]);
  const wav = J.pcmWav(small);
  add('pcmWav', [Array.from(small)], Buffer.from(wav).toString('base64'));
  add('wavPcm', [Buffer.from(wav).toString('base64')], Array.from(J.wavPcm(wav)));

  // ---------- constants ----------
  add('defaults', [], { dict: DEFAULT_DICT, snips: DEFAULT_SNIPS });
  add('modes', [], J.MODES.map(m => ({ id: m.id, n: m.n, d: m.d, p: m.p })));
  add('smart', [], J.SMART);

  const out = path.join(root, 'native', 'Voxa.Tests', 'golden.json');
  fs.writeFileSync(out, '[\n' + cases.map(c => JSON.stringify(c)).join(',\n') + '\n]\n', 'utf8');
  console.log('golden.json written: ' + cases.length + ' cases -> ' + out);
})().catch(e => { console.error(e); process.exit(1); });
