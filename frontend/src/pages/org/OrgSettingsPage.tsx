import { useCallback, useEffect, useState, type FormEvent } from 'react'
import { useOutletContext, useParams } from 'react-router-dom'
import { api, ApiError } from '../../lib/api'
import { formatDateTime } from '../../lib/format'
import { useAuth } from '../../lib/auth'
import {
  Badge,
  Button,
  Card,
  EmptyState,
  ErrorBox,
  Field,
  Input,
  PageHeader,
  Select,
  Spinner,
  SuccessBox,
} from '../../components/ui'

type Organization = { id: string; name: string; slug: string; createdAt: string; myRole?: string }
type Member = { id: string; email: string; displayName: string; role: 'Owner' | 'Member'; joinedAt: string }
type Invitation = {
  id: string
  email: string
  role: string
  token: string
  expiresAt: string
  acceptedAt: string | null
  createdAt: string
}
type AuditEntry = { id: string; action: string; description: string | null; createdAt: string; actorEmail: string | null }

export function OrgSettingsPage() {
  const { organization } = useOutletContext<{ organization: Organization }>()
  const { orgId } = useParams()
  const { me, refresh } = useAuth()
  const isOwner = organization.myRole === 'Owner' || me?.isPlatformManager === true

  const [members, setMembers] = useState<Member[]>([])
  const [invitations, setInvitations] = useState<Invitation[]>([])
  const [audit, setAudit] = useState<AuditEntry[]>([])
  const [loading, setLoading] = useState(true)
  const [error, setError] = useState('')
  const [notice, setNotice] = useState('')

  const [name, setName] = useState(organization.name)
  const [slug, setSlug] = useState(organization.slug)
  const [inviteEmail, setInviteEmail] = useState('')
  const [inviteRole, setInviteRole] = useState('Member')
  const [inviteLink, setInviteLink] = useState('')
  const [transferTarget, setTransferTarget] = useState('')
  const [confirmTransfer, setConfirmTransfer] = useState(false)

  const loadMembers = useCallback(async () => {
    const list = await api<Member[]>(`/api/organizations/${orgId}/members`)
    setMembers(list)
  }, [orgId])

  const loadInvitations = useCallback(async () => {
    if (!isOwner) return
    setInvitations(await api<Invitation[]>(`/api/organizations/${orgId}/invitations`))
  }, [orgId, isOwner])

  const loadAudit = useCallback(async () => {
    if (!isOwner) return
    try {
      setAudit(await api<AuditEntry[]>(`/api/organizations/${orgId}/audit`))
    } catch {
      // Audit history is owner-only; hide silently for others.
    }
  }, [orgId, isOwner])

  const load = useCallback(async () => {
    setLoading(true)
    setError('')
    try {
      await Promise.all([loadMembers(), loadInvitations(), loadAudit()])
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not load organization settings.')
    } finally {
      setLoading(false)
    }
  }, [loadMembers, loadInvitations, loadAudit])

  useEffect(() => {
    void load()
  }, [load])

  async function saveDetails(event: FormEvent) {
    event.preventDefault()
    setError('')
    setNotice('')
    try {
      await api(`/api/organizations/${orgId}`, {
        method: 'PUT',
        body: JSON.stringify({ name, slug }),
      })
      setNotice('Organization details saved.')
      await refresh()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not save the organization.')
    }
  }

  async function invite(event: FormEvent) {
    event.preventDefault()
    setError('')
    setNotice('')
    setInviteLink('')
    try {
      const result = await api<Invitation>(`/api/organizations/${orgId}/invitations`, {
        method: 'POST',
        body: JSON.stringify({ email: inviteEmail, role: inviteRole }),
      })
      setInviteEmail('')
      setInviteLink(`${window.location.origin}/invite/${result.token}`)
      setNotice('Invitation created. Copy the link and send it to the user.')
      await loadInvitations()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not create the invitation.')
    }
  }

  async function revokeInvitation(id: string) {
    setError('')
    setNotice('')
    try {
      await api(`/api/organizations/${orgId}/invitations/${id}`, { method: 'DELETE' })
      setNotice('Invitation revoked.')
      await loadInvitations()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not revoke the invitation.')
    }
  }

  async function removeMember(member: Member) {
    if (!window.confirm(`Remove ${member.displayName} from this organization?`)) return
    setError('')
    setNotice('')
    try {
      await api(`/api/organizations/${orgId}/members/${member.id}`, { method: 'DELETE' })
      setNotice('Member removed.')
      await loadMembers()
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not remove the member.')
    }
  }

  async function transferOwnership() {
    setError('')
    setNotice('')
    try {
      await api(`/api/organizations/${orgId}/owner`, {
        method: 'PUT',
        body: JSON.stringify({ userId: transferTarget, confirm: true }),
      })
      setNotice('Ownership transferred. You are now a member.')
      setConfirmTransfer(false)
      setTransferTarget('')
      await Promise.all([loadMembers(), refresh()])
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Could not transfer ownership.')
    }
  }

  if (loading) return <Spinner label="Loading settings…" />

  const nonOwnerMembers = members.filter((member) => member.role !== 'Owner')

  return (
    <div>
      <PageHeader title="Organization settings" description={`${organization.name} · /${organization.slug}`} />
      {error && <div className="mb-4"><ErrorBox message={error} /></div>}
      {notice && <div className="mb-4"><SuccessBox message={notice} /></div>}

      <div className="grid gap-6 lg:grid-cols-2">
        <Card title="Details" description={isOwner ? 'Owners can rename the organization.' : 'Only owners can edit these.'}>
          <form onSubmit={saveDetails} className="space-y-3">
            <Field label="Name">
              <Input value={name} disabled={!isOwner} onChange={(event) => setName(event.target.value)} />
            </Field>
            <Field label="Slug" hint="Used in public links. Letters, numbers, - or _.">
              <Input value={slug} disabled={!isOwner} onChange={(event) => setSlug(event.target.value)} />
            </Field>
            {isOwner && <Button type="submit">Save details</Button>}
          </form>
        </Card>

        <Card title="Members" description="Owners manage members; anyone can leave.">
          <ul className="divide-y divide-slate-100">
            {members.map((member) => (
              <li key={member.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                <div>
                  <p className="text-sm font-medium text-slate-900">
                    {member.displayName} {member.id === me?.id && <span className="text-slate-400">(you)</span>}
                  </p>
                  <p className="text-xs text-slate-500">
                    {member.email} · joined {formatDateTime(member.joinedAt)}
                  </p>
                </div>
                <div className="flex items-center gap-2">
                  <Badge label={member.role} tone={member.role === 'Owner' ? 'ok' : 'neutral'} />
                  {(isOwner && member.role !== 'Owner') || member.id === me?.id ? (
                    <Button variant="ghost" onClick={() => void removeMember(member)}>
                      {member.id === me?.id && member.role !== 'Owner' ? 'Leave' : 'Remove'}
                    </Button>
                  ) : null}
                </div>
              </li>
            ))}
          </ul>
        </Card>

        {isOwner && (
          <Card title="Invite a member" description="No email service is connected yet, so share the generated link.">
            <form onSubmit={invite} className="space-y-3">
              <div className="grid gap-3 sm:grid-cols-2">
                <Field label="Email">
                  <Input
                    type="email"
                    required
                    value={inviteEmail}
                    onChange={(event) => setInviteEmail(event.target.value)}
                  />
                </Field>
                <Field label="Role">
                  <Select value={inviteRole} onChange={(event) => setInviteRole(event.target.value)}>
                    <option value="Member">Member</option>
                    <option value="Owner">Owner</option>
                  </Select>
                </Field>
              </div>
              <Button type="submit">Create invitation</Button>
            </form>
            {inviteLink && (
              <div className="mt-3 rounded-lg bg-slate-50 p-3">
                <p className="text-xs text-slate-500">Invitation link</p>
                <div className="mt-1 flex gap-2">
                  <Input readOnly value={inviteLink} onFocus={(event) => event.target.select()} />
                  <Button
                    variant="secondary"
                    onClick={() => {
                      void navigator.clipboard.writeText(inviteLink)
                      setNotice('Invitation link copied.')
                    }}
                  >
                    Copy
                  </Button>
                </div>
              </div>
            )}
            {invitations.length > 0 && (
              <ul className="mt-4 divide-y divide-slate-100">
                {invitations.map((invitation) => (
                  <li key={invitation.id} className="flex flex-wrap items-center justify-between gap-2 py-2">
                    <div>
                      <p className="text-sm font-medium">{invitation.email}</p>
                      <p className="text-xs text-slate-500">
                        {invitation.role} · expires {formatDateTime(invitation.expiresAt)} ·{' '}
                        {invitation.acceptedAt ? 'accepted' : 'pending'}
                      </p>
                    </div>
                    {!invitation.acceptedAt && (
                      <div className="flex gap-1">
                        <Button
                          variant="ghost"
                          onClick={() => {
                            void navigator.clipboard.writeText(`${window.location.origin}/invite/${invitation.token}`)
                            setNotice('Invitation link copied.')
                          }}
                        >
                          Copy link
                        </Button>
                        <Button variant="ghost" onClick={() => void revokeInvitation(invitation.id)}>
                          Revoke
                        </Button>
                      </div>
                    )}
                  </li>
                ))}
              </ul>
            )}
          </Card>
        )}

        {isOwner && (
          <Card title="Transfer ownership" description="The new owner gets full control. You become a member.">
            {!confirmTransfer ? (
              <div className="space-y-3">
                <Field label="New owner">
                  <Select value={transferTarget} onChange={(event) => setTransferTarget(event.target.value)}>
                    <option value="">Select a member…</option>
                    {nonOwnerMembers.map((member) => (
                      <option key={member.id} value={member.id}>
                        {member.displayName} ({member.email})
                      </option>
                    ))}
                  </Select>
                </Field>
                <Button
                  variant="danger"
                  disabled={!transferTarget}
                  onClick={() => setConfirmTransfer(true)}
                >
                  Transfer ownership…
                </Button>
              </div>
            ) : (
              <div className="space-y-3">
                <p className="text-sm text-slate-700">
                  Transfer ownership to{' '}
                  <strong>{members.find((member) => member.id === transferTarget)?.displayName}</strong>? You will
                  become a member and lose owner permissions.
                </p>
                <div className="flex gap-2">
                  <Button variant="danger" onClick={() => void transferOwnership()}>
                    Yes, transfer
                  </Button>
                  <Button variant="secondary" onClick={() => setConfirmTransfer(false)}>
                    Cancel
                  </Button>
                </div>
              </div>
            )}
          </Card>
        )}

        {isOwner && (
          <Card title="Audit history" description="Important changes in this organization." className="lg:col-span-2">
            {audit.length === 0 ? (
              <EmptyState title="No audit entries yet" />
            ) : (
              <ul className="divide-y divide-slate-100 text-sm">
                {audit.map((entry) => (
                  <li key={entry.id} className="flex items-start justify-between gap-3 py-2">
                    <div>
                      <p className="font-medium text-slate-800">{entry.action}</p>
                      <p className="text-xs text-slate-500">
                        {entry.description ?? ''} {entry.actorEmail ? `· ${entry.actorEmail}` : ''}
                      </p>
                    </div>
                    <span className="shrink-0 text-xs text-slate-400">{formatDateTime(entry.createdAt)}</span>
                  </li>
                ))}
              </ul>
            )}
          </Card>
        )}
      </div>
    </div>
  )
}
