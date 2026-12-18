import { build } from 'esbuild';
import { mkdir, copyFile, readFile, writeFile } from 'node:fs/promises';

const dest = 'src/MoleShell/wwwroot';
// Check HTML bindings, dictionary parity and format slots before bundling.
const loadMessages = async locale => JSON.parse(await readFile('web/locales/' + locale + '.json', 'utf8'));
const html = await readFile('web/index.html', 'utf8');
const source = await loadMessages('ko');
for (const [, key] of html.matchAll(/data-(?:text|title|placeholder|label)="([^"]+)"/g)) {
  if (!Object.hasOwn(source, key)) throw new Error('Missing label for ' + key);
}
const slots = text => (text.match(/\{\d+\}/g) ?? []).sort().join(',');
for (const locale of ['ko', 'en', 'ja']) {
  const dictionary = await loadMessages(locale);
  for (const key of new Set([...Object.keys(source), ...Object.keys(dictionary)])) {
    if (!dictionary[key]?.trim() || !source[key] || slots(dictionary[key]) !== slots(source[key])) {
      throw new Error('Check translation ' + locale + '/' + key);
    }
  }
}
await mkdir(dest, { recursive: true });
await build({entryPoints: ['web/app.ts'], outfile: dest + '/app.js', bundle: true, minify: true, target: 'chrome109'});
for (const [from, to] of [
  ['web/index.html', 'index.html'], ['web/style.css', 'style.css'],
  ['assets/mascot.png', 'mascot.png'], ['assets/icon.svg', 'icon.svg'],
  ['node_modules/pretendard/dist/web/variable/woff2/PretendardVariable.woff2', 'ui.woff2'],
  ['node_modules/@xterm/xterm/css/xterm.css', 'xterm.css']
]) await copyFile(from, dest + '/' + to);
const notices = [];
for (const license of ['@xterm/xterm/LICENSE', '@xterm/addon-fit/LICENSE', 'lucide/LICENSE', 'pretendard/dist/LICENSE.txt']) {
  notices.push(license + '\n\n' + await readFile('node_modules/' + license, 'utf8'));
}
await writeFile(dest + '/notices.txt', notices.join('\n\n'));
