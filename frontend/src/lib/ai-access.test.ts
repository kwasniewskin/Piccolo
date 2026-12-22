import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'

const mockGetUser = vi.fn()
vi.mock('@clerk/nextjs/server', () => ({
  clerkClient: async () => ({
    users: {
      getUser: (userId: string) => mockGetUser(userId),
    },
  }),
}))

import { isAiEnabledForUser } from './ai-access'

const ORIGINAL_ENV = { ...process.env }

describe('isAiEnabledForUser', () => {
  beforeEach(() => {
    process.env = { ...ORIGINAL_ENV, AI_ENFORCE_ALLOWLIST: 'true' }
    delete process.env.AI_ACCESS_MODE
    delete process.env.AI_ALLOWED_USER_IDS
    mockGetUser.mockReset()
  })

  afterEach(() => {
    process.env = { ...ORIGINAL_ENV }
  })

  it('allows user when Clerk publicMetadata.aiEnabled is true', async () => {
    mockGetUser.mockResolvedValueOnce({ publicMetadata: { aiEnabled: true } })
    expect(await isAiEnabledForUser('user_invited')).toBe(true)
    expect(mockGetUser).toHaveBeenCalledWith('user_invited')
  })

  it('denies guest user when Clerk publicMetadata.aiEnabled is missing or false', async () => {
    mockGetUser.mockResolvedValueOnce({ publicMetadata: {} })
    expect(await isAiEnabledForUser('user_guest')).toBe(false)

    mockGetUser.mockResolvedValueOnce({ publicMetadata: { aiEnabled: false } })
    expect(await isAiEnabledForUser('user_guest_2')).toBe(false)
  })

  it('allows user present in AI_ALLOWED_USER_IDS without calling Clerk', async () => {
    process.env.AI_ALLOWED_USER_IDS = 'user_a, user_b'
    expect(await isAiEnabledForUser('user_b')).toBe(true)
    expect(mockGetUser).not.toHaveBeenCalled()
  })

  it('fails closed (returns false) when Clerk user lookup throws', async () => {
    const errSpy = vi.spyOn(console, 'error').mockImplementation(() => {})
    mockGetUser.mockRejectedValueOnce(new Error('Clerk unavailable'))
    expect(await isAiEnabledForUser('user_err')).toBe(false)
    errSpy.mockRestore()
  })
})
