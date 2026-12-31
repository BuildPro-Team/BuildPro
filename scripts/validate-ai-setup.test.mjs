import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { fileURLToPath } from 'node:url'
import test from 'node:test'
import { localLinks, requiredFiles, validate } from './validate-ai-setup.mjs'

const source = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')

// Copy only managed files plus their direct local targets, never .git, caches or secrets.
function fixture(t) {
  const root = fs.mkdtempSync(path.join(os.tmpdir(), 'buildpro-ai-validator-'))
  t.after(() => fs.rmSync(root, { recursive: true, force: true }))
  for (const file of requiredFiles) {
    const target = path.join(root, file)
    fs.mkdirSync(path.dirname(target), { recursive: true })
    fs.copyFileSync(path.join(source, file), target)
  }
  for (const file of requiredFiles.filter(file => file.endsWith('.md'))) {
    for (const link of localLinks(fs.readFileSync(path.join(source, file), 'utf8'))) {
      const original = path.resolve(source, path.dirname(file), link)
      const relative = path.relative(source, original)
      assert.ok(relative !== '..' && !relative.startsWith(`..${path.sep}`) && !path.isAbsolute(relative))
      const target = path.join(root, relative)
      if (fs.statSync(original).isDirectory()) fs.mkdirSync(target, { recursive: true })
      else {
        fs.mkdirSync(path.dirname(target), { recursive: true })
        fs.copyFileSync(original, target)
      }
    }
  }
  return root
}
function edit(root, file, change) {
  const target = path.join(root, file)
  fs.writeFileSync(target, change(fs.readFileSync(target, 'utf8')))
}
function jsonEdit(root, file, change) {
  edit(root, file, text => {
    const value = JSON.parse(text)
    change(value)
    return JSON.stringify(value, null, 2) + '\n'
  })
}
function errors(root) { return validate(root).errors.join('\n') }

test('valid setup passes from an isolated fixture', t => {
  assert.deepEqual(validate(fixture(t)).errors, [])
})
test('missing required configuration fails', t => {
  const root = fixture(t)
  fs.unlinkSync(path.join(root, 'backend/AGENTS.md'))
  assert.match(errors(root), /backend\/AGENTS.md: required readable/)
})
test('broken inline and reference-style document links fail; code examples are ignored', t => {
  const root = fixture(t)
  edit(root, 'GOALS.md', text => text + '\n[missing](missing.md)\n[reference]: missing-reference.md\n```md\n[example](ignored-example.md)\n```\n')
  const result = errors(root)
  assert.match(result, /missing.md/)
  assert.match(result, /missing-reference.md/)
  assert.doesNotMatch(result, /ignored-example.md/)
})
test('references escaping the repository fail', t => {
  const root = fixture(t)
  edit(root, 'GOALS.md', text => text + '\n[escape](../outside.md)\n')
  assert.match(errors(root), /broken or unsafe local reference/)
})
test('empty or malformed skill descriptions fail', t => {
  const root = fixture(t)
  const file = '.agents/skills/feature-planning/SKILL.md'
  edit(root, file, text => text.replace(/^description: .*$/m, 'description: ""'))
  assert.match(errors(root), /description must be a nonempty/)
  edit(root, file, text => text.replace(/^description: .*$/m, 'description: "unterminated'))
  assert.match(errors(root), /description must be a nonempty/)
})
test('extra skills cannot introduce duplicate names', t => {
  const root = fixture(t)
  const extra = path.join(root, '.agents/skills/another-review')
  fs.mkdirSync(extra)
  fs.writeFileSync(path.join(extra, 'SKILL.md'), '---\nname: code-review\ndescription: "Review a diff."\n---\n\nReview read-only.\n')
  assert.match(errors(root), /duplicate skill name/)
})
test('Issue form syntax and duplicate ids are rejected', t => {
  const root = fixture(t)
  const file = '.github/ISSUE_TEMPLATE/feature.yml'
  jsonEdit(root, file, form => { form.body[2].id = form.body[1].id })
  assert.match(errors(root), /duplicate field id/)
  edit(root, file, () => '{invalid')
  assert.match(errors(root), /invalid JSON-compatible YAML/)
})
test('Issue form choice fields and required coverage are checked', t => {
  const root = fixture(t)
  jsonEdit(root, '.github/ISSUE_TEMPLATE/bug.yml', form => {
    form.body = form.body.filter(field => field.id !== 'verification')
    form.body.find(field => field.id === 'severity').attributes.options = []
  })
  const result = errors(root)
  assert.match(result, /choice field needs options/)
  assert.match(result, /missing required Issue field: verification/)
})
test('workflow cannot silently skip PRs or escalate token permissions', t => {
  const root = fixture(t)
  jsonEdit(root, '.github/workflows/ai-setup.yml', workflow => {
    workflow.on.pull_request.paths = ['docs/**']
    workflow.permissions.contents = 'write'
  })
  const result = errors(root)
  assert.match(result, /PR check must always report/)
  assert.match(result, /permissions must be read-only/)
})
test('workflow checkout requires a full SHA and disabled credential persistence', t => {
  const root = fixture(t)
  jsonEdit(root, '.github/workflows/ai-setup.yml', workflow => {
    const checkout = workflow.jobs.validate.steps.find(step => step.uses?.startsWith('actions/checkout@'))
    checkout.with['persist-credentials'] = true
    checkout.uses = 'actions/checkout@v4'
  })
  assert.match(errors(root), /SHA-pinned checkout without persisted credentials/)
})

test('workflow must execute the validator and its tests', t => {
  const root = fixture(t)
  jsonEdit(root, '.github/workflows/ai-setup.yml', workflow => {
    workflow.jobs.validate.steps = workflow.jobs.validate.steps.filter(step => !step.run?.includes('--test'))
  })
  assert.match(errors(root), /missing verification command: node --test/)
})
test('obvious credential assignments fail without echoing their values', t => {
  const root = fixture(t)
  const syntheticValue = ['synthetic', 'credential', 'only'].join('-')
  edit(root, 'GOALS.md', text => text + '\n' + ['password', syntheticValue].join('=') + '\n')
  const result = errors(root)
  assert.match(result, /possible credential/)
  assert.doesNotMatch(result, new RegExp(syntheticValue))
})
test('forbidden main publishing, merge and development-DB commands fail', t => {
  const root = fixture(t)
  edit(root, 'GOALS.md', text => text + '\nPush directly to main.\nEnable auto-merge after checks.\nRun database update against buildpro_dev.\n')
  assert.match(errors(root), /unsafe mandatory instruction/)
})
test('malformed workflow data reports failure without throwing', t => {
  const root = fixture(t)
  jsonEdit(root, '.github/workflows/ai-setup.yml', workflow => { workflow.on.pull_request = 'invalid-event-config' })
  assert.match(errors(root), /pull_request/)
})

test('malformed workflow events and steps return useful errors', t => {
  const root = fixture(t)
  const file = '.github/workflows/ai-setup.yml'
  jsonEdit(root, file, workflow => {
    workflow.on.push.branches = 42
    workflow.jobs.validate.steps.push(null)
  })
  const result = errors(root)
  assert.match(result, /main push/)
  assert.match(result, /missing bounded validator job/)
})

test('assigned-feature commits and branch publication are allowed', t => {
  const root = fixture(t)
  edit(root, 'GOALS.md', text => text + '\nAutomatically commit task-only files and push the assigned feature branch.\n')
  assert.deepEqual(validate(root).errors, [])
})
test('the permanent main and merge restriction cannot disappear silently', t => {
  const root = fixture(t)
  edit(root, 'AGENTS.md', text => text.replace('Codex must NEVER merge Pull Requests, enable auto-merge, or push directly to `main`', 'Merging is optional'))
  assert.match(errors(root), /missing permanent no-merge/)
})
test('legacy per-operation commit approval gates contradict standing authorization', t => {
  const root = fixture(t)
  edit(root, 'GOALS.md', text => text + '\nCommits require explicit authorization.\n')
  assert.match(errors(root), /unsafe mandatory instruction/)
})
