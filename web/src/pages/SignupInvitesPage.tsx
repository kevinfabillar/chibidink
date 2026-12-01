import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query'
import clsx from 'clsx'
import { Check, Copy, Link2, Plus, UserCog, X } from 'lucide-react'
import { useState, type FormEvent } from 'react'
import { adminApi } from '../api/api'
import type { LinkStatus, ManagerInfo, SignupInvite } from '../api/types'
import { Button } from '../components/ui/Button'
import { EmptyState } from '../components/ui/EmptyState'
import { ErrorPage, PageError } from '../components/ui/ErrorPage'
import { ErrorNote, Field, Spinner } from '../components/ui/primitives'
import { TopBar } from '../components/ui/TopBar'
import { queryKeys, useLinkStatus } from '../hooks/queries'

const linkFor = (code: string) => `${window.location.origin}/register?invite=${code}`

const date = (iso: string) => new Date(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric' })

const statusStyle: Record<SignupInvite['status'], string> = {
  Open: 'bg-lime/20 text-lime',
  Used: 'bg-sky-400/20 text-sky-300',
  Expired: 'bg-white/10 text-muted',
  Revoked: 'bg-danger/15 text-danger',
}
const statusLabel: Record<SignupInvite['status'], string> = { Open: 'Open', Used: 'Joined', Expired: 'Expired', Revoked: 'Turned off' }

/**
 * Sign-up links (creating an account needs one; each makes one account, valid 7 days).
 * Managers: up to their member limit. Admins: no limit, and they choose the managers.
 */
export function SignupInvitesPage() {
  const status = useLinkStatus()
  const me = status.data
  const allowed = !!(me?.isAdmin || me?.isManager)
  const client = useQueryClient()
  const invites = useQuery({ queryKey: queryKeys.signupInvites, queryFn: adminApi.invites, enabled: allowed })
  const refresh = () => client.invalidateQueries({ queryKey: ['admin'] })
  const create = useMutation({ mutationFn: adminApi.createInvite, onSuccess: refresh })
  const revoke = useMutation({ mutationFn: adminApi.revokeInvite, onSuccess: refresh })

  if (status.isLoading) return <Spinner />
  if (!me || !allowed) return <ErrorPage kind="notFound" />
  const full = me.memberLimit !== null && me.members + me.openLinks >= me.memberLimit
  const fresh = create.data

  return (
    <div className="mx-auto max-w-2xl">
      <TopBar back="/profile" title="Sign-up links" sub="New players need a link to create an account." />

      <section className="card space-y-3 p-5">
        {me.isManager && <MemberMeter status={me} />}
        <p className="text-sm text-muted">Each link creates one account and stops working after 7 days. Send it to one person.</p>
        <Button icon={<Plus className="size-4" />} loading={create.isPending} disabled={full} onClick={() => create.mutate()} block>
          {full ? 'No spots left' : 'New sign-up link'}
        </Button>
        {full && (
          <p className="text-center text-xs text-muted">
            {me.openLinks > 0 ? 'Turn off an unused link below to free a spot, or ask an admin for more.' : 'Ask an admin to raise your limit.'}
          </p>
        )}
        <ErrorNote error={create.error ?? revoke.error} />
        {fresh && <CopyLink code={fresh.code} highlight />}
      </section>

      {me.isAdmin && <ManagersSection />}

      <h2 className="mt-6 mb-2 font-display text-lg font-bold">{me.isManager ? 'My links and members' : 'Recent links'}</h2>
      {invites.isLoading ? (
        <Spinner />
      ) : invites.error ? (
        <PageError error={invites.error} onRetry={() => invites.refetch()} />
      ) : !invites.data?.length ? (
        <EmptyState compact icon={<Link2 className="size-6" />} title="No links yet" text="Make one above and send it to a new player." />
      ) : (
        <ul className="space-y-2">
          {invites.data.map((i) => (
            <li key={i.code} className="card flex flex-wrap items-center gap-x-3 gap-y-2 p-3">
              <span className={clsx('rounded-full px-2.5 py-0.5 text-xs font-bold', statusStyle[i.status])}>{statusLabel[i.status]}</span>
              <div className="min-w-0 flex-1 text-sm">
                {i.status === 'Used' ? (
                  <span className="font-semibold">{i.usedByName ?? 'Player'}</span>
                ) : (
                  <span className="font-mono text-xs text-muted">…{i.code.slice(-6)}</span>
                )}
                <span className="text-muted">
                  {' · '}made {date(i.createdAt)}
                  {me.isAdmin && !i.mine && i.madeByName && <> by {i.madeByName}</>}
                  {i.status === 'Open' && <> · expires {date(i.expiresAt)}</>}
                  {i.status === 'Used' && i.usedAt && <> · joined {date(i.usedAt)}</>}
                </span>
              </div>
              {i.status === 'Open' && (
                <div className="flex gap-2">
                  <CopyLink code={i.code} compact />
                  <Button
                    variant="ghost"
                    size="sm"
                    icon={<X className="size-4" />}
                    loading={revoke.isPending && revoke.variables === i.code}
                    onClick={() => revoke.mutate(i.code)}
                  >
                    Turn off
                  </Button>
                </div>
              )}
            </li>
          ))}
        </ul>
      )}
    </div>
  )
}

/** A manager's spots: members who joined, plus links still open, out of their limit. */
function MemberMeter({ status }: { status: LinkStatus }) {
  const limit = status.memberLimit ?? 1
  const pct = (n: number) => `${Math.min(100, (n * 100) / limit)}%`
  return (
    <div className="space-y-1.5">
      <div className="flex items-baseline justify-between">
        <span className="font-display text-lg font-bold">
          {status.members} <span className="text-sm font-normal text-muted">/ {limit} members</span>
        </span>
        {status.openLinks > 0 && <span className="text-xs text-muted">{status.openLinks} open links</span>}
      </div>
      <div className="flex h-2 overflow-hidden rounded-full bg-white/10">
        <div className="bg-lime" style={{ width: pct(status.members) }} />
        <div className="bg-lime/35" style={{ width: pct(status.openLinks) }} />
      </div>
    </div>
  )
}

/** Admins: who can make links, and how many members each may have. */
function ManagersSection() {
  const client = useQueryClient()
  const managers = useQuery({ queryKey: queryKeys.managers, queryFn: adminApi.managers })
  const refresh = () => client.invalidateQueries({ queryKey: ['admin'] })
  const [email, setEmail] = useState('')
  const [limit, setLimit] = useState(100)
  const add = useMutation({
    mutationFn: () => adminApi.addManager(email.trim(), limit),
    onSuccess: () => (setEmail(''), refresh()),
  })

  const onSubmit = (e: FormEvent) => {
    e.preventDefault()
    if (email.trim()) add.mutate()
  }

  return (
    <section className="mt-6">
      <h2 className="mb-2 flex items-center gap-2 font-display text-lg font-bold">
        <UserCog className="size-5" /> Managers
      </h2>
      <form onSubmit={onSubmit} className="card space-y-3 p-4">
        <p className="text-sm text-muted">Managers can make sign-up links for up to their member limit. Add a player by the email they signed up with.</p>
        <div className="grid gap-3 sm:grid-cols-[1fr_8rem]">
          <Field label="Player's email" name="managerEmail" type="email" value={email} onChange={(e) => setEmail(e.target.value)} required />
          <Field
            label="Member limit"
            name="managerLimit"
            type="number"
            min={1}
            max={10000}
            value={limit}
            onChange={(e) => setLimit(Math.max(1, Number(e.target.value) || 1))}
          />
        </div>
        <Button type="submit" variant="dark" block icon={<Plus className="size-4" />} loading={add.isPending} disabled={!email.trim()}>
          Add manager
        </Button>
        <ErrorNote error={add.error} />
      </form>

      {managers.isLoading ? (
        <Spinner />
      ) : managers.error ? (
        <ErrorNote error={managers.error} />
      ) : (
        !!managers.data?.length && (
          <ul className="mt-2 space-y-2">
            {managers.data.map((m) => (
              <ManagerRow key={m.userId} manager={m} onChanged={refresh} />
            ))}
          </ul>
        )
      )}
    </section>
  )
}

function ManagerRow({ manager: m, onChanged }: { manager: ManagerInfo; onChanged: () => void }) {
  const [limit, setLimit] = useState(m.memberLimit)
  const save = useMutation({ mutationFn: () => adminApi.setManagerLimit(m.userId, limit), onSuccess: onChanged })
  const remove = useMutation({ mutationFn: () => adminApi.removeManager(m.userId), onSuccess: onChanged })
  const [confirming, setConfirming] = useState(false)

  return (
    <li className="card space-y-2 p-3">
      <div className="flex flex-wrap items-center gap-x-3 gap-y-1">
        <div className="min-w-0 flex-1">
          <div className="truncate font-semibold">{m.name}</div>
          <div className="truncate text-xs text-muted">{m.email}</div>
        </div>
        <div className="text-sm">
          <span className="font-display text-lg font-bold">{m.members}</span>
          <span className="text-muted"> / {m.memberLimit} members</span>
          {m.openLinks > 0 && <span className="text-xs text-muted"> · {m.openLinks} open</span>}
        </div>
      </div>
      <div className="flex flex-wrap items-center gap-2">
        <label className="flex items-center gap-2 text-sm text-muted">
          Limit
          <input
            type="number"
            min={1}
            max={10000}
            value={limit}
            onChange={(e) => setLimit(Math.max(1, Number(e.target.value) || 1))}
            className="h-9 w-24 rounded-xl border border-white/10 bg-night px-2 text-base text-white focus:border-lime/70 focus:outline-none"
            aria-label={`Member limit for ${m.name}`}
          />
        </label>
        {limit !== m.memberLimit && (
          <Button size="sm" loading={save.isPending} onClick={() => save.mutate()}>
            Save
          </Button>
        )}
        <span className="flex-1" />
        {confirming ? (
          <>
            <Button size="sm" variant="danger" loading={remove.isPending} onClick={() => remove.mutate()}>
              Remove manager
            </Button>
            <Button size="sm" variant="ghost" onClick={() => setConfirming(false)}>
              Cancel
            </Button>
          </>
        ) : (
          <Button size="sm" variant="ghost" onClick={() => setConfirming(true)}>
            Remove
          </Button>
        )}
      </div>
      {confirming && <p className="text-xs text-muted">Their members keep their accounts. Their unused links stop working.</p>}
      <ErrorNote error={save.error ?? remove.error} />
    </li>
  )
}

function CopyLink({ code, compact, highlight }: { code: string; compact?: boolean; highlight?: boolean }) {
  const [copied, setCopied] = useState(false)
  const link = linkFor(code)
  const copy = async () => {
    try {
      await navigator.clipboard.writeText(link)
      setCopied(true)
      setTimeout(() => setCopied(false), 2000)
    } catch {
      /* clipboard blocked: the link is on screen */
    }
  }
  const icon = copied ? <Check className="size-4" /> : <Copy className="size-4" />

  if (compact)
    return (
      <Button variant="dark" size="sm" icon={icon} onClick={copy}>
        {copied ? 'Copied' : 'Copy link'}
      </Button>
    )
  return (
    <div className={clsx('space-y-2 rounded-2xl border p-3', highlight ? 'border-lime/50 bg-lime/10' : 'border-white/10')}>
      <div className="font-mono text-xs break-all select-all">{link}</div>
      <Button variant="dark" size="sm" icon={icon} onClick={copy}>
        {copied ? 'Copied' : 'Copy link'}
      </Button>
    </div>
  )
}
