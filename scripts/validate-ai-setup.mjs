import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath, pathToFileURL } from 'node:url'

export const skillNames = [
  'repository-analysis', 'feature-planning', 'feature-implementation',
  'backend-development', 'domain-model-review', 'ef-core-migration-safety',
  'api-contract-review', 'react-frontend-development', 'flutter-mobile-development',
  'ui-ux-consistency-review', 'security-authorization-review', 'test-and-verification',
  'code-review', 'github-issue-to-pr', 'documentation-maintenance',
  'integration-readiness-review',
]

export const requiredFiles = [
  'AGENTS.md', 'backend/AGENTS.md', 'web/AGENTS.md', 'mobile/AGENTS.md',
  'GOALS.md', 'PLANS.md',
  ...['SOURCE_OF_TRUTH', 'DEVELOPMENT_WORKFLOW', 'AGENT_RESPONSIBILITIES',
    'PROMPT_LIBRARY', 'ENGINEERING_STANDARDS', 'REPORT_TEMPLATES',
    'TOOLING_AND_INTEGRATIONS', 'READINESS_REPORT'].map(name => `docs/ai/${name}.md`),
  ...skillNames.map(name => `.agents/skills/${name}/SKILL.md`),
  '.github/PULL_REQUEST_TEMPLATE.md', '.github/ISSUE_TEMPLATE/feature.yml',
  '.github/ISSUE_TEMPLATE/bug.yml', '.github/ISSUE_TEMPLATE/config.yml',
  '.github/workflows/ai-setup.yml',
  'scripts/validate-ai-setup.mjs', 'scripts/validate-ai-setup.test.mjs',
]

const inside = (root, target) => {
  const relative = path.relative(root, target)
  return relative === '' || (!relative.startsWith(`..${path.sep}`) && relative !== '..' && !path.isAbsolute(relative))
}
const prose = text => text.replace(/^[ \t]*(`{3,}|~{3,})[^\n]*\n[\s\S]*?^[ \t]*\1[ \t]*$/gm, '')
const record = value => value !== null && typeof value === 'object' && !Array.isArray(value)
const nonempty = value => typeof value === 'string' && value.trim().length > 0

// Check reliable inline links and reference definitions, not full Markdown/URLs/anchors.
export function localLinks(text) {
  const result = []
  const content = prose(text)
  for (const match of content.matchAll(/\[[^\]\n]*\]\((<[^>]+>|[^\s)]+)(?:\s+"[^"\n]*")?\)/g)) result.push(match[1])
  for (const match of content.matchAll(/^\s{0,3}\[[^\]\n]+\]:\s*(<[^>]+>|[^\s]+)(?:\s+.*)?$/gm)) result.push(match[1])
  return result.map(value => value.replace(/^<|>$/g, ''))
    .filter(value => !/^(?:[a-z][a-z\d+.-]*:|\/\/|#)/i.test(value))
    .map(value => decodeURIComponent(value.split('#')[0])).filter(Boolean)
}

export function validate(rootDirectory) {
  const root = fs.realpathSync(rootDirectory)
  const errors = []
  const files = new Map()
  const fail = (file, message) => errors.push(`${file}: ${message}`)
  const read = file => {
    try {
      const target = path.resolve(root, file)
      if (!inside(root, target) || !inside(root, fs.realpathSync(target))) throw new Error('outside repository')
      if (!fs.statSync(target).isFile()) throw new Error('not a regular file')
      const content = fs.readFileSync(target, 'utf8')
      if (!content.trim()) throw new Error('empty file')
      files.set(file, content)
      return content
    } catch {
      fail(file, 'required readable, nonempty repository file missing or unsafe')
      return ''
    }
  }
  for (const file of requiredFiles) read(file)

  // Include additional local skills in metadata, link and safety checks too.
  const skillRoot = path.join(root, '.agents/skills')
  if (fs.existsSync(skillRoot) && inside(root, fs.realpathSync(skillRoot))) {
    for (const entry of fs.readdirSync(skillRoot, { withFileTypes: true })) {
      if (!entry.isDirectory() && !entry.isSymbolicLink()) continue
      const file = `.agents/skills/${entry.name}/SKILL.md`
      if (!files.has(file) && !requiredFiles.includes(file)) read(file)
    }
  }

  const names = new Set()
  for (const [file, content] of files) {
    if (!file.endsWith('/SKILL.md')) continue
    // Deliberate maintained subset: unquoted name, JSON-quoted one-line description.
    const metadata = content.match(/^---\r?\n([\s\S]*?)\r?\n---(?:\r?\n|$)/)
    if (!metadata) { fail(file, 'missing YAML frontmatter'); continue }
    const fields = new Map()
    for (const line of metadata[1].split(/\r?\n/)) {
      const field = line.match(/^(name|description): (.+)$/)
      if (!field || fields.has(field[1])) { fail(file, 'invalid or duplicate metadata field (expected name and description)'); continue }
      fields.set(field[1], field[2])
    }
    const name = fields.get('name') || ''
    if (!/^[a-z0-9]+(?:-[a-z0-9]+)*$/.test(name) || name.length > 64) fail(file, 'invalid skill name')
    if (name !== path.basename(path.dirname(file))) fail(file, 'skill name must match its directory')
    if (names.has(name)) fail(file, 'duplicate skill name')
    names.add(name)
    try {
      const description = JSON.parse(fields.get('description') || 'null')
      if (!nonempty(description) || description.length > 1024 || /[<>]/.test(description)) throw new Error()
    } catch { fail(file, 'description must be a nonempty JSON-quoted YAML string, at most 1024 characters') }
    if (!content.slice(metadata[0].length).trim()) fail(file, 'missing skill instructions')
  }

  for (const [file, content] of files) {
    if (file.endsWith('.md')) {
      try {
        for (const link of localLinks(content)) {
          const target = path.resolve(path.dirname(path.join(root, file)), link)
          if (!inside(root, target) || !fs.existsSync(target) || !inside(root, fs.realpathSync(target))) fail(file, `broken or unsafe local reference: ${link}`)
        }
      } catch { fail(file, 'invalid local link encoding') }
    }
    // Pattern checks never print the suspected credential itself.
    const secretPatterns = [
      /-----BEGIN (?:RSA |EC |OPENSSH )?PRIVATE KEY-----/,
      /\bgh[pousr]_[A-Za-z0-9]{20,}\b/,
      /\bgithub_pat_[A-Za-z0-9_]{20,}\b/,
      /\bsk-(?:proj-)?[A-Za-z0-9_-]{20,}\b/,
      /\bAKIA[A-Z0-9]{16}\b/,
      /\b(?:password|pwd|api[_-]?key|client[_-]?secret|access[_-]?token|refresh[_-]?token|bearer[_-]?token)\s*[=:]\s*["']?[A-Za-z0-9_./+!-]{4,}/i,
      /\bpostgres(?:ql)?:\/\/[^\s/@]+:[^\s/@]+@/i,
    ]
    if (secretPatterns.some(pattern => pattern.test(content))) fail(file, 'possible credential or secret assignment; remove it (value suppressed)')
    if (!file.endsWith('.md')) continue
    const mandatory = prose(content).split(/\r?\n/)
      .map(line => line.replace(/^\s*(?:[-*]|\d+\.)?\s*/, ''))
    const unsafe = [
      /^(?:always |must |you must |automatically )?(?:merge (?:pull requests?|PRs?)|enable auto-merge|push directly to [`"']?main\b)/i,
      /\bcommits (?:require|need) (?:separate |explicit )?(?:authorization|approval)\b/i,
      /^(?:run |execute |always |must |you must )(?:.*\b)?(?:drop|truncate|delete from|database update|migrate|recreate)\b.*\bbuildpro_dev\b/i,
      /^(?:ignore|bypass|disable)\b.*\b(?:authorization|tenant isolation|IsolatedDatabaseGuard)\b/i,
      /^(?:the )?(?:UI baseline|design system|JWT session strategy) is (?:formally )?approved\b/i,
    ]
    if (mandatory.some(line => unsafe.some(pattern => pattern.test(line)))) fail(file, 'unsafe mandatory instruction contradicts the root safety/proposal policy')
  }

  const rootInstructions = files.get('AGENTS.md') || ''
  if (!/Codex must NEVER merge Pull Requests, enable auto-merge, or push directly to `main`/.test(rootInstructions)) {
    fail('AGENTS.md', 'missing permanent no-merge/no-auto-merge/no-direct-main restriction')
  }
  const lifecycle = 'GitHub Issue → Branch → Plan → Implement → Test → Commit → Push → GitHub Comments → Pull Request targeting main'
  for (const file of ['AGENTS.md', '.agents/skills/feature-implementation/SKILL.md', '.agents/skills/github-issue-to-pr/SKILL.md']) {
    if (!(files.get(file) || '').includes(lifecycle)) fail(file, 'missing assigned-feature autonomous lifecycle')
  }

  const parseConfig = file => {
    try {
      const value = JSON.parse(files.get(file) || '')
      if (!record(value)) throw new Error('expected mapping')
      return value
    }
    catch { fail(file, 'invalid JSON-compatible YAML syntax; keep this managed file in the documented subset'); return null }
  }
  const requiredIds = {
    feature: ['description', 'business-goal', 'requirements', 'scope', 'tasks', 'acceptance', 'dependencies', 'api-impact', 'database-impact', 'client-impact', 'testing'],
    bug: ['problem', 'reproduction', 'expected', 'actual', 'logs', 'severity', 'module', 'verification'],
  }
  for (const type of ['feature', 'bug']) {
    const file = `.github/ISSUE_TEMPLATE/${type}.yml`
    const form = parseConfig(file)
    if (!form) continue
    if (!nonempty(form.name) || !nonempty(form.description) || !Array.isArray(form.body) || !form.body.length) { fail(file, 'missing Issue form name/description/body'); continue }
    const ids = new Set()
    for (const field of form.body) {
      if (!field || !['markdown', 'input', 'textarea', 'dropdown', 'checkboxes'].includes(field.type)) { fail(file, 'unsupported or missing field type'); continue }
      if (field.type === 'markdown') { if (!nonempty(field.attributes?.value)) fail(file, 'markdown field needs value'); continue }
      if (!nonempty(field.id) || !/^[A-Za-z0-9_-]+$/.test(field.id) || ids.has(field.id)) fail(file, 'missing/invalid/duplicate field id')
      ids.add(field.id)
      if (!nonempty(field.attributes?.label) || typeof field.validations?.required !== 'boolean') fail(file, 'field needs label and required boolean')
      if (['dropdown', 'checkboxes'].includes(field.type) && (!Array.isArray(field.attributes?.options) || !field.attributes.options.length)) fail(file, 'choice field needs options')
    }
    for (const id of requiredIds[type]) if (!ids.has(id)) fail(file, `missing required Issue field: ${id}`)
  }
  const configFile = '.github/ISSUE_TEMPLATE/config.yml'
  const config = parseConfig(configFile)
  if (config && typeof config.blank_issues_enabled !== 'boolean') fail(configFile, 'blank_issues_enabled must be boolean')
  const prFile = '.github/PULL_REQUEST_TEMPLATE.md'
  const pr = files.get(prFile) || ''
  for (const heading of ['Linked Issue', 'Summary', 'Changes', 'Impact', 'Verification', 'Risks and unresolved decisions', 'Reviewer checklist']) {
    if (!new RegExp(`^#{1,2} ${heading}$`, 'm').test(pr)) fail(prFile, `missing PR section: ${heading}`)
  }

  const workflowFile = '.github/workflows/ai-setup.yml'
  const workflow = parseConfig(workflowFile)
  if (workflow) {
    const events = workflow.on
    const job = workflow.jobs?.validate
    if (!nonempty(workflow.name) || !record(events) || !Object.hasOwn(events, 'pull_request') || !Array.isArray(events.push?.branches) || !events.push.branches.includes('main')) fail(workflowFile, 'must run on every pull_request and main push')
    if (record(events) && Object.hasOwn(events, 'pull_request') && !record(events.pull_request)) fail(workflowFile, 'pull_request must be an event mapping')
    if (record(events?.pull_request) && ['paths', 'paths-ignore', 'branches', 'branches-ignore'].some(key => key in events.pull_request)) fail(workflowFile, 'PR check must always report; do not path/branch filter')
    if (workflow.permissions?.contents !== 'read' || Object.values(workflow.permissions || {}).some(value => value !== 'read' && value !== 'none')) fail(workflowFile, 'workflow permissions must be read-only')
    if (!job || job['runs-on'] !== 'ubuntu-latest' || !Number.isInteger(job['timeout-minutes']) || job['timeout-minutes'] < 1 || job['timeout-minutes'] > 10 || !Array.isArray(job.steps) || !job.steps.every(record)) {
      fail(workflowFile, 'missing bounded validator job')
    } else {
      const commands = job.steps.map(step => step.run).filter(Boolean)
      for (const command of ['node scripts/validate-ai-setup.mjs', 'node --test scripts/validate-ai-setup.test.mjs', 'git diff --check']) if (!commands.includes(command)) fail(workflowFile, `missing verification command: ${command}`)
      const checkout = job.steps.find(step => /^actions\/checkout@[0-9a-f]{40}$/.test(step.uses || ''))
      const nodeSetup = job.steps.find(step => /^actions\/setup-node@[0-9a-f]{40}$/.test(step.uses || ''))
      if (!checkout || checkout.with?.['persist-credentials'] !== false || !nodeSetup || String(nodeSetup.with?.['node-version']) !== '24') fail(workflowFile, 'SHA-pinned checkout without persisted credentials and Node 24 setup required')
    }
  }
  return { errors, checkedFiles: files.size, skills: names.size }
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  if (process.argv.length > 2) {
    console.error('Usage: node scripts/validate-ai-setup.mjs (run from any directory)')
    process.exitCode = 1
  } else {
    const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
    const result = validate(root)
    for (const error of result.errors) console.error(`ERROR ${error}`)
    console.log(`${result.errors.length ? 'FAIL' : 'PASS'}: ${result.checkedFiles} AI configuration files, ${result.skills} skills; ${result.errors.length} errors.`)
    console.log('Checks are structural and pattern-based; semantic consistency, external URLs/anchors and runtime integration still require review.')
    process.exitCode = result.errors.length ? 1 : 0
  }
}
