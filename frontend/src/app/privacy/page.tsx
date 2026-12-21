import type { Metadata } from 'next'
import Link from 'next/link'

export const metadata: Metadata = {
  title: 'Privacy Policy – Piccolo',
  description: 'Privacy policy for the Piccolo calorie and macro tracking application.',
}

export default function PrivacyPage() {
  return (
    <main className="min-h-screen bg-background text-foreground px-5 py-12">
      <div className="mx-auto max-w-2xl space-y-8">
        <header className="space-y-2 border-b border-border pb-6">
          <Link
            href="/"
            className="text-sm text-muted-foreground hover:text-foreground transition-colors"
          >
            &larr; Back to Piccolo
          </Link>
          <h1 className="font-display text-3xl font-bold tracking-tight">
            Privacy Policy
          </h1>
          <p className="text-sm text-muted-foreground">
            Last updated: December 22, 2026
          </p>
        </header>

        <section className="space-y-3 text-sm leading-relaxed text-muted-foreground">
          <h2 className="text-lg font-semibold text-foreground">
            1. Overview
          </h2>
          <p>
            Piccolo (<strong className="text-foreground">piccolo.kwasniewski.dev</strong>) is a personal calorie and macronutrient diary built to help users log meals, track daily nutrition goals, and optionally share a diary 1:1 with a connected partner.
          </p>
        </section>

        <section className="space-y-3 text-sm leading-relaxed text-muted-foreground">
          <h2 className="text-lg font-semibold text-foreground">
            2. Information We Collect
          </h2>
          <ul className="list-disc space-y-2 pl-5">
            <li>
              <strong className="text-foreground">Account information:</strong> Authentication is handled by Clerk (including optional Google Sign-In). We store your Clerk user identifier, display name, and primary email address to associate your account with your diary entries and goals.
            </li>
            <li>
              <strong className="text-foreground">Nutrition &amp; diary data:</strong> Products you create, logged meals, serving units, daily macro targets, and optional 1:1 partner connection records.
            </li>
            <li>
              <strong className="text-foreground">AI meal &amp; label analysis (optional):</strong> When you explicitly submit a meal description or photo to the AI assistant, the request is processed server-side via Google Gemini or OpenAI solely to estimate nutrition values and return structured JSON. Uploaded photos are not permanently stored by Piccolo.
            </li>
          </ul>
        </section>

        <section className="space-y-3 text-sm leading-relaxed text-muted-foreground">
          <h2 className="text-lg font-semibold text-foreground">
            3. How We Use &amp; Share Data
          </h2>
          <p>
            Your data is used exclusively to provide core application functionality. We do not sell, rent, or use your personal data for advertising. Data is only shared with the following infrastructure providers strictly required to operate Piccolo:
          </p>
          <ul className="list-disc space-y-1.5 pl-5">
            <li>Clerk (authentication and session management)</li>
            <li>Neon PostgreSQL &amp; Fly.io (database and API hosting in EU Frankfurt)</li>
            <li>Vercel (frontend hosting and serverless AI proxy routes)</li>
            <li>Open Food Facts (public product lookups by name or barcode)</li>
            <li>Google Gemini / OpenAI (only when you run AI meal or label analysis)</li>
          </ul>
        </section>

        <section className="space-y-3 text-sm leading-relaxed text-muted-foreground">
          <h2 className="text-lg font-semibold text-foreground">
            4. Partner Sync (1:1)
          </h2>
          <p>
            If you choose to pair your account with a partner using a one-time 6-digit code, both connected users can view and manage each other&apos;s diary entries. Either partner can disconnect at any time from Settings, immediately revoking access.
          </p>
        </section>

        <section className="space-y-3 text-sm leading-relaxed text-muted-foreground">
          <h2 className="text-lg font-semibold text-foreground">
            5. Data Retention &amp; Deletion
          </h2>
          <p>
            Your diary data remains stored while your account is active. You may delete individual entries or disconnect your partner at any time. To request full deletion of your account and associated records, contact us using the email below.
          </p>
        </section>

        <section className="space-y-3 text-sm leading-relaxed text-muted-foreground">
          <h2 className="text-lg font-semibold text-foreground">
            6. Contact
          </h2>
          <p>
            Questions about this Privacy Policy can be sent to{' '}
            <a
              href="mailto:nikodem.kwasniewski.2@gmail.com"
              className="text-foreground underline underline-offset-4"
            >
              nikodem.kwasniewski.2@gmail.com
            </a>
            .
          </p>
        </section>
      </div>
    </main>
  )
}
