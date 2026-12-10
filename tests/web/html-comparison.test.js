'use strict';

const assert = require('node:assert/strict');
const { documentBytes } = require('./html-comparison');

const html = '<!DOCTYPE html>\r\n<html lang="ru">Добыча</html>';
const fenced = '\ufeff  ```HTML\r\n' + html + '\r\n```\n';
assert.deepEqual(documentBytes(Buffer.from(fenced), true), Buffer.from(html));
assert.deepEqual(documentBytes(Buffer.from(html), false), Buffer.from(html));
assert.throws(() => documentBytes(Buffer.from(fenced), false));
for (const invalid of [html.slice(0, -1), html + html, 'Ответ\n' + html, html + '\nготово', fenced + fenced]) {
  assert.throws(() => documentBytes(Buffer.from(invalid), true));
}
assert.throws(() => documentBytes(Buffer.from([0xff]), true));
console.log('PASS exact HTML extraction and rejection of truncated or ambiguous responses');
