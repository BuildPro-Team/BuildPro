import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import test from 'node:test'
import { materialSymbols } from '../components/materialSymbols.js'

const fontDir = new URL('../../public/fonts/', import.meta.url)

test('self-hosted font declarations resolve to the licensed WOFF2 subsets', () => {
  const css = readFileSync(new URL('./fonts.css', import.meta.url), 'utf8')
  const referenced = [...css.matchAll(/url\('\/fonts\/([^']+\.woff2)'\)/g)].map(([, name]) => name).sort()
  const packaged = readdirSync(fontDir).filter(name => name.endsWith('.woff2')).sort()
  assert.equal(referenced.length, 7)
  assert.deepEqual(referenced, packaged)

  for (const name of referenced) {
    const binary = readFileSync(new URL(name, fontDir))
    assert.equal(binary.toString('ascii', 0, 4), 'wOF2')
    assert.equal(binary.readUInt32BE(8), binary.length)
    const family = name.replace(/-(?:latin(?:-ext)?|arabic)\.woff2$/, '')
    const license = readFileSync(new URL('licenses/' + family + '-OFL.txt', fontDir), 'utf8')
    assert.match(license, /SIL OPEN FONT LICENSE/)
  }
})

test('the Material Symbols reference supplies outline and fill paths and an Apache license', () => {
  const symbols = Object.values(materialSymbols)
  assert.equal(symbols.length, 44)
  for (const paths of symbols) {
    assert.equal(paths.length, 2)
    for (const path of paths) assert.match(path, /^[Mm][A-Za-z0-9.,+ -]+$/)
  }
  const license = readFileSync(new URL('../../public/images/licenses/material-symbols-APACHE-2.0.txt', import.meta.url), 'utf8')
  assert.match(license, /Apache License\s+Version 2\.0/)
})
