// Writes sample.ipynb: one cell of every kind and one output of every form Folio shows or leaves out (folio-d64.9, ADR 0875).
// Deterministic: no timestamps, no random ids. Run from anywhere: node fixtures/data/generate-notebook.mjs
import { writeFileSync } from 'node:fs';
import { deflateSync } from 'node:zlib';

/** A PNG with a bar chart on a transparent ground. */
function chart(width, height, bars) {
  const rows = [];
  for (let y = 0; y < height; y++) {
    const row = Buffer.alloc(1 + width * 4);
    for (let x = 0; x < width; x++) {
      const bar = bars[Math.floor((x * bars.length) / width)];
      const inBar = x % (width / bars.length) > 6 && height - y < bar * height;
      if (inBar) row.set([0x1f, 0x77, 0xb4, 0xff], 1 + x * 4);
    }
    rows.push(row);
  }
  const chunk = (type, data) => {
    const body = Buffer.concat([Buffer.from(type, 'latin1'), data]);
    const out = Buffer.alloc(8 + data.length + 4);
    out.writeUInt32BE(data.length, 0);
    body.copy(out, 4);
    out.writeUInt32BE(crc(body), 8 + data.length);
    return out;
  };
  const header = Buffer.alloc(13);
  header.writeUInt32BE(width, 0);
  header.writeUInt32BE(height, 4);
  header.set([8, 6, 0, 0, 0], 8);
  return Buffer.concat([Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]), chunk('IHDR', header), chunk('IDAT', deflateSync(Buffer.concat(rows))), chunk('IEND', Buffer.alloc(0))]);
}

function crc(bytes) {
  let c = 0xffffffff;
  for (const b of bytes) {
    c ^= b;
    for (let k = 0; k < 8; k++) c = c & 1 ? (c >>> 1) ^ 0xedb88320 : c >>> 1;
  }
  return (c ^ 0xffffffff) >>> 0;
}

const lines = (text) => text.split(/(?<=\n)/);
const markdown = (id, text, more = {}) => ({ cell_type: 'markdown', id, metadata: {}, ...more, source: lines(text) });
const code = (id, run, text, outputs = []) => ({ cell_type: 'code', execution_count: run, id, metadata: {}, outputs, source: lines(text) });
const show = (data) => ({ data, metadata: {}, output_type: 'display_data' });
const picture = chart(240, 120, [0.35, 0.8, 0.55, 0.95, 0.2, 0.65]);

const notebook = {
  cells: [
    markdown('intro', '# Sample notebook\n\nEvery kind of cell and output. The mean is $\\bar{x} = \\frac{1}{n}\\sum_i x_i$.\n\n- [x] text, tables and formulas\n- [ ] scripts are never run\n\n![An attached chart](attachment:chart.png)', { attachments: { 'chart.png': { 'image/png': chart(120, 60, [0.9, 0.4, 0.7]).toString('base64') } } }),
    code('print', 1, 'for step in range(3):\n    print(f"step {step}")', [{ name: 'stdout', output_type: 'stream', text: ['step 0\n', 'step 1\n', 'step 2\n'] }]),
    code('plot', 2, 'plt.bar(names, values)', [show({ 'image/png': `${picture.toString('base64')}\n`, 'text/plain': ['<Figure size 240x120>'] })]),
    code('table', 3, 'df.head()', [{ data: { 'text/html': ['<table class="dataframe">\n', '<thead><tr><th></th><th>name</th><th>value</th></tr></thead>\n', '<tbody><tr><th>0</th><td>alpha</td><td>0.35</td></tr><tr><th>1</th><td>beta</td><td>0.80</td></tr></tbody>\n', '</table>'], 'text/plain': ['   name  value'] }, execution_count: 3, metadata: {}, output_type: 'execute_result' }]),
    code('long', 4, 'for i in range(230):\n    print("row", i)', [{ name: 'stdout', output_type: 'stream', text: Array.from({ length: 230 }, (_, i) => `row ${i}\n`) }]),
    code('script', 5, 'display(Javascript("document.title = 1"))', [show({ 'application/javascript': ['document.title = 1'], 'text/plain': ['<IPython.core.display.Javascript object>'] })]),
    code('fails', 6, 'int("x")', [
      { name: 'stderr', output_type: 'stream', text: ['A warning.\n'] },
      { ename: 'ValueError', evalue: "invalid literal for int() with base 10: 'x'", output_type: 'error', traceback: ['\u001b[0;31mValueError\u001b[0m                Traceback (most recent call last)', "\u001b[0;31mValueError\u001b[0m: invalid literal for int() with base 10: 'x'"] },
    ]),
    code('open', null, '# not run yet\nresult = total / count'),
    { cell_type: 'raw', id: 'raw', metadata: {}, source: ['A raw cell stays as it is: *no* Markdown.'] },
  ],
  metadata: { kernelspec: { display_name: 'Python 3', language: 'python', name: 'python3' }, language_info: { file_extension: '.py', name: 'python' } },
  nbformat: 4,
  nbformat_minor: 5,
};

writeFileSync(new URL('sample.ipynb', import.meta.url), `${JSON.stringify(notebook, null, 1)}\n`);
