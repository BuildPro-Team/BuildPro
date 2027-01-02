import { followLink } from '../../app/navigation.js'
import { Symbol } from '../../components/Symbol.jsx'
import { ProjectCover } from '../../components/ArchitecturalImage.jsx'
import { formatNumber, t } from '../../i18n/i18n.js'
import { displayDate } from '../project-management/projectValidation.js'
import { taskStateKeys } from './dashboardPresentation.js'

// Shared Architectural UI dashboard building blocks. Every number is a count returned by GET /dashboard;
// every link opens an existing private route. Nothing here grants access: the server scopes all data.

/** Dark hero metric tile (forest elevated surface); `accent` marks the tile that needs a decision. */
export function HeroMetric({ metric, accent = false }) {
  if (!metric) return null
  return <div className={`dashboard-metric dashboard-hero-metric${accent ? ' dashboard-hero-metric--accent' : ''}`}>
    <dt>{t(metric.label)}</dt>
    <dd>{formatNumber(metric.count)}{metric.description && <span className="sr-only">{' '}{t(metric.description)}</span>}</dd>
  </div>
}

/** Light card metric tile. */
export function MetricTile({ metric, tone = '', label, children }) {
  if (!metric) return null
  return <div className={`dashboard-metric dashboard-tile${tone ? ` dashboard-tile--${tone}` : ''}`}>
    <dt>{label ?? t(metric.label)}</dt>
    <dd>{formatNumber(metric.count)}{metric.description && <span className="sr-only">{' '}{t(metric.description)}</span>}{children}</dd>
  </div>
}

export function Card({ id, title, subtitle, aside, children, className = '' }) {
  return <section className={`dashboard-card ${className}`.trim()} aria-labelledby={id}>
    <header className="dashboard-card__header">
      <div><h2 id={id}>{title}</h2>{subtitle && <p>{subtitle}</p>}</div>
      {aside}
    </header>
    {children}
  </section>
}

export function CountPill({ tone = 'warning', icon, children }) {
  return <span className={`dashboard-pill dashboard-pill--${tone}`}>{icon ? <Symbol name={icon} size={16} /> : <span className="dashboard-pill__dot" aria-hidden="true" />}{children}</span>
}

/** Material Requests awaiting the Manager's decision: id + title from the dashboard preview, opened on the existing route. */
export function DecisionRows({ rows, compact = false }) {
  if (!rows.length) return <p className="dashboard-empty">{t("No Material Requests are waiting for your decision.")}</p>
  return <ul className={`dashboard-rows${compact ? ' dashboard-rows--compact' : ''}`}>
    {rows.map((row, index) => <li key={row.href}>
      <a className="dashboard-row" href={row.href} onClick={followLink} aria-label={t('Review {title}', { title: row.title })}>
        <span className="dashboard-row__text">
          <span className="dashboard-row__meta">{t("Material Request")} · <span className="dashboard-status-code">{t("Pending approval")}</span></span>
          <bdi className="dashboard-row__title">{row.title}</bdi>
        </span>
        <span className={`dashboard-row__action${index === 0 ? ' dashboard-row__action--primary' : ''}`} aria-hidden="true">{compact ? t("Review") : t("Review Request")}</span>
      </a>
    </li>)}
  </ul>
}

/** Plain preview rows for the other role dashboards (existing record routes). */
export function PreviewRows({ rows }) {
  if (!rows.length) return <p className="dashboard-empty">{t("No records to show.")}</p>
  return <ul className="dashboard-rows">
    {rows.map(row => <li key={row.href}>
      <a className="dashboard-row" href={row.href} onClick={followLink}>
        <bdi className="dashboard-row__title">{row.title}</bdi>
        <span className="dashboard-row__link" aria-hidden="true">{t("Open")}<Symbol name="arrowForward" size={16} /></span>
      </a>
    </li>)}
  </ul>
}

// Accessible summary keeps the lifecycle wording used across BuildPro.
const summaryKeys = [['tasksNotStarted', 'Tasks not started'], ['tasksInProgress', 'Tasks in progress'], ['tasksCompleted', 'Completed tasks']]

/** Stacked task-state bar; overdue Tasks are counted inside their lifecycle state and shown as a separate badge. */
export function TaskBar({ counts, legend = 'full' }) {
  const total = taskStateKeys.reduce((sum, [key]) => sum + counts.get(key), 0)
  const summary = summaryKeys.map(([key, label]) => `${formatNumber(counts.get(key))} ${t(label).toLowerCase()}`).join(', ')
  return <>
    <div className="dashboard-taskbar" role="img" aria-label={t('Task counts: {summary}', { summary })}>
      {total > 0 && taskStateKeys.map(([key, , tone]) => counts.get(key) > 0 && <span key={key} className={`dashboard-tasks__segment dashboard-tasks__segment--${tone}`} style={{ flexGrow: counts.get(key) }} />)}
    </div>
    {legend === 'full'
      ? <ul className="dashboard-task-legend" aria-hidden="true">
        {taskStateKeys.map(([key, label, tone]) => <li key={key}><span className="dashboard-task-legend__label"><span className={`dashboard-swatch dashboard-tasks__segment--${tone}`} />{t(label)}</span><strong>{formatNumber(counts.get(key))}</strong></li>)}
      </ul>
      : <p className="dashboard-task-inline" aria-hidden="true">
        {taskStateKeys.map(([key, label]) => <span key={key}>{t(label)}: {formatNumber(counts.get(key))}</span>)}
      </p>}
    <p className="sr-only">{t('{count} total tasks', { count: formatNumber(total) })}</p>
  </>
}

/** Illustrative project card (Projects list API rows); the cover is decorative and labelled as illustrative. */
export function ProjectCard({ project, size = 'card' }) {
  const href = `/projects/${project.projectId}`
  return <article className={`dashboard-project dashboard-project--${size}`}>
    <div className="dashboard-project__media">
      <ProjectCover projectId={project.projectId} className="dashboard-project__image" sizes="(max-width: 767px) 100vw, 360px" />
      <span className={`dashboard-status dashboard-status--${project.status.toLowerCase()}`}>{project.status === 'ACTIVE' ? t('Active') : t('Completed')}</span>
    </div>
    <div className="dashboard-project__body">
      <div>
        <h3><a href={href} onClick={followLink}><bdi>{project.name}</bdi></a></h3>
        <ProjectCreated value={project.createdAt} />
      </div>
      <a className="dashboard-link" href={href} onClick={followLink} aria-label={t('Open {name}', { name: project.name })}>
        <span>{t("Open Workspace")}</span><Symbol name="arrowForward" size={16} />
      </a>
    </div>
  </article>
}

export function ProjectCreated({ value }) {
  return <span className="dashboard-mono">{t("Created")} <time dateTime={value}>{displayDate(value)}</time></span>
}
