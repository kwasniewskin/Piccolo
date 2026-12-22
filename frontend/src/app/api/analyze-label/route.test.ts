import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import { NextRequest } from 'next/server'

const mockAuth = vi.fn()
const mockGetUser = vi.fn()
vi.mock('@clerk/nextjs/server', () => ({
  auth: () => mockAuth(),
  clerkClient: async () => ({
    users: {
      getUser: (userId: string) => mockGetUser(userId),
    },
  }),
}))

import { POST } from './route'

const ORIGINAL_ENV = { ...process.env }

function makeRequest(body: unknown): NextRequest {
  return new NextRequest('http://localhost:3000/api/analyze-label', {
    method: 'POST',
    headers: { 'Content-Type': 'application/json' },
    body: JSON.stringify(body),
  })
}

describe('POST /api/analyze-label', () => {
  beforeEach(() => {
    process.env = {
      ...ORIGINAL_ENV,
      OPENAI_API_KEY: 'test-openai-key',
    }
    delete process.env.GEMINI_API_KEY
    mockAuth.mockResolvedValue({ userId: 'user_test_label' })
  })

  afterEach(() => {
    process.env = { ...ORIGINAL_ENV }
    vi.unstubAllGlobals()
    vi.restoreAllMocks()
  })

  it('zwraca 401 gdy użytkownik nie jest zalogowany', async () => {
    mockAuth.mockResolvedValueOnce({ userId: null })
    const res = await POST(makeRequest({ images: ['data:image/jpeg;base64,LABEL123'] }))
    expect(res.status).toBe(401)
  })

  it('zwraca 400 gdy brak obrazów w żądaniu', async () => {
    const res = await POST(makeRequest({ images: [] }))
    expect(res.status).toBe(400)
  })

  it('używa OpenAI gpt-4o-mini i uzupełnia brakujące pola domyślnymi wartościami', async () => {
    const fetchMock = vi.fn().mockResolvedValueOnce(
      new Response(
        JSON.stringify({
          choices: [
            {
              message: {
                content: JSON.stringify({
                  name: 'Serek Protein+',
                  calories: 128,
                  protein: 15.5,
                }),
              },
            },
          ],
        }),
        { status: 200, headers: { 'Content-Type': 'application/json' } }
      )
    )
    vi.stubGlobal('fetch', fetchMock)

    const res = await POST(
      makeRequest({ images: ['data:image/jpeg;base64,LABEL123'] })
    )

    expect(res.status).toBe(200)
    const data = await res.json()
    expect(data).toMatchObject({
      name: 'Serek Protein+',
      manufacturer: '',
      ingredients: '',
      calories: 128,
      protein: 15.5,
      fat: 0,
      carbs: 0,
      weight: 0,
    })

    const [, init] = fetchMock.mock.calls[0]
    expect(JSON.parse(String(init?.body)).model).toBe('gpt-4o-mini')
  })

  it('zwraca 429 z nagłówkiem Retry-After po przekroczeniu limitu 20 żądań/min', async () => {
    mockAuth.mockResolvedValue({ userId: 'user_rate_limit_label_test' })

    for (let i = 0; i < 20; i++) {
      const res = await POST(makeRequest({ images: [] }))
      expect(res.status).toBe(400)
    }

    const blocked = await POST(makeRequest({ images: [] }))
    expect(blocked.status).toBe(429)
    expect(Number(blocked.headers.get('Retry-After'))).toBeGreaterThan(0)
  })

  it('zwraca Tryb Demo bez wywołania AI gdy konto nie ma aiEnabled', async () => {
    process.env.AI_ENFORCE_ALLOWLIST = 'true'
    mockAuth.mockResolvedValueOnce({ userId: 'user_public_guest_label' })
    mockGetUser.mockResolvedValueOnce({ publicMetadata: {} })
    const fetchMock = vi.fn()
    vi.stubGlobal('fetch', fetchMock)

    const res = await POST(makeRequest({ images: ['data:image/jpeg;base64,DEMO'] }))
    expect(res.status).toBe(200)
    const data = await res.json()
    expect(data.isDemo).toBe(true)
    expect(data.provider).toBe('demo')
    expect(data.name).toContain('Demo')
    expect(fetchMock).not.toHaveBeenCalled()
  })
})
