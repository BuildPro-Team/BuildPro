import { ApiStatusCard } from '../api-status/ApiStatusCard.jsx'
import { approvedModules } from '../moduleCatalog.js'

export function DashboardPage() {
  return (
    <div className="dashboard-page">
      <section className="page-intro">
        <div>
          <span className="eyebrow">BuildPro workspace</span>
          <h1>Development foundation is ready</h1>
          <p>
            A shared starting point for the construction procurement web and mobile clients.
            Business workflows will be added only after their contracts and transition rules are approved.
          </p>
        </div>
        <span className="milestone-badge">Step 5</span>
      </section>

      <section className="overview-grid" aria-label="Foundation status">
        <article className="foundation-card foundation-card--primary">
          <span className="eyebrow eyebrow--dark">Architecture</span>
          <h2>One API. Two clients. One source of business truth.</h2>
          <p>
            Web and Flutter use the same versioned REST API. Neither client connects directly to PostgreSQL.
          </p>
          <div className="flow-line" aria-label="Web and Mobile connect to API, which connects to PostgreSQL">
            <span>Web</span>
            <i aria-hidden="true" />
            <span>API v1</span>
            <i aria-hidden="true" />
            <span>PostgreSQL</span>
          </div>
        </article>

        <ApiStatusCard />
      </section>

      <section className="module-section">
        <div className="section-heading">
          <div>
            <span className="eyebrow">Approved scope</span>
            <h2>Functional modules</h2>
          </div>
          <span className="module-count">14 modules</span>
        </div>

        <div className="module-grid">
          {approvedModules.map((module, index) => (
            <article className="module-card" key={module.id}>
              <span className="module-card__number">{String(index + 1).padStart(2, '0')}</span>
              <h3>{module.name}</h3>
              <p>{module.summary}</p>
            </article>
          ))}
        </div>
      </section>
    </div>
  )
}
