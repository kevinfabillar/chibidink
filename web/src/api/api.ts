import { currentToken, useAuth } from '../auth/authStore'
import { HttpClient } from './httpClient'
import type {
  Appearance,
  AuditEntry,
  Cosmetics,
  CosmeticSlot,
  CreateSessionInput,
  InvitePreview,
  Profile,
  SessionDetail,
  SessionSettings,
  SessionSummary,
  TokenResponse,
  Friends,
  FriendAction,
  SessionKudos,
  KudosKind,
  StreetCredEntry,
  MyKudos,
  Team,
  SignupInvite,
  LinkStatus,
  ManagerInfo,
} from './types'

export const API_BASE = import.meta.env.VITE_API_URL ?? ''

const http = new HttpClient(API_BASE, currentToken, () => useAuth.getState().signOut())

export const authApi = {
  login: (email: string, password: string) => http.post<TokenResponse>('/api/auth/login', { email, password }),
  /** Play as guest from a session QR: just a name. */
  guest: (inviteCode: string, displayName: string, acceptTerms: boolean) =>
    http.post<TokenResponse>('/api/auth/guest', { inviteCode, displayName, acceptTerms }),
  /** Emails a reset link if the account exists (the answer is the same either way). */
  forgotPassword: (email: string) => http.post('/api/auth/forgot-password', { email }),
  resetPassword: (email: string, token: string, newPassword: string) => http.post('/api/auth/reset-password', { email, token, newPassword }),
  /** Step 1 of sign-up: makes the account and emails a 6-digit code (no sign-in yet). */
  /** `signupCode`: from the admin's sign-up link (/register?invite=CODE). Sign-up is by invite only. */
  register: (email: string, password: string, displayName: string, acceptTerms: boolean, signupCode: string) =>
    http.post<{ verificationRequired: boolean }>('/api/auth/register', { email, password, displayName, acceptTerms, signupCode }),
  checkSignupInvite: (code: string) => http.get<{ valid: boolean }>(`/api/auth/signup-invites/${encodeURIComponent(code)}`),
  /** Step 2: the code from the email; signs the player in. */
  verifyEmail: (email: string, code: string) => http.post<TokenResponse>('/api/auth/verify-email', { email, code }),
  resendVerification: (email: string) => http.post('/api/auth/resend-verification', { email }),
}

/** Sign-up links (admins and managers) and managers (admins). */
export const adminApi = {
  status: () => http.get<LinkStatus>('/api/admin/status'),
  managers: () => http.get<ManagerInfo[]>('/api/admin/managers'),
  addManager: (email: string, memberLimit: number) => http.post('/api/admin/managers', { email, memberLimit }),
  setManagerLimit: (userId: string, memberLimit: number) => http.put(`/api/admin/managers/${userId}`, { memberLimit }),
  removeManager: (userId: string) => http.delete(`/api/admin/managers/${userId}`),
  invites: () => http.get<SignupInvite[]>('/api/admin/invites'),
  createInvite: () => http.post<SignupInvite>('/api/admin/invites'),
  revokeInvite: (code: string) => http.delete(`/api/admin/invites/${encodeURIComponent(code)}`),
}

export const profileApi = {
  me: () => http.get<Profile>('/api/me'),
  player: (userId: string) => http.get<Profile>(`/api/players/${userId}`),
  update: (displayName: string, skillEstimate: number) => http.put('/api/me', { displayName, skillEstimate }),
  updateAppearance: (appearance: Appearance) => http.put('/api/me/appearance', appearance),
}

export const friendsApi = {
  mine: () => http.get<Friends>('/api/friends'),
  /** Who a code belongs to, before sending anything. */
  lookup: (code: string) => http.get<FriendAction>(`/api/friends/code/${encodeURIComponent(code)}`),
  addByCode: (code: string) => http.post<FriendAction>('/api/friends/code', { code }),
  add: (userId: string) => http.post<FriendAction>(`/api/friends/${userId}`),
  accept: (userId: string) => http.post<FriendAction>(`/api/friends/${userId}/accept`),
  /** Decline, cancel, or unfriend. */
  remove: (userId: string) => http.delete(`/api/friends/${userId}`),
}

export const kudosApi = {
  forSession: (sessionId: string) => http.get<SessionKudos>(`/api/sessions/${sessionId}/matches/kudos`),
  /** Gives this kudos, or takes it back if it was already given. */
  toggle: (sessionId: string, matchId: string, toUserId: string, kind: KudosKind) =>
    http.post(`/api/sessions/${sessionId}/matches/${matchId}/kudos`, { toUserId, kind }),
  /** Confirm your kudos for this session: they become final. */
  confirm: (sessionId: string) => http.post(`/api/sessions/${sessionId}/matches/kudos/confirm`),
  /** Your kudos, anonymously (only you can see them). */
  mine: () => http.get<MyKudos>('/api/me/kudos'),
  /** The top players for one kind, by Street Cred. */
  leaderboard: (kind: KudosKind) => http.get<StreetCredEntry[]>(`/api/street-cred/${kind}`),
}

export const cosmeticsApi = {
  get: () => http.get<Cosmetics>('/api/cosmetics'),
  purchase: (itemId: string) => http.post(`/api/cosmetics/${encodeURIComponent(itemId)}/purchase`),
  equip: (itemId: string) => http.post(`/api/cosmetics/${encodeURIComponent(itemId)}/equip`),
  unequip: (slot: CosmeticSlot) => http.post(`/api/cosmetics/slots/${slot}/unequip`),
}

export const inviteApi = {
  preview: (code: string) => http.get<InvitePreview>(`/api/invites/${encodeURIComponent(code)}`),
  /** `skill`: the level picked on the join screen (Skill Based sessions); also saved to the profile. */
  join: (code: string, skill?: number) =>
    http.post<{ sessionId: string }>(`/api/invites/${encodeURIComponent(code)}/join`, skill === undefined ? undefined : { skill }),
}

const s = (id: string) => `/api/sessions/${id}`

export const sessionApi = {
  mine: () => http.get<SessionSummary[]>('/api/sessions'),
  get: (id: string) => http.get<SessionDetail>(s(id)),
  create: (input: CreateSessionInput) => http.post<{ id: string }>('/api/sessions', input),
  update: (id: string, body: { title: string; location: string; scheduledAt: string; settings: SessionSettings }) =>
    http.put(s(id), body),
  start: (id: string) => http.post(`${s(id)}/start`),
  pause: (id: string) => http.post(`${s(id)}/pause`),
  close: (id: string, voidUnfinished: boolean) => http.post(`${s(id)}/close?voidUnfinished=${voidUnfinished}`),
  fill: (id: string) => http.post<{ created: number }>(`${s(id)}/fill`),
  setCourtAvailable: (id: string, court: number, available: boolean) =>
    http.put(`${s(id)}/courts/${court}/availability`, { available }),
  /** Organizer: add someone without a phone by name. They're checked in to the queue straight away. */
  addPlayer: (id: string, displayName: string, skill: number) =>
    http.post<{ userId: string }>(`${s(id)}/players`, { displayName, skill }),
  setSkill: (id: string, userId: string, skill: number) => http.put(`${s(id)}/players/${userId}/skill`, { skill }),
  /** Organizer: set a player's fixed partner (null unpairs them). */
  setPartner: (id: string, userId: string, partnerId: string | null) => http.put(`${s(id)}/players/${userId}/partner`, { partnerId }),
  setQueued: (id: string, userId: string, queued: boolean) => http.put(`${s(id)}/players/${userId}/queue`, { queued }),
  leave: (id: string) => http.post(`${s(id)}/leave`),
  audit: (id: string) => http.get<AuditEntry[]>(`${s(id)}/audit`),
  /** Organizer: save the hand-lined-up queue groups, in order. An empty list goes back to automatic. */
  setPlannedGroups: (id: string, groups: { teamA: string[]; teamB: string[] }[]) => http.put(`${s(id)}/up-next`, { groups }),
}

const m = (sessionId: string, matchId: string) => `${s(sessionId)}/matches/${matchId}`

export const matchApi = {
  createManual: (sessionId: string, courtNumber: number, teamA: string[], teamB: string[]) =>
    http.post<{ id: string }>(`${s(sessionId)}/matches`, { courtNumber, teamA, teamB }),
  accept: (sid: string, mid: string) => http.post(`${m(sid, mid)}/accept`),
  decline: (sid: string, mid: string) => http.post(`${m(sid, mid)}/decline`),
  start: (sid: string, mid: string) => http.post(`${m(sid, mid)}/start`),
  /** The organizer taps Won on the winning team: no score. Ends the game. */
  reportWinner: (sid: string, mid: string, winner: Team) => http.post(`${m(sid, mid)}/result`, { winner }),
  verify: (sid: string, mid: string) => http.post(`${m(sid, mid)}/verify`),
  replace: (sid: string, mid: string, outgoingUserId: string, incomingUserId: string) =>
    http.post(`${m(sid, mid)}/replace`, { outgoingUserId, incomingUserId }),
  /** Organizer: set who plays on this court. Newcomers come from the waitlist or trade places with another court. */
  setLineup: (sid: string, mid: string, teamA: string[], teamB: string[]) => http.put(`${m(sid, mid)}/lineup`, { teamA, teamB }),
  move: (sid: string, mid: string, courtNumber: number) => http.post(`${m(sid, mid)}/move`, { courtNumber }),
  switchTeams: (sid: string, mid: string, firstUserId: string, secondUserId: string) =>
    http.post(`${m(sid, mid)}/switch-teams`, { firstUserId, secondUserId }),
  cancel: (sid: string, mid: string, reason?: string) => http.post(`${m(sid, mid)}/cancel`, { reason }),
  void: (sid: string, mid: string, reason?: string) => http.post(`${m(sid, mid)}/void`, { reason }),
}
