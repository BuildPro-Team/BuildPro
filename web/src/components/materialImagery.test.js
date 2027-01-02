import assert from 'node:assert/strict'
import { readdirSync, readFileSync } from 'node:fs'
import test from 'node:test'
import { arabic } from '../i18n/ar.js'
import { materialImageKey, procurementImageFiles, procurementImages, procurementSrcSet, supplierCover, supplierCoverKeys } from './materialImagery.js'

const publicFile = name => new URL(`../../public/${name}`, import.meta.url)
function webpSize(bytes) {
  const chunk = bytes.subarray(12, 16).toString('latin1')
  if (chunk === 'VP8 ') return [bytes.readUInt16LE(26) & 0x3fff, bytes.readUInt16LE(28) & 0x3fff]
  if (chunk === 'VP8L') { const bits = bytes.readUInt32LE(21); return [(bits & 0x3fff) + 1, ((bits >> 14) & 0x3fff) + 1] }
  if (chunk === 'VP8X') return [bytes.readUIntLE(24, 3) + 1, bytes.readUIntLE(27, 3) + 1]
  throw new Error('Unknown WebP chunk ' + chunk)
}

test('every procurement image ships as a modest WebP at its listed widths, and nothing unlisted ships', () => {
  const listed = new Set()
  for (const image of Object.values(procurementImages)) {
    for (const [index, file] of procurementImageFiles(image).entries()) {
      listed.add(file)
      const bytes = readFileSync(publicFile(`images/${file}`))
      assert.equal(bytes.subarray(0, 4).toString('latin1'), 'RIFF', `${file} is RIFF`)
      assert.equal(bytes.subarray(8, 12).toString('latin1'), 'WEBP', `${file} is WebP`)
      assert.equal(webpSize(bytes)[0], image.widths[index], `${file} width`)
      assert.ok(bytes.length < 160_000, `${file} stays below 160 KB`)
    }
    assert.match(procurementSrcSet(image), /400w, .+ \d+w$/u)
  }
  const shipped = readdirSync(publicFile('images/procurement')).map(name => `procurement/${name}`)
  assert.deepEqual(shipped.filter(name => !listed.has(name)), [])
})

test('procurement imagery is credited with provenance and has translated alt text', () => {
  const credits = readFileSync(publicFile('images/CREDITS.md'), 'utf8')
  assert.match(credits, /Procurement & Supplier imagery/u)
  for (const image of Object.values(procurementImages)) {
    assert.ok(credits.includes(image.path.replace('procurement/', '')), `CREDITS.md lists ${image.path}`)
    assert.ok(credits.includes(image.alt), `CREDITS.md has alt text for ${image.path}`)
    assert.ok(Object.hasOwn(arabic, image.alt), `Arabic alt text for ${image.path}`)
  }
})

test('material photos match only categories they depict; anything else falls back to a plate', () => {
  assert.equal(materialImageKey('Reinforcement Steel', 'Deformed Rebar B500B'), 'steelRebar')
  assert.equal(materialImageKey('Structural Steel', 'HEA 300 beam'), 'structuralSteel')
  assert.equal(materialImageKey('Concrete & Cement', 'Ready-mix C30'), 'concrete')
  assert.equal(materialImageKey('Concrete & Cement', 'Reinforced concrete precast panel'), 'concrete')
  assert.equal(materialImageKey('Masonry', 'Concrete masonry block 20 cm'), 'masonry')
  assert.equal(materialImageKey('Insulation', 'Glass wool insulation roll'), 'insulation')
  assert.equal(materialImageKey('Architectural Glazing', 'Laminated glass'), 'glass')
  assert.equal(materialImageKey('Aggregates', 'Crushed stone 20 mm'), 'aggregates')
  assert.equal(materialImageKey('Waterproofing', 'Bitumen membrane'), 'waterproofing')
  assert.equal(materialImageKey('Timber', 'Sawn pine'), 'timber')
  assert.equal(materialImageKey('Facade', 'Timber cladding board'), 'timberCladding')
  assert.equal(materialImageKey('Electrical', 'Copper cable 4 mm'), null)
  assert.equal(materialImageKey(undefined, null), null)
  const keys = Object.values({ a: materialImageKey('Rebar'), b: materialImageKey('Glass'), c: materialImageKey('Timber'), d: materialImageKey('Concrete') })
  assert.equal(new Set(keys).size, 4, 'different materials get different photographs')
})

test('supplier covers are stable per supplier and spread across the illustrative facility set', () => {
  const ids = Array.from({ length: 96 }, (_, index) => `019a2f32-1234-7000-8000-${index.toString(16).padStart(12, '0')}`)
  for (const id of ids) assert.equal(supplierCover(id), supplierCover(id))
  assert.equal(new Set(ids.map(supplierCover)).size, supplierCoverKeys.length)
  assert.ok(supplierCoverKeys.every(key => procurementImages[key]))
  assert.ok(supplierCoverKeys.includes(supplierCover(undefined)))
})
