import assert from 'node:assert/strict'
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
import { join } from 'node:path'
import { fileURLToPath } from 'node:url'
import test from 'node:test'
import { arabic } from '../i18n/ar.js'
import { architecturalFiles, architecturalImages, architecturalSrcSet, projectCover, projectCoverKeys, stitchProject } from './architecturalAssets.js'
import { materialSymbols } from './materialSymbols.js'

const web = new URL('../../', import.meta.url)
const publicFile = name => new URL(`public/${name}`, web)
const sourceRoot = fileURLToPath(new URL('..', import.meta.url))

// Width and height from a WebP header (lossy VP8, lossless VP8L or extended VP8X).
function webpSize(bytes) {
  const chunk = bytes.subarray(12, 16).toString('latin1')
  if (chunk === 'VP8 ') return [bytes.readUInt16LE(26) & 0x3fff, bytes.readUInt16LE(28) & 0x3fff]
  if (chunk === 'VP8L') { const bits = bytes.readUInt32LE(21); return [(bits & 0x3fff) + 1, ((bits >> 14) & 0x3fff) + 1] }
  if (chunk === 'VP8X') return [bytes.readUIntLE(24, 3) + 1, bytes.readUIntLE(27, 3) + 1]
  throw new Error('Unknown WebP chunk ' + chunk)
}

test('every Architectural UI image is a local WebP of the declared size and within its byte budget', () => {
  for (const [key, image] of Object.entries(architecturalImages)) {
    assert.equal(image.width, Math.max(...image.widths), `${key} declares its largest width`)
    for (const [index, name] of architecturalFiles(image).entries()) {
      const file = publicFile(`images/${name}`)
      assert.ok(existsSync(file), `${name} exists`)
      const bytes = readFileSync(file)
      assert.ok(bytes.subarray(0, 4).toString('latin1') === 'RIFF' && bytes.subarray(8, 12).toString('latin1') === 'WEBP', `${name} is WebP`)
      assert.ok(bytes.length <= 128 * 1024, `${name} is ${bytes.length} bytes`)
      const [width, height] = webpSize(bytes)
      assert.equal(width, image.widths[index], `${name} width`)
      assert.ok(Math.abs(height - Math.round(image.height * width / image.width)) <= 1, `${name} keeps the declared aspect ratio`)
      // Generator metadata (EXIF/XMP/C2PA) is stripped by the local re-encode.
      assert.doesNotMatch(bytes.toString('latin1'), /EXIF|XMP |c2pa|jumb/i, `${name} carries no embedded metadata`)
    }
    assert.match(architecturalSrcSet(image), /^\/images\/architectural\/.+-\d+\.webp \d+w(, .+ \d+w)+$/)
  }
})

test('no unlisted Architectural UI image ships, and each is credited with its design source and translated alt text', () => {
  const listed = new Set(Object.values(architecturalImages).flatMap(architecturalFiles))
  const shipped = readdirSync(publicFile('images/architectural')).map(name => `architectural/${name}`)
  assert.deepEqual(shipped.filter(name => !listed.has(name)), [])
  const credits = readFileSync(publicFile('images/CREDITS.md'), 'utf8')
  assert.ok(credits.includes(stitchProject))
  for (const image of Object.values(architecturalImages)) {
    for (const value of [image.path.replace('architectural/', ''), image.alt, image.design]) assert.ok(credits.includes(value), `CREDITS.md mentions ${value}`)
    assert.ok(Object.hasOwn(arabic, image.alt), `Arabic alt text for ${image.path}`)
  }
})

test('project covers are stable per Project and spread across the illustrative set', () => {
  const ids = Array.from({ length: 64 }, (_, index) => `019a2f32-1234-7000-8000-${index.toString(16).padStart(12, '0')}`)
  for (const id of ids) {
    assert.ok(projectCoverKeys.includes(projectCover(id)))
    assert.equal(projectCover(id), projectCover(id))
  }
  assert.equal(new Set(ids.map(projectCover)).size, projectCoverKeys.length)
  assert.ok(projectCoverKeys.every(key => architecturalImages[key]))
  assert.ok(projectCoverKeys.includes(projectCover(undefined)), 'a missing identifier still resolves to a cover')
})

test('fonts are self-hosted WOFF2 files with their licenses, and no stylesheet loads remote fonts', () => {
  const css = readFileSync(new URL('../styles/fonts.css', import.meta.url), 'utf8')
  const urls = [...css.matchAll(/url\('([^']+)'\)/g)].map(match => match[1])
  assert.ok(urls.length >= 7)
  for (const url of urls) {
    assert.match(url, /^\/fonts\/[a-z-]+\.woff2$/)
    const bytes = readFileSync(publicFile(url.slice(1)))
    assert.equal(bytes.subarray(0, 4).toString('latin1'), 'wOF2', `${url} is WOFF2`)
  }
  for (const license of ['manrope', 'radio-canada-big', 'geist-mono', 'noto-kufi-arabic']) {
    assert.match(readFileSync(publicFile(`fonts/licenses/${license}-OFL.txt`), 'utf8'), /SIL Open Font License, Version 1\.1/)
  }
})

test('the Web source and document reference no runtime CDN for fonts, icons, styles or images', () => {
  const files = [fileURLToPath(new URL('index.html', web))]
  const walk = folder => readdirSync(folder).forEach(name => {
    const path = join(folder, name)
    if (statSync(path).isDirectory()) walk(path)
    else if (/\.(js|jsx|css)$/.test(name) && !name.includes('.test.')) files.push(path)
  })
  walk(sourceRoot)
  for (const file of files) {
    assert.doesNotMatch(readFileSync(file, 'utf8'), /fonts\.googleapis\.com|fonts\.gstatic\.com|cdn\.tailwindcss\.com|googleusercontent\.com/, file)
  }
})

test('every Material Symbol used by the source exists with outline and filled path data', () => {
  const used = new Set()
  const walk = folder => readdirSync(folder).forEach(name => {
    const path = join(folder, name)
    if (statSync(path).isDirectory()) return walk(path)
    if (!name.endsWith('.jsx')) return
    for (const [, symbol] of readFileSync(path, 'utf8').matchAll(/<Symbol name="(\w+)"/g)) used.add(symbol)
  })
  walk(sourceRoot)
  const layout = readFileSync(new URL('../layouts/AppLayout.jsx', import.meta.url), 'utf8')
  for (const [, icon] of layout.matchAll(/(?:link|action)\('[\w-]+', '[^']+', '(\w+)'/g)) used.add(icon)
  assert.ok(used.size > 20)
  for (const name of used) {
    assert.ok(materialSymbols[name], `${name} is bundled`)
    for (const path of materialSymbols[name]) assert.match(path, /^[Mm][\d\s.,MmLlHhVvCcSsQqTtAaZz-]+$/, `${name} path data`)
  }
})
