import assert from 'node:assert/strict'
import { readFileSync } from 'node:fs'
import test from 'node:test'
import { runInNewContext } from 'node:vm'
import { setTheme } from './themePreference.js'

const startupScript = readFileSync(new URL('../../public/theme-startup.js', import.meta.url), 'utf8')

function startWithStorage(getItem) {
  const dataset = {}
  runInNewContext(startupScript, { document: { documentElement: { dataset } }, localStorage: { getItem } })
  return dataset
}

test('startup restores each supported theme before React runs', () => {
  for (const mode of ['light', 'dark', 'system']) {
    assert.equal(startWithStorage(key => {
      assert.equal(key, 'buildpro.theme')
      return mode
    }).theme, mode)
  }
})

test('startup leaves the Light default with missing, invalid or inaccessible storage', () => {
  for (const value of [null, '', 'sepia']) {
    assert.equal(startWithStorage(() => value).theme, undefined)
  }
  assert.equal(startWithStorage(() => { throw new Error('storage blocked') }).theme, undefined)
})

test('setting a theme validates the choice and applies it even if persistence fails', t => {
  const dataset = {}
  const writes = []
  globalThis.document = { documentElement: { dataset } }
  globalThis.localStorage = {
    setItem(key, value) {
      writes.push([key, value])
      if (value === 'system') throw new Error('storage blocked')
    },
  }
  t.after(() => {
    delete globalThis.document
    delete globalThis.localStorage
  })

  setTheme('sepia')
  assert.equal(dataset.theme, undefined)
  for (const mode of ['dark', 'light', 'system']) {
    setTheme(mode)
    assert.equal(dataset.theme, mode)
  }
  assert.deepEqual(writes, [['buildpro.theme', 'dark'], ['buildpro.theme', 'light'], ['buildpro.theme', 'system']])
})
