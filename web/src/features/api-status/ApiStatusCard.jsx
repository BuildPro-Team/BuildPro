import { useApiHealth } from '../../hooks/useApiHealth.js'
import { getApiBaseUrl } from '../../services/apiClient.js'
import { t } from '../../i18n/i18n.js'

const statusCopy = {
  loading: {
    label: 'Checking API',
    title: 'Connecting to the backend…',
    detail: 'The application is requesting the public health endpoint.',
  },
  healthy: {
    label: 'API available',
    title: 'Backend connection is healthy',
    detail: 'The shared ASP.NET Core API responded successfully.',
  },
  unavailable: {
    label: 'API unavailable',
    title: 'Backend could not be reached',
    detail: 'Start the API locally, then retry this connectivity check.',
  },
}

export function ApiStatusCard() {
  const { status, health, error, retry } = useApiHealth()
  const content = statusCopy[status]

  return (
    <article className="api-card" aria-live="polite">
      <div className="api-card__header">
        <span className={`connection-indicator connection-indicator--${status}`} aria-hidden="true" />
        <span>{t(content.label)}</span>
      </div>
      <h2>{t(content.title)}</h2>
      <p>{error ?? content.detail}</p>

      <dl className="api-details">
        <div>
          <dt>{t("Endpoint")}</dt>
          <dd>{getApiBaseUrl()}/api/v1/health</dd>
        </div>
        <div>
          <dt>{t("Service")}</dt>
          <dd>{health?.service ?? t('BuildPro.Api')}</dd>
        </div>
      </dl>

      {status === 'unavailable' && (
        <button className="secondary-button" type="button" onClick={retry}>{t("Retry connection")}</button>
      )}
    </article>
  )
}
