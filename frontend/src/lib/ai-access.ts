import { clerkClient } from '@clerk/nextjs/server'
import type {
  AnalyzeMealRequest,
  AnalyzeMealResponse,
  RecalculateIngredientResponse,
} from './ai-meal-types'

/**
 * Checks whether a signed-in user is allowed to invoke paid AI vision providers (Gemini/OpenAI).
 *
 * - Set `AI_ACCESS_MODE=open` to allow all authenticated users.
 * - In local dev/tests (`NODE_ENV !== 'production'`), AI is allowed unless `AI_ENFORCE_ALLOWLIST=true`.
 * - In production, only users listed in `AI_ALLOWED_USER_IDS` or with Clerk `publicMetadata.aiEnabled === true`
 *   trigger real provider calls; everyone else receives a zero-token Demo Mode preview.
 * - Fails closed on any Clerk lookup error so paid quotas are never spent unexpectedly.
 */
export async function isAiEnabledForUser(userId: string): Promise<boolean> {
  if (process.env.AI_ACCESS_MODE === 'open') {
    return true
  }

  if (
    process.env.NODE_ENV !== 'production' &&
    process.env.AI_ENFORCE_ALLOWLIST !== 'true'
  ) {
    return true
  }

  const envAllowlist = (process.env.AI_ALLOWED_USER_IDS || '')
    .split(',')
    .map((id) => id.trim())
    .filter(Boolean)

  if (envAllowlist.includes(userId)) {
    return true
  }

  try {
    const client = await clerkClient()
    const user = await client.users.getUser(userId)
    return user.publicMetadata?.aiEnabled === true
  } catch (error) {
    console.error('[AI Access] Failed to verify aiEnabled metadata, failing closed to Demo Mode:', error)
    return false
  }
}

export function buildDemoMealResponse(
  context: AnalyzeMealRequest['context']
): AnalyzeMealResponse {
  const isEn = context.language === 'en'
  const target: 'self' | 'partner' =
    context.isViewingPartner && context.hasPartner ? 'partner' : 'self'

  return {
    isDemo: true,
    provider: 'demo',
    model: 'demo-preview',
    aiSummary: isEn
      ? '[DEMO] Sample AI meal breakdown shown (0 API tokens used). Live Gemini/OpenAI analysis is enabled for invited accounts only.'
      : '[DEMO] Przykładowy wynik analizy AI (0 zużytych tokenów). Pełna analiza Gemini/OpenAI jest aktywna tylko dla zaproszonych kont.',
    meals: [
      {
        dishName: isEn
          ? 'Chicken & Rice Bowl (Demo)'
          : 'Miska z kurczakiem i ryżem (Demo)',
        tabLabel: isEn ? 'Demo Meal' : 'Posiłek Demo',
        totalPortions: 1,
        ingredients: [
          {
            rawName: isEn ? 'Chicken breast' : 'Pierś z kurczaka',
            searchQuery: isEn ? 'chicken breast' : 'pierś z kurczaka',
            amountGrams: 160,
            sourceType: 'database_candidate',
            saveToDatabase: false,
            nutritionPer100g: {
              calories: 110,
              protein: 23.1,
              fat: 1.3,
              carbs: 0,
            },
          },
          {
            rawName: isEn ? 'Basmati rice (raw)' : 'Ryż basmati (suchy)',
            searchQuery: isEn ? 'basmati rice' : 'ryż basmati',
            amountGrams: 70,
            sourceType: 'database_candidate',
            saveToDatabase: false,
            nutritionPer100g: {
              calories: 356,
              protein: 7.5,
              fat: 0.9,
              carbs: 78.2,
            },
          },
          {
            rawName: isEn ? 'Olive oil' : 'Oliwa z oliwek',
            searchQuery: isEn ? 'olive oil' : 'oliwa z oliwek',
            amountGrams: 10,
            sourceType: 'database_candidate',
            saveToDatabase: false,
            nutritionPer100g: {
              calories: 884,
              protein: 0,
              fat: 100,
              carbs: 0,
            },
          },
        ],
        allocations: [
          {
            target,
            date: context.currentDate,
            mealType: context.currentMeal,
            portions: 1,
          },
        ],
      },
    ],
  }
}

export function buildDemoRecalculateResponse(
  name: string,
  amountGrams: number,
  language: 'en' | 'pl'
): RecalculateIngredientResponse {
  const isEn = language === 'en'
  const cleanName = name.trim() || (isEn ? 'Demo ingredient' : 'Składnik Demo')

  return {
    isDemo: true,
    provider: 'demo',
    model: 'demo-preview',
    ingredient: {
      rawName: `${cleanName} (Demo)`,
      searchQuery: cleanName,
      amountGrams,
      sourceType: 'ai_estimated',
      saveToDatabase: false,
      nutritionPer100g: {
        calories: 135,
        protein: 14,
        fat: 5.5,
        carbs: 7.2,
      },
    },
  }
}

export function buildDemoLabelResponse() {
  return {
    isDemo: true,
    provider: 'demo' as const,
    name: 'Skyr Natural (Demo)',
    manufacturer: 'Piccolo Demo Dairy',
    barcode: '',
    weight: 150,
    ingredients: 'Skimmed milk, live yogurt cultures (sample demo data).',
    calories: 64,
    protein: 11,
    fat: 0.2,
    saturatedFat: 0.1,
    carbs: 4,
    sugars: 4,
    fiber: 0,
    salt: 0.1,
  }
}
