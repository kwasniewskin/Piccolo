import { describe, expect, it } from 'vitest'
import { checkRateLimit } from './rate-limit'

describe('checkRateLimit', () => {
  it('allows requests up to the configured limit and rejects the next one', () => {
    const key = `limit-test-${Date.now()}`
    const start = 1_000_000

    expect(checkRateLimit(key, 2, 60_000, start).allowed).toBe(true)
    expect(checkRateLimit(key, 2, 60_000, start + 1_000).allowed).toBe(true)

    const blocked = checkRateLimit(key, 2, 60_000, start + 2_000)
    expect(blocked.allowed).toBe(false)
    expect(blocked.retryAfterSec).toBeGreaterThan(0)
  })

  it('resets the bucket once the window expires', () => {
    const key = `reset-test-${Date.now()}`
    const start = 2_000_000

    expect(checkRateLimit(key, 1, 10_000, start).allowed).toBe(true)
    expect(checkRateLimit(key, 1, 10_000, start + 5_000).allowed).toBe(false)

    const afterReset = checkRateLimit(key, 1, 10_000, start + 10_000)
    expect(afterReset.allowed).toBe(true)
  })

  it('isolates rate limit buckets across different keys', () => {
    const suffix = Date.now()
    const keyA = `iso-a-${suffix}`
    const keyB = `iso-b-${suffix}`
    const start = 3_000_000

    expect(checkRateLimit(keyA, 1, 60_000, start).allowed).toBe(true)
    expect(checkRateLimit(keyA, 1, 60_000, start + 100).allowed).toBe(false)
    expect(checkRateLimit(keyB, 1, 60_000, start + 100).allowed).toBe(true)
  })
})
