import { useCallback, useMemo, useState } from 'react'
import { followLink } from '../../app/navigation.js'
import { useProjectRead } from '../project-management/useProjectRequests.js'
import { taskStatuses } from '../task-management/taskApi.js'
import { TopbarActions } from '../../layouts/WorkspaceChrome.jsx'
import { usePageTrail } from '../../layouts/workspaceChromeContext.js'
import { Symbol } from '../../components/Symbol.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { Avatar, Chips, Day, Drawer, Empty, Eyebrow, Failure, LinkButton, Loading, Notice, Pill, Segmented, ShortId } from '../manager-workspace/ManagerKit.jsx'
import { executionFocus, isMine, isOverdue, taskScope, utcToday } from './siteModel.js'
import { IllustrativeTag, SiteVisual } from './SiteVisual.jsx'
import './site-workspace.css'

const columns = ['NOT_STARTED', 'IN_PROGRESS', 'COMPLETED']
const tone = { NOT_STARTED: 'neutral', IN_PROGRESS: 'accent', COMPLETED: 'success' }
const maxPages = 10

/** SE-02 · Site Tasks Workspace. Read-and-navigate board; lifecycle actions happen in the execution studio. */
export function SiteTasksPage({ api, projects, projectId, user }) {
  const [scope, setScope] = useState('MINE'); const [view, setView] = useState('BOARD'); const [open, setOpen] = useState(null)
  const [today] = useState(utcToday)
  const projectRead = useProjectRead(useCallback(signal => projects.detail(projectId, signal), [projects, projectId]))
  const read = useProjectRead(useCallback(async signal => {
    const rows = []; let page = 1; let result
    do { result = await api.list(projectId, { page, pageSize: 100 }, signal); rows.push(...result.data); page += 1 }
    while (page <= result.page.totalPages && page <= maxPages)
    return { tasks: rows, total: result.page.totalItems }
  }, [api, projectId]))
  const project = projectRead.data?.project
  usePageTrail([{ label: t('Projects'), href: '/projects', ariaLabel: t('Back to Projects') },
    { label: project?.name ?? t('Project'), href: '/projects/' + projectId }, { label: t('Site Tasks') }])
  const tasks = useMemo(() => read.data?.tasks ?? [], [read.data])
  const mine = tasks.filter(task => isMine(task, user.id)).length
  const visible = taskScope(tasks, scope, user.id)
  const focus = executionFocus(tasks, user.id, today)
  const selected = tasks.find(task => task.taskId === open)

  return <div className="aw-page">
    <TopbarActions><LinkButton href={`/projects/${projectId}/material-requests`} icon="inventory2">{t('Material Requests')}</LinkButton></TopbarActions>
    <section className="sw-split-hero" aria-labelledby="site-tasks-title">
      <div className="aw-masthead__card">
        <div className="aw-masthead__top"><Eyebrow>{t('Architectural Execution Command Board')}</Eyebrow>
          {project && <Pill tone={project.status === 'ACTIVE' ? 'primary' : 'neutral'}><bdi>{project.name}</bdi> · {project.status === 'ACTIVE' ? t('Active') : t('Completed')}</Pill>}</div>
        <h1 id="site-tasks-title" tabIndex={-1}>{t('Site Tasks Workspace')}</h1>
        <p className="aw-lede">{t('Execute your assigned construction packages and follow peer engineering milestones across the loaded project tasks.')}</p>
        {project?.status === 'COMPLETED' && <Notice>{t('This Project is completed. Its tasks are read-only.')}</Notice>}
      </div>
      <figure className="sw-media-card">
        <SiteVisual visual={{ set: 'photo', name: 'roleSiteEngineer' }} priority sizes="(max-width: 1100px) 100vw, 33vw" icon="assignment" />
        <figcaption><IllustrativeTag />
          <span className="aw-label sw-on-dark">{t('Loaded execution scope')}</span>
          <strong className="aw-mono">{read.data ? t('{mine} assigned · {loaded} loaded', { mine: formatNumber(mine), loaded: formatNumber(tasks.length) }) : '—'}</strong>
          <span className="aw-small sw-on-dark">{t('Overdue uses the UTC calendar date')}</span></figcaption>
      </figure>
    </section>
    {projectRead.status === 'error' && <Failure error={projectRead.error} onRetry={projectRead.reload} />}
    {read.status === 'loading' && <Loading label={t('tasks')} />}
    {read.status === 'error' && <Failure error={read.error} onRetry={read.reload} />}
    {read.status === 'ready' && <>
      {read.data.total > tasks.length && <Notice tone="warning">{t('Showing the first {loaded} of {total} tasks.', { loaded: formatNumber(tasks.length), total: formatNumber(read.data.total) })}</Notice>}
      <section className="aw-card aw-card--pad" aria-labelledby="focus-title">
        <header className="aw-card__header"><h2 id="focus-title">{t('Immediate Execution Focus')}</h2><Pill tone={focus.length ? 'accent' : 'neutral'}>{t('{count} actionable', { count: formatNumber(focus.length) })}</Pill></header>
        {focus.length ? <ul className="sw-focus">{focus.slice(0, 4).map(task => <li key={task.taskId}>
          <a className="sw-focus__card" href={'/tasks/' + task.taskId} onClick={followLink}>
            <span className="sw-focus__line"><Pill tone={tone[task.status]}>{t(taskStatuses[task.status])}</Pill>{isOverdue(task, today) && <Pill tone="error">{t('Overdue')}</Pill>}</span>
            <span className="aw-strong"><bdi>{task.title}</bdi></span>
            <span className="aw-mono aw-small aw-muted">{t('Due')} <Day value={task.dueDate} fallback="No due date" /></span>
            <span className="sw-focus__go">{t('Open Execution Studio')}<Symbol name="arrowForward" size={16} /></span>
          </a></li>)}</ul>
          : <p className="aw-muted">{t('No unfinished task assigned to you can be acted on right now.')}</p>}
      </section>
      <div className="sw-toolbar">
        <Chips label={t('Task scope')} value={scope} onChange={setScope} options={[
          { value: 'MINE', label: t('Assigned to me'), count: mine }, { value: 'ALL', label: t('All loaded'), count: tasks.length }]} />
        <Segmented label={t('Task view')} value={view} onChange={setView} options={[{ value: 'BOARD', label: t('Board'), icon: 'gridView' }, { value: 'LIST', label: t('List'), icon: 'viewList' }]} />
      </div>
      {!visible.length ? <Empty title={scope === 'MINE' ? t('No tasks are assigned to you in this Project.') : t('No Tasks yet.')} icon="assignment" />
        : view === 'BOARD' ? <div className="aw-kanban">{columns.map((status, index) => {
          const rows = visible.filter(task => task.status === status)
          return <section key={status} className="aw-kanban__column" aria-labelledby={`se-col-${status}`}>
            <header className="aw-kanban__head"><span className="aw-kanban__num" aria-hidden="true">{String(index + 1).padStart(2, '0')}</span>
              <h2 id={`se-col-${status}`}>{t(taskStatuses[status])}</h2><span className="aw-mono aw-muted">{formatNumber(rows.length)}</span></header>
            {rows.length ? <ul className="aw-kanban__list">{rows.map(task => <li key={task.taskId}><TaskCard task={task} user={user} today={today} onInspect={() => setOpen(task.taskId)} /></li>)}</ul>
              : <p className="aw-kanban__empty">{t('No Tasks in this column.')}</p>}
          </section>
        })}</div>
        : <div className="aw-table-wrap"><table className="aw-table">
          <caption className="sr-only">{t('Tasks')}</caption>
          <thead><tr><th scope="col">{t('Task')}</th><th scope="col">{t('Status')}</th><th scope="col">{t('Site Engineer')}</th><th scope="col">{t('Due date')}</th><th scope="col" className="aw-end">{t('Access')}</th></tr></thead>
          <tbody>{visible.map(task => <tr key={task.taskId}>
            <td><button type="button" className="aw-link-btn" onClick={() => setOpen(task.taskId)}><bdi>{task.title}</bdi></button></td>
            <td><Pill tone={tone[task.status]}>{t(taskStatuses[task.status])}</Pill></td>
            <td>{task.assigneeName ? <bdi>{task.assigneeName}</bdi> : t('Unassigned')}</td>
            <td className={`aw-mono ${isOverdue(task, today) ? 'aw-text-error' : ''}`}><Day value={task.dueDate} fallback="No date" />{isOverdue(task, today) && <span className="sr-only"> {t('Overdue')}</span>}</td>
            <td className="aw-end"><Access task={task} /></td>
          </tr>)}</tbody></table></div>}
    </>}
    {selected && <Drawer tone="dark" onClose={() => setOpen(null)} kicker={project ? <bdi>{project.name}</bdi> : t('Task')} title={<bdi>{selected.title}</bdi>}
      footer={<><button type="button" className="aw-btn aw-btn--secondary" onClick={() => setOpen(null)}>{t('Close')}</button>
        <LinkButton href={'/tasks/' + selected.taskId} variant="primary" icon="arrowForward">{t('Open Execution & Materials Studio')}</LinkButton></>}>
      <ol className="aw-stepper" aria-label={t('Task lifecycle')}>{columns.map(step => <li key={step} aria-current={step === selected.status ? 'step' : undefined}
        className={step === selected.status ? 'aw-stepper__step aw-stepper__step--current' : 'aw-stepper__step'}>{t(taskStatuses[step])}</li>)}</ol>
      <dl className="aw-facts">
        <div className="aw-kv"><dt>{t('Assigned engineer')}</dt><dd>{selected.assigneeName ? <bdi>{selected.assigneeName}</bdi> : t('Unassigned')}{isMine(selected, user.id) ? ` · ${t('You')}` : ''}</dd></div>
        <div className="aw-kv"><dt>{t('Due date')}</dt><dd className="aw-mono"><Day value={selected.dueDate} fallback="No due date" /></dd></div>
      </dl>
      {isOverdue(selected, today) && <Notice tone="warning">{t('Past its UTC due date while unfinished.')}</Notice>}
      <p className="aw-small aw-muted"><Access task={selected} /> · <ShortId value={selected.taskId} /></p>
    </Drawer>}
  </div>
}

function Access({ task }) {
  if (task.status === 'COMPLETED') return <Pill tone="success">{t('Completed · Immutable')}</Pill>
  return task.canOperate ? <Pill tone="accent">{t('Your turn')}</Pill> : <Pill tone="outline">{t('Read-only')}</Pill>
}

function TaskCard({ task, user, today, onInspect }) {
  const overdue = isOverdue(task, today)
  return <article className={`aw-card aw-task aw-task--${tone[task.status]}${task.canOperate && task.status !== 'COMPLETED' ? ' sw-task--actionable' : ''}`}>
    <div className="aw-task__flags"><ShortId value={task.taskId} />{overdue && <Pill tone="error">{t('Overdue')}</Pill>}<Access task={task} /></div>
    <h3><button type="button" className="aw-task__open" onClick={onInspect}><bdi>{task.title}</bdi></button></h3>
    <div className="aw-card__foot">
      <div className="aw-person"><Avatar name={task.assigneeName ?? ''} tone={isMine(task, user.id) ? 'manager' : task.assigneeName ? 'soft' : 'muted'} size="sm" />
        <div><p className="aw-strong">{task.assigneeName ? <bdi>{task.assigneeName}</bdi> : t('Unassigned')}</p>
          <p className={`aw-mono ${overdue ? 'aw-text-error' : 'aw-muted'}`}><Day value={task.dueDate} fallback="No due date" /></p></div></div>
      <a className="aw-text-btn sw-raise" href={'/tasks/' + task.taskId} onClick={followLink} aria-label={t('Open {title}', { title: task.title })}>{t('Open')}<Symbol name="arrowForward" size={16} /></a>
    </div>
  </article>
}
