import assert from 'node:assert/strict'
import { existsSync, readdirSync, readFileSync, statSync } from 'node:fs'
import test from 'node:test'
import { arabic } from '../i18n/ar.js'
import { emptyIllustrations } from './statusTone.js'
import { photoFiles, photos, photoSrcSet, roleIdentities, unsplashLicense } from './visualAssets.js'

const web = new URL('../../', import.meta.url)
const image = name => new URL(`public/images/${name}`, web)
const svgAssets = ['favicon.svg', ...Object.values(emptyIllustrations)]

test('every referenced illustration and icon is a local, lightweight, self-contained SVG', () => {
  for (const name of svgAssets) {
    const file = image(name)
    assert.ok(existsSync(file), `${name} exists`)
    assert.ok(statSync(file).size < 4096, `${name} stays under 4 KiB`)
    const svg = readFileSync(file, 'utf8')
    assert.match(svg, /^<svg xmlns="http:\/\/www\.w3\.org\/2000\/svg"[^>]* viewBox="/, `${name} is a scalable SVG`)
    // Same-origin CSP (img-src 'self') and privacy: no remote fetches, embedded images, scripts or fonts.
    assert.doesNotMatch(svg.replace('http://www.w3.org/2000/svg', ''), /https?:|<image|<script|<foreignObject|@import|on[a-z]+=|<text/i, `${name} is inert`)
  }
})

test('the document declares the BuildPro favicon and brand theme colour', () => {
  const html = readFileSync(new URL('index.html', web), 'utf8')
  assert.match(html, /<link rel="icon" type="image\/svg\+xml" href="\/images\/favicon\.svg" \/>/)
  assert.match(html, /<meta name="theme-color" content="#142238" \/>/)
})

test('every photograph variant exists, is a real AVIF/WebP file and stays within its byte budget', () => {
  for (const [key, photo] of Object.entries(photos)) {
    for (const name of photoFiles(photo)) {
      const file = image(name)
      assert.ok(existsSync(file), `${key}: ${name} exists`)
      const bytes = readFileSync(file)
      if (name.endsWith('.avif')) assert.equal(bytes.subarray(4, 12).toString('latin1'), 'ftypavif', `${name} is AVIF`)
      else assert.ok(bytes.subarray(0, 4).toString('latin1') === 'RIFF' && bytes.subarray(8, 12).toString('latin1') === 'WEBP', `${name} is WebP`)
      // A browser downloads one variant per image; keep each well under a typical hero budget.
      assert.ok(bytes.length <= (name.endsWith('.avif') ? 96 : 128) * 1024, `${name} is ${bytes.length} bytes`)
    }
    assert.ok(photo.width > 0 && photo.height > 0 && photo.width === Math.max(...photo.widths), `${key} declares intrinsic size`)
    assert.match(photoSrcSet(photo, 'avif'), /^\/images\/photos\/.+ \d+w(, .+ \d+w)+$/)
  }
})

test('no unlisted photo ships, and every photo is credited with its source and license', () => {
  const listed = new Set(Object.values(photos).flatMap(photoFiles))
  const shipped = readdirSync(image('photos'), { recursive: true }).map(name => `photos/${String(name).replaceAll('\\', '/')}`)
    .filter(name => /\.(avif|webp|jpe?g|png)$/.test(name))
  assert.deepEqual(shipped.filter(name => !listed.has(name)), [])
  const credits = readFileSync(image('CREDITS.md'), 'utf8')
  assert.ok(credits.includes(unsplashLicense))
  for (const photo of Object.values(photos)) {
    assert.match(photo.source, /^https:\/\/unsplash\.com\/photos\/[\w-]+$/)
    for (const value of [photo.path.replace('photos/', ''), photo.source, photo.creator, photo.alt]) assert.ok(credits.includes(value), `CREDITS.md mentions ${value}`)
  }
})

test('role identities use existing icons and photos, and their dynamic text is translated', () => {
  const iconSource = readFileSync(new URL('./Icon.jsx', import.meta.url), 'utf8')
  for (const [role, identity] of Object.entries(roleIdentities)) {
    assert.match(iconSource, new RegExp(`\\n  ${identity.icon}: `), `${role} icon exists`)
    assert.ok(photos[identity.photo], `${role} photo exists`)
    for (const text of [identity.label, identity.summary, photos[identity.photo].alt]) assert.ok(Object.hasOwn(arabic, text), `Arabic for: ${text}`)
  }
  assert.ok(Object.hasOwn(arabic, photos.authConstructionSite.alt))
})
