import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { Link, useOutletContext, useParams } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { Badge, Button, Card, ErrorBox, Field, Input, PageHeader, Spinner, SuccessBox } from '../../components/ui'

type Organization = { id: string; name: string; slug: string; myRole?: string }

type Settings = {
  id: string | null
  name: string
  slug: string
  isPublished: boolean
  serviceIds: string[]
  updatedAt: string | null
}

type Service = { id: string; name: string }

export function StatusPageSettingsPage() {
  const { organization } = useOutletContext<{ organization: Organization }>()
  const { orgId } = useParams()
  const isOwner = organization.myRole === 'Owner'

  const [settings, setSettings] = useState<Settings | null>(null)
  const [services, setServices] = useState<Service[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      const [pageSettings, serviceList] = await Promise.all([
        api<Settings>(`/api/organizations/${orgId}/status-page`),
        api<Service[]>(`/api/organizations/${orgId}/services`),
      ])
      setSettings(pageSettings)
      setServices(serviceList)
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load the status page settings.')
    } finally {
      setLoading(false)
    }
  }, [orgId])

  useEffect(() => {
    void load()
  }, [load])

  async function save(event: FormEvent) {
    event.preventDefault()
    if (!settings) return
    setError('')
    setNotice('')
    try {
      await api(`/api/organizations/${orgId}/status-page`, {
        method: 'PUT',
        body: JSON.stringify({
          name: settings.name,
          slug: settings.slug,
          isPublished: settings.isPublished,
          serviceIds: settings.serviceIds,
        }),
      })
      setNotice('Status page saved.')
      await load()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the status page.')
    }
  }

  function toggleService(id: string) {
    if (!settings) return
    setSettings({
      ...settings,
      serviceIds: settings.serviceIds.includes(id)
        ? settings.serviceIds.filter((value) => value !== id)
        : [...settings.serviceIds, id],
    })
  }

  if (loading) return <Spinner label="Loading status page settings…" />
  if (!settings) return <ErrorBox message={error || 'Could not load the status page.'} />

  return (
    <div>
      <PageHeader
        title="Public status page"
        description="Choose what visitors see and whether the page is published."
        actions={
          settings.isPublished && settings.slug ? (
            <Link to={`/status/${settings.slug}`} className="text-sm font-medium text-slate-700 underline">
              Open public page
            </Link>
          ) : (
            <Badge label="Not published" tone="neutral" />
          )
        }
      />
      {error && <div className="mb-4"><ErrorBox message={error} /></div>}
      {notice && <div className="mb-4"><SuccessBox message={notice} /></div>}

      <div className="grid gap-6 lg:grid-cols-2">
        <Card title="Page settings">
          <form onSubmit={save} className="space-y-3">
            <Field label="Page name">
              <Input
                required
                value={settings.name}
                disabled={!isOwner}
                onChange={(event) => setSettings({ ...settings, name: event.target.value })}
              />
            </Field>
            <Field label="Public slug" hint={`Public URL: /status/${settings.slug || 'your-slug'}`}>
              <Input
                required
                value={settings.slug}
                disabled={!isOwner}
                onChange={(event) => setSettings({ ...settings, slug: event.target.value.toLowerCase() })}
              />
            </Field>
            <label className="flex items-center gap-2 text-sm text-slate-700">
              <input
                type="checkbox"
                disabled={!isOwner}
                checked={settings.isPublished}
                onChange={(event) => setSettings({ ...settings, isPublished: event.target.checked })}
              />
              Publish the page for everyone
            </label>
            {isOwner ? (
              <Button type="submit">Save status page</Button>
            ) : (
              <p className="text-sm text-slate-500">Only organization owners can change these settings.</p>
            )}
          </form>
        </Card>

        <Card title="Services on the page" description="Only selected services appear publicly.">
          {services.length === 0 ? (
            <p className="text-sm text-slate-500">This organization has no services yet.</p>
          ) : (
            <ul className="space-y-2">
              {services.map((service) => (
                <li key={service.id}>
                  <label className="flex items-center gap-2 text-sm text-slate-700">
                    <input
                      type="checkbox"
                      disabled={!isOwner}
                      checked={settings.serviceIds.includes(service.id)}
                      onChange={() => toggleService(service.id)}
                    />
                    {service.name}
                  </label>
                </li>
              ))}
            </ul>
          )}
        </Card>
      </div>
    </div>
  )
}
